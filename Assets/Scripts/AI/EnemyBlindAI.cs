using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

/// <summary>
/// Contexto principal del agente enemigo basado en NavMeshAgent y una máquina de estados polimórfica (IEnemyState).
/// Implementa ISensoryListener para reaccionar a estímulos ambientales sin acoplamiento directo con el jugador,
/// gestiona las ondas visuales de pasos y reproduce los efectos sonoros 3D de pasos (acelerados en persecución)
/// y eliminación del enemigo.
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
    private const string PLAYER_TAG = "Player";

    #endregion

    #region Configuración de Inspector

    [Header("Estado Actual (Patrón State)")]
    [FormerlySerializedAs("estadoActual")]
    [Tooltip("Estado activo del enemigo en tiempo de ejecución.")]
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

    #region Estado Interno y Máquina de Estados

    private NavMeshAgent agent;
    private Collider enemyCollider;
    private Transform playerTransform;
    private float footstepTimer = 0f;
    private float currentSpeedMultiplier = 1f;

    private IEnemyState currentState;

    /// <summary>Instancia reutilizable del estado de patrullaje.</summary>
    public EnemyPatrolState PatrolState { get; private set; }

    /// <summary>Instancia reutilizable del estado de persecución.</summary>
    public EnemyChaseState ChaseState { get; private set; }

    /// <summary>Instancia reutilizable del estado de ataque.</summary>
    public EnemyAttackState AttackState { get; private set; }

    /// <summary>Componente NavMeshAgent asociado a este enemigo.</summary>
    public NavMeshAgent Agent => agent;

    /// <summary>Última posición registrada de un estímulo detectado.</summary>
    public Vector3 LastDetectedStimulusPosition { get; set; }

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

        PatrolState = new EnemyPatrolState();
        ChaseState = new EnemyChaseState();
        AttackState = new EnemyAttackState();
    }

    private void Start()
    {
        ResolvePlayerReference();
    }

    private void Update()
    {
        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        if (Time.timeScale <= 0f) return;

        if (playerTransform != null && Vector3.Distance(transform.position, playerTransform.position) <= attackDistance)
        {
            if (currentState != AttackState)
            {
                TransitionToState(AttackState);
            }
            return;
        }

        currentState?.Tick(this, Time.deltaTime);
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
        ResolvePlayerReference();

        currentSpeedMultiplier = Mathf.Max(0.1f, speedMultiplier);
        footstepTimer = 0f;

        agent.enabled = false;
        transform.position = spawnPosition;
        gameObject.SetActive(true);
        agent.enabled = true;

        if (agent.isOnNavMesh)
        {
            agent.Warp(spawnPosition);
            TransitionToState(PatrolState);
        }
    }

    /// <summary>
    /// Realiza una transición controlada hacia un nuevo estado de la máquina de estados.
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
    /// Procesa un impacto de arma de fuego, reproduce el sonido 3D de eliminación y devuelve al agente al Object Pool.
    /// </summary>
    public void TakeShotDamage()
    {
        if (!gameObject.activeInHierarchy) return;

        SoundList.Instance?.PlaySoundAtPosition(
            AudioNames.ENEMY_DEATH,
            transform.position,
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

    #region Percepción y Navegación

    /// <inheritdoc />
    public void OnStimulusDetected(SensoryStimulus stimulus)
    {
        if (!gameObject.activeInHierarchy || agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            return;

        currentState?.OnStimulusDetected(this, stimulus);
    }

    /// <summary>Actualiza la velocidad del NavMeshAgent de forma segura.</summary>
    public void SetAgentSpeed(float speed)
    {
        if (agent != null) agent.speed = speed;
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

    #region Emisión de Ondas, Audio 3D de Pasos y Utilidades

    /// <summary>
    /// Controla la cadencia de ondas visuales y audio posicional 3D de pasos.
    /// Durante la persecución reduce el intervalo entre pasos y eleva el tono (pitch) para reflejar mayor velocidad.
    /// </summary>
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

    /// <summary>
    /// Calcula la coordenada Y real sobre el suelo utilizando el punto personalizado, la base del Collider o el NavMesh.
    /// </summary>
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

    #endregion
}
