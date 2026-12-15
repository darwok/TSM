using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

/// <summary>
/// Controlador principal del agente enemigo basado en NavMeshAgent e integración híbrida de IA:
/// Blackboard individual, Lógica Difusa con oclusión acústica, Utility AI modular,
/// evaluación táctica del entorno (flanqueo/cobertura/riesgo) y coordinación multiagente.
/// Conserva compatibilidad total con el Object Pool, ondas visuales y audio 3D de pasos.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyBlindAI : MonoBehaviour, ISensoryListener
{
    #region Constantes

    private const float MOVING_VELOCITY_THRESHOLD_SQR = 0.05f;
    private const float GROUND_NAVMESH_SAMPLE_DISTANCE = 4f;
    private const float HALF_HEIGHT_FACTOR = 0.5f;
    private const float PATROL_STEP_MIN_PITCH = 0.94f;
    private const float PATROL_STEP_MAX_PITCH = 1.04f;
    private const float CHASE_STEP_MIN_PITCH = 1.25f;
    private const float CHASE_STEP_MAX_PITCH = 1.38f;
    private const float AUDIO_SPATIAL_MIN_DISTANCE = 2f;
    private const float FUZZY_UPDATE_INTERVAL = 0.2f;
    private const string PLAYER_TAG = "Player";

    #endregion

    #region Configuración de Inspector

    [Header("Estado Actual (Sincronizado con Utility AI)")]
    [FormerlySerializedAs("estadoActual")]
    [Tooltip("Estado visual/auditivo sincronizado del enemigo en tiempo de ejecución.")]
    public EnemyStateType currentStateType = EnemyStateType.Patrol;

    [Header("Configuración de Patrulla")]
    [Tooltip("Radio en metros para seleccionar puntos aleatorios de patrullaje.")]
    public float patrolRadius = 10f;

    [Tooltip("Tiempo de espera en segundos al alcanzar un punto de patrulla.")]
    public float waitTimeAtPoint = 2f;

    [Tooltip("Velocidad base de desplazamiento durante el estado de patrullaje (m/s).")]
    public float patrolSpeed = 1f;

    [Header("Configuración de Persecución y Ataque")]
    [Tooltip("Velocidad base de desplazamiento durante la persecución de un estímulo (m/s).")]
    public float chaseSpeed = 2f;

    [Tooltip("Distancia máxima en metros para ejecutar el ataque cuerpo a cuerpo.")]
    public float attackDistance = 1.6f;

    [Header("IA Avanzada: Lógica Difusa y Pizarra")]
    [Tooltip("Parámetros de inferencia difusa para manejar incertidumbre sensorial y oclusión.")]
    public FuzzyPerceptionConfig fuzzyConfig = new FuzzyPerceptionConfig();

    [Tooltip("Máscara de capas de muros u obstáculos sólidos para atenuación acústica.")]
    public LayerMask acousticObstacleMask = ~0;

    [Tooltip("Pizarra individual (Blackboard) observable en el Inspector durante la ejecución.")]
    [SerializeField] private EnemyBlackboard blackboard = new EnemyBlackboard();

    [Header("Guía Visual y Sonora de Pasos")]
    [Tooltip("Habilita la emisión de ondas visuales en el suelo durante el desplazamiento.")]
    public bool emitVisualFootsteps = true;

    [Tooltip("Transform opcional ubicado en los pies del modelo para anclar las ondas y el audio.")]
    public Transform customFootPoint;

    [Tooltip("Desplazamiento vertical sobre el suelo para evitar superposición de polígonos (z-fighting).")]
    public float footstepGroundOffsetY = 0.03f;

    [Tooltip("Intervalo en segundos entre pasos (visual y sonoro) durante el patrullaje.")]
    public float patrolFootstepInterval = 0.75f;

    [Tooltip("Intervalo en segundos entre pasos (visual y sonoro) durante la persecución.")]
    public float chaseFootstepInterval = 0.42f;

    [Tooltip("Distancia máxima respecto al jugador dentro de la cual se emiten ondas visuales y pasos audibles.")]
    public float audibleStepDistance = 14f;

    #endregion

    #region Estado Interno

    private NavMeshAgent agent;
    private Collider enemyCollider;
    private Transform playerTransform;
    private float footstepTimer = 0f;
    private float fuzzyUpdateTimer = 0f;
    private float currentSpeedMultiplier = 1f;

    private UtilityBrain utilityBrain;
    private IEnemyState currentState;

    /// <summary>Pizarra individual del agente.</summary>
    public EnemyBlackboard Blackboard => blackboard;

    /// <summary>Instancia reutilizable del estado de patrullaje (compatibilidad legacy).</summary>
    public EnemyPatrolState PatrolState { get; private set; }

    /// <summary>Instancia reutilizable del estado de persecución (compatibilidad legacy).</summary>
    public EnemyChaseState ChaseState { get; private set; }

    /// <summary>Instancia reutilizable del estado terminal de ataque.</summary>
    public EnemyAttackState AttackState { get; private set; }

    /// <summary>Componente NavMeshAgent asociado a este enemigo.</summary>
    public NavMeshAgent Agent => agent;

    /// <summary>Última posición registrada de un estímulo detectado.</summary>
    public Vector3 LastDetectedStimulusPosition
    {
        get => blackboard.lastStimulusPosition;
        set => blackboard.lastStimulusPosition = value;
    }

    /// <summary>Velocidad de patrullaje ajustada por el multiplicador de dificultad del nivel.</summary>
    public float EffectivePatrolSpeed => patrolSpeed * currentSpeedMultiplier;

    /// <summary>Velocidad de persecución ajustada por el multiplicador de dificultad del nivel.</summary>
    public float EffectiveChaseSpeed => chaseSpeed * currentSpeedMultiplier;

    #endregion

    #region Ciclo de Vida Unity

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        enemyCollider = GetComponentInChildren<Collider>();

        if (blackboard == null) blackboard = new EnemyBlackboard();
        utilityBrain = new UtilityBrain();

        PatrolState = new EnemyPatrolState();
        ChaseState = new EnemyChaseState();
        AttackState = new EnemyAttackState();
    }

    private void Start()
    {
        ResolvePlayerReference();
    }

    private void OnDisable()
    {
        HordeTacticalCoordinator.Instance?.UnregisterAgent(this);
    }

    private void Update()
    {
        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        if (Time.timeScale <= 0f) return;

        // Condición terminal de ataque cuerpo a cuerpo
        if (playerTransform != null && Vector3.Distance(transform.position, playerTransform.position) <= attackDistance)
        {
            if (currentStateType != EnemyStateType.Attack)
            {
                TransitionToState(AttackState);
            }
            return;
        }

        // Actualización escalonada (5 Hz) de Lógica Difusa y evaluación local de riesgo
        fuzzyUpdateTimer += Time.deltaTime;
        if (fuzzyUpdateTimer >= FUZZY_UPDATE_INTERVAL)
        {
            fuzzyUpdateTimer = 0f;
            RefreshFuzzyAndRiskState();
        }

        // Toma de decisiones continua mediante Utility AI
        utilityBrain?.Tick(this, blackboard, Time.deltaTime);
        UpdateFootstepRipplesAndAudio();
    }

    #endregion

    #region Activación desde Object Pool y Transiciones

    /// <summary>
    /// Inicializa o reinicia el enemigo al extraerlo del Object Pool y lo posiciona sobre el NavMesh.
    /// </summary>
    public void ActivateFromPool(Vector3 spawnPosition, float speedMultiplier = 1f)
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (enemyCollider == null) enemyCollider = GetComponentInChildren<Collider>();
        if (blackboard == null) blackboard = new EnemyBlackboard();
        if (utilityBrain == null) utilityBrain = new UtilityBrain();

        ResolvePlayerReference();

        currentSpeedMultiplier = Mathf.Max(0.1f, speedMultiplier);
        footstepTimer = 0f;
        fuzzyUpdateTimer = 0f;
        currentState = null;

        blackboard.ResetForPool();

        agent.enabled = false;
        transform.position = spawnPosition;
        gameObject.SetActive(true);
        agent.enabled = true;

        if (agent.isOnNavMesh)
        {
            agent.Warp(spawnPosition);
            utilityBrain.ResetToPatrol(this, blackboard);
        }

        HordeTacticalCoordinator.Instance?.RegisterAgent(this);
    }

    /// <summary>
    /// Sincroniza el enum visual/auditivo (ondas cyan vs rojas y pitch de pasos) con la acción de Utility AI.
    /// </summary>
    public void SyncVisualState(EnemyStateType visualState)
    {
        currentStateType = visualState;
    }

    /// <summary>
    /// Realiza una transición controlada hacia un estado terminal (como AttackState).
    /// </summary>
    public void TransitionToState(IEnemyState nextState)
    {
        if (nextState == null) return;

        currentState?.Exit(this);
        currentState = nextState;
        currentStateType = nextState.StateType;
        currentState.Enter(this);
    }

    /// <summary>
    /// Procesa un impacto de arma de fuego, registra la zona de riesgo multiagente,
    /// reproduce el sonido 3D de eliminación y devuelve al agente al Object Pool.
    /// </summary>
    public void TakeShotDamage()
    {
        if (!gameObject.activeInHierarchy) return;

        Vector3 deathPosition = transform.position;
        HordeTacticalCoordinator.Instance?.ReportAgentEliminated(this, deathPosition);

        SoundList.Instance?.PlaySoundAtPosition(
            AudioNames.ENEMY_DEATH,
            deathPosition,
            1f,
            -1f,
            AUDIO_SPATIAL_MIN_DISTANCE,
            audibleStepDistance);

        if (EnemyAndAmmoPoolManager.Instance != null)
        {
            EnemyAndAmmoPoolManager.Instance.ReturnEnemyToPool(this);
        }
        else
        {
            gameObject.SetActive(false);
        }
    }

    #endregion

    #region Percepción Sensorial, Lógica Difusa y Comunicación Multiagente

    /// <inheritdoc />
    public void OnStimulusDetected(SensoryStimulus stimulus)
    {
        if (!gameObject.activeInHierarchy || agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            return;

        ProcessIncomingStimulus(stimulus, false);
    }

    /// <summary>
    /// Recibe una alerta táctica propagada por el coordinador multiagente desde un aliado cercano.
    /// </summary>
    public void ReceiveSharedSquadAlert(SensoryStimulus stimulus, float sourceCertainty)
    {
        if (!gameObject.activeInHierarchy || agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            return;

        // No sobrescribir un estímulo local reciente de mayor certeza
        if (blackboard.hasActiveStimulus && !blackboard.isAlertFromAlly &&
            blackboard.TimeSinceLastStimulus < 2f && blackboard.fuzzyCertainty > sourceCertainty)
        {
            return;
        }

        ProcessIncomingStimulus(stimulus, true);
    }

    private void ProcessIncomingStimulus(SensoryStimulus stimulus, bool fromAlly)
    {
        float distance = Vector3.Distance(transform.position, stimulus.OriginPosition);
        float occlusion = FuzzyPerceptionSystem.CalculateWallOcclusion(
            transform.position,
            stimulus.OriginPosition,
            acousticObstacleMask,
            fuzzyConfig.occlusionAttenuationPerWall);

        // Evaluar el nuevo estímulo mediante Lógica Difusa
        FuzzyPerceptionOutput output = FuzzyPerceptionSystem.Evaluate(
            distance,
            stimulus.Type,
            occlusion,
            0f,
            fromAlly,
            fuzzyConfig);

        // Ignorar estímulos demasiado débiles si ya existe uno más confiable y reciente
        if (blackboard.hasActiveStimulus &&
            blackboard.TimeSinceLastStimulus < 1.5f &&
            output.Certainty + 0.1f < blackboard.fuzzyCertainty)
        {
            return;
        }

        blackboard.hasActiveStimulus = true;
        blackboard.lastStimulusPosition = stimulus.OriginPosition;
        blackboard.lastStimulusType = stimulus.Type;
        blackboard.lastStimulusRadius = stimulus.Radius;
        blackboard.lastStimulusTime = Time.time;
        blackboard.lastStimulusDistance = distance;
        blackboard.lastStimulusOcclusion = occlusion;
        blackboard.isAlertFromAlly = fromAlly;

        ApplyFuzzyOutputToBlackboard(output);
        blackboard.estimatedTargetPosition = ComputeUncertainTargetPosition(stimulus.OriginPosition, output.SearchRadius);

        // Reportar al coordinador central si fue percepción propia
        if (!fromAlly)
        {
            HordeTacticalCoordinator.Instance?.ReportStimulusFromAgent(this, stimulus, output.Certainty);
        }

        utilityBrain?.ForceEvaluate(this, blackboard);
    }

    private void RefreshFuzzyAndRiskState()
    {
        if (TacticalEnvironmentEvaluator.Instance != null)
        {
            blackboard.localRiskLevel = TacticalEnvironmentEvaluator.Instance.EvaluatePositionRisk(transform.position);
        }
        else
        {
            blackboard.localRiskLevel = 0f;
        }

        if (!blackboard.hasActiveStimulus)
        {
            blackboard.fuzzyCertainty = 0f;
            blackboard.fuzzyUrgency = 0f;
            return;
        }

        float age = blackboard.TimeSinceLastStimulus;
        float currentDist = Vector3.Distance(transform.position, blackboard.lastStimulusPosition);
        blackboard.lastStimulusDistance = currentDist;

        FuzzyPerceptionOutput output = FuzzyPerceptionSystem.Evaluate(
            currentDist,
            blackboard.lastStimulusType,
            blackboard.lastStimulusOcclusion,
            age,
            blackboard.isAlertFromAlly,
            fuzzyConfig);

        ApplyFuzzyOutputToBlackboard(output);

        if (age >= fuzzyConfig.memoryDecayDuration || output.Certainty <= 0.02f)
        {
            blackboard.hasActiveStimulus = false;
            blackboard.fuzzyCertainty = 0f;
            blackboard.fuzzyUrgency = 0f;
        }
    }

    private void ApplyFuzzyOutputToBlackboard(FuzzyPerceptionOutput output)
    {
        blackboard.fuzzyCertainty = output.Certainty;
        blackboard.fuzzyUrgency = output.Urgency;
        blackboard.fuzzySearchRadius = output.SearchRadius;
        blackboard.fuzzySpeedFactor = output.SpeedFactor;
        blackboard.lastFuzzySnapshot = output.Snapshot;
    }

    private static Vector3 ComputeUncertainTargetPosition(Vector3 exactOrigin, float uncertaintyRadius)
    {
        if (uncertaintyRadius <= 0.6f) return exactOrigin;

        Vector2 randomOffset = Random.insideUnitCircle * (uncertaintyRadius * 0.65f);
        Vector3 shifted = exactOrigin + new Vector3(randomOffset.x, 0f, randomOffset.y);
        if (NavMesh.SamplePosition(shifted, out NavMeshHit hit, uncertaintyRadius, NavMesh.AllAreas))
        {
            return hit.position;
        }
        return exactOrigin;
    }

    #endregion

    #region Navegación

    /// <summary>Actualiza la velocidad del NavMeshAgent de forma segura.</summary>
    public void SetAgentSpeed(float speed)
    {
        if (agent != null) agent.speed = Mathf.Max(0.2f, speed);
    }

    /// <summary>Asigna un nuevo destino de navegación sobre el NavMesh.</summary>
    public void MoveToPosition(Vector3 targetPosition)
    {
        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            agent.SetDestination(targetPosition);
        }
    }

    /// <summary>Selecciona y asigna un punto aleatorio caminable dentro del radio de patrullaje.</summary>
    public void SelectRandomPatrolDestination()
    {
        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;

        Vector3 randomDirection = Random.insideUnitSphere * patrolRadius + transform.position;
        if (NavMesh.SamplePosition(randomDirection, out NavMeshHit hit, patrolRadius, NavMesh.AllAreas))
        {
            agent.SetDestination(hit.position);
        }
    }

    #endregion

    #region Emisión de Ondas, Audio 3D de Pasos y Gizmos

    private void UpdateFootstepRipplesAndAudio()
    {
        if (playerTransform == null) return;
        if (agent.velocity.sqrMagnitude < MOVING_VELOCITY_THRESHOLD_SQR) return;
        if (Vector3.Distance(transform.position, playerTransform.position) > audibleStepDistance) return;

        bool isChasing = (currentStateType == EnemyStateType.Chase);
        float interval = isChasing ? chaseFootstepInterval : patrolFootstepInterval;
        footstepTimer += Time.deltaTime;

        if (footstepTimer >= interval)
        {
            footstepTimer = 0f;
            Vector3 footPosition = GetGroundFootPosition();

            if (emitVisualFootsteps && EnemyAndAmmoPoolManager.Instance != null)
            {
                EnemyAndAmmoPoolManager.Instance.SpawnFootstepRipple(footPosition, isChasing);
            }

            float stepPitch = isChasing
                ? Random.Range(CHASE_STEP_MIN_PITCH, CHASE_STEP_MAX_PITCH)
                : Random.Range(PATROL_STEP_MIN_PITCH, PATROL_STEP_MAX_PITCH);

            SoundList.Instance?.PlaySoundAtPosition(
                AudioNames.ENEMY_STEPS,
                footPosition,
                1f,
                stepPitch,
                AUDIO_SPATIAL_MIN_DISTANCE,
                audibleStepDistance);
        }
    }

    private Vector3 GetGroundFootPosition()
    {
        if (customFootPoint != null)
        {
            return customFootPoint.position + Vector3.up * footstepGroundOffsetY;
        }

        Vector3 currentPos = transform.position;
        float groundY = currentPos.y;

        if (enemyCollider != null)
        {
            groundY = enemyCollider.bounds.min.y;
        }
        else if (NavMesh.SamplePosition(currentPos, out NavMeshHit navHit, GROUND_NAVMESH_SAMPLE_DISTANCE, NavMesh.AllAreas))
        {
            groundY = navHit.position.y;
        }
        else if (agent != null)
        {
            groundY = currentPos.y - (agent.height * HALF_HEIGHT_FACTOR);
        }

        return new Vector3(currentPos.x, groundY + footstepGroundOffsetY, currentPos.z);
    }

    private void ResolvePlayerReference()
    {
        if (playerTransform != null) return;

        GameObject playerObj = GameObject.FindGameObjectWithTag(PLAYER_TAG);
        if (playerObj != null)
        {
            playerTransform = playerObj.transform;
        }
    }

    private void OnDrawGizmos()
    {
        if (!Application.isPlaying || blackboard == null) return;

        // Color de línea según la acción activa de Utility AI
        Color actionColor = Color.cyan;
        switch (blackboard.activeAction)
        {
            case UtilityActionType.Investigate: actionColor = Color.yellow; break;
            case UtilityActionType.Flank: actionColor = Color.magenta; break;
            case UtilityActionType.Chase: actionColor = Color.red; break;
            case UtilityActionType.CautiousReposition: actionColor = Color.green; break;
        }

        if (agent != null && agent.hasPath)
        {
            Gizmos.color = actionColor;
            Gizmos.DrawLine(transform.position + Vector3.up * 0.5f, agent.destination + Vector3.up * 0.5f);
            Gizmos.DrawSphere(agent.destination + Vector3.up * 0.25f, 0.22f);
        }

        // Radio de incertidumbre de Lógica Difusa alrededor del estímulo
        if (blackboard.hasActiveStimulus)
        {
            Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.45f);
            Gizmos.DrawWireSphere(blackboard.lastStimulusPosition, blackboard.fuzzySearchRadius);
        }
    }

    #endregion
}
