using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Inteligencia artificial del enemigo basada en el patrón State (Patrulla, Persecución y Ataque).
/// Calcula la posición exacta de la planta de los pies del cilindro/cápsula para que las ondas de ruido
/// salgan al ras del piso y nunca del estómago/centro del enemigo.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyBlindAI : MonoBehaviour
{
    // --- Constantes para umbrales de navegación y evitar "magic numbers" ---
    private const float PATROL_ARRIVAL_THRESHOLD = 0.5f;
    private const float CHASE_ARRIVAL_THRESHOLD = 0.6f;
    private const float MOVING_VELOCITY_THRESHOLD_SQR = 0.05f;
    private const float GROUND_RAYCAST_HEIGHT = 1.5f;
    private const float GROUND_RAYCAST_DISTANCE = 4f;

    public enum Estado
    {
        Patrulla,
        Persecucion,
        Ataque
    }

    [Header("Estado Actual (Patrón State)")]
    [Tooltip("Estado activo del enemigo en tiempo real.")]
    public Estado estadoActual = Estado.Patrulla;

    [Header("Configuración de Patrulla")]
    [Tooltip("Radio en metros para buscar puntos aleatorios de patrullaje.")]
    public float patrolRadius = 10f;
    [Tooltip("Segundos que el enemigo se detiene al llegar a un punto de patrulla.")]
    public float waitTimeAtPoint = 2f;
    [Tooltip("Velocidad del enemigo cuando camina patrullando (ajustada a 1 m/s).")]
    public float patrolSpeed = 1f;

    [Header("Configuración de Persecución y Ataque")]
    [Tooltip("Velocidad del enemigo al perseguir el origen de un ruido o destello (ajustada a 2 m/s).")]
    public float chaseSpeed = 2f;
    [Tooltip("Distancia en metros a la que alcanza y ataca al jugador cuerpo a cuerpo.")]
    public float attackDistance = 1.6f;

    [Header("Guía Visual de Ruido (Posición en los Pies)")]
    [Tooltip("Activa la emisión de aros cyan en el suelo cuando camina cerca del jugador.")]
    public bool emitVisualFootsteps = true;
    [Tooltip("Transform opcional en los pies del enemigo. Si se deja vacío, calcula automáticamente el punto más bajo del Collider/ Piso.")]
    public Transform customFootPoint;
    [Tooltip("Ajuste fino de altura Y sobre el suelo para las ondas de los pies (por defecto 0.03 para que no parpadee con el piso).")]
    public float footstepGroundOffsetY = 0.03f;
    [Tooltip("Intervalo en segundos entre cada onda de paso cuando camina en Patrulla.")]
    public float patrolFootstepInterval = 0.75f;
    [Tooltip("Intervalo más rápido en segundos entre cada onda cuando corre en Persecución.")]
    public float chaseFootstepInterval = 0.42f;
    [Tooltip("Distancia máxima al jugador dentro de la cual se dibujan las ondas de pasos en el piso.")]
    public float audibleStepDistance = 14f;

    private NavMeshAgent agent;
    private Collider enemyCollider;
    private float waitTimer = 0f;
    private float footstepTimer = 0f;
    private Vector3 ultimaPosicionDetectada;
    private Transform playerTransform;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        enemyCollider = GetComponentInChildren<Collider>();
    }

    void Start()
    {
        BuscarJugador();
    }

    void BuscarJugador()
    {
        if (playerTransform == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                playerTransform = playerObj.transform;
            }
        }
    }

    /// <summary>
    /// Inicializa o reinicia el enemigo al salir del Object Pool colocándolo de forma segura sobre el NavMesh.
    /// Permite escalar ligeramente su velocidad en niveles avanzados.
    /// </summary>
    public void ActivarDesdePool(Vector3 spawnPosition, float speedMultiplier = 1f)
    {
        if (agent == null) agent = GetComponent<NavMeshAgent>();
        if (enemyCollider == null) enemyCollider = GetComponentInChildren<Collider>();
        BuscarJugador();

        agent.enabled = false;
        transform.position = spawnPosition;
        gameObject.SetActive(true);
        agent.enabled = true;

        if (agent.isOnNavMesh)
        {
            agent.Warp(spawnPosition);
            estadoActual = Estado.Patrulla;
            agent.speed = patrolSpeed * speedMultiplier;
            waitTimer = 0f;
            footstepTimer = 0f;
            ElegirNuevoPuntoPatrulla();
        }
    }

    void Update()
    {
        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        if (Time.timeScale <= 0f) return;

        if (playerTransform != null && Vector3.Distance(transform.position, playerTransform.position) <= attackDistance)
        {
            EjecutarAtaque();
            return;
        }

        switch (estadoActual)
        {
            case Estado.Patrulla:
                ActualizarEstadoPatrulla();
                break;

            case Estado.Persecucion:
                ActualizarEstadoPersecucion();
                break;
        }

        ActualizarOndasDePasos();
    }

    void ActualizarEstadoPatrulla()
    {
        if (!agent.pathPending && agent.remainingDistance <= PATROL_ARRIVAL_THRESHOLD)
        {
            waitTimer += Time.deltaTime;
            if (waitTimer >= waitTimeAtPoint)
            {
                ElegirNuevoPuntoPatrulla();
                waitTimer = 0f;
            }
        }
    }

    void ActualizarEstadoPersecucion()
    {
        if (!agent.pathPending && agent.remainingDistance <= CHASE_ARRIVAL_THRESHOLD)
        {
            estadoActual = Estado.Patrulla;
            agent.speed = patrolSpeed;
            waitTimer = 0f;
            ElegirNuevoPuntoPatrulla();
        }
    }

    void EjecutarAtaque()
    {
        estadoActual = Estado.Ataque;
        if (EnemyAndAmmoPoolManager.Instance != null)
        {
            EnemyAndAmmoPoolManager.Instance.TriggerGameOver();
        }
        else
        {
            Time.timeScale = 0f;
        }
    }

    /// <summary>
    /// Calcula la altura exacta del suelo bajo los pies del enemigo (evitando que salga de su cintura/estómago)
    /// y solicita una onda al Object Pool.
    /// </summary>
    void ActualizarOndasDePasos()
    {
        if (!emitVisualFootsteps || playerTransform == null || EnemyAndAmmoPoolManager.Instance == null)
            return;

        if (agent.velocity.sqrMagnitude < MOVING_VELOCITY_THRESHOLD_SQR)
            return;

        float distToPlayer = Vector3.Distance(transform.position, playerTransform.position);
        if (distToPlayer > audibleStepDistance)
            return;

        float currentInterval = (estadoActual == Estado.Persecucion) ? chaseFootstepInterval : patrolFootstepInterval;
        footstepTimer += Time.deltaTime;

        if (footstepTimer >= currentInterval)
        {
            footstepTimer = 0f;
            bool isChasing = (estadoActual == Estado.Persecucion);
            Vector3 exactFootPos = ObtenerPosicionExactaDeLosPies();
            EnemyAndAmmoPoolManager.Instance.SpawnFootstepRipple(exactFootPos, isChasing);
        }
    }

    /// <summary>
    /// Obtiene la coordenada Y real al nivel del piso para que las ondas nunca salgan del centro del cilindro.
    /// Prioriza: 1) customFootPoint si fue asignado, 2) el borde inferior del Collider (bounds.min.y),
    /// 3) muestreo directo en el NavMesh bajo el enemigo.
    /// </summary>
    Vector3 ObtenerPosicionExactaDeLosPies()
    {
        if (customFootPoint != null)
        {
            return customFootPoint.position + Vector3.up * footstepGroundOffsetY;
        }

        Vector3 pos = transform.position;
        float groundY = pos.y;

        if (enemyCollider != null)
        {
            groundY = enemyCollider.bounds.min.y;
        }
        else if (NavMesh.SamplePosition(pos, out NavMeshHit navHit, GROUND_RAYCAST_DISTANCE, NavMesh.AllAreas))
        {
            groundY = navHit.position.y;
        }
        else if (agent != null)
        {
            groundY = pos.y - (agent.height * 0.5f);
        }

        return new Vector3(pos.x, groundY + footstepGroundOffsetY, pos.z);
    }

    public void EscucharEstimulo(Vector3 posicionOrigen)
    {
        if (!gameObject.activeInHierarchy || agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            return;

        estadoActual = Estado.Persecucion;
        agent.speed = chaseSpeed;
        ultimaPosicionDetectada = posicionOrigen;
        agent.SetDestination(ultimaPosicionDetectada);
    }

    public void EscucharEstímulo(Vector3 posicionOrigen)
    {
        EscucharEstimulo(posicionOrigen);
    }

    void ElegirNuevoPuntoPatrulla()
    {
        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return;

        Vector3 randomDirection = Random.insideUnitSphere * patrolRadius + transform.position;
        if (NavMesh.SamplePosition(randomDirection, out NavMeshHit hit, patrolRadius, NavMesh.AllAreas))
        {
            agent.SetDestination(hit.position);
        }
    }

    public void RecibirDisparo()
    {
        if (!gameObject.activeInHierarchy) return;

        if (EnemyAndAmmoPoolManager.Instance != null)
        {
            EnemyAndAmmoPoolManager.Instance.ReturnEnemyToPool(this);
        }
        else
        {
            gameObject.SetActive(false);
        }
    }
}