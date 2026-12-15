using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Evaluador táctico del entorno para comportamiento estratégico.
/// Gestiona un mapa dinámico de riesgo (zonas de disparo o eliminación de aliados),
/// evalúa posiciones de flanqueo y cobertura sobre el NavMesh considerando oclusión física
/// y selecciona puertas o cuellos de botella estratégicos del grafo del nivel.
/// </summary>
public class TacticalEnvironmentEvaluator : MonoBehaviour
{
    #region Estructuras Internas

    /// <summary>Zona temporal de peligro generada por disparos o eliminación de un enemigo.</summary>
    public struct DangerZone
    {
        public Vector3 Position;
        public float Radius;
        public float InitialRisk;
        public float CreatedTime;
        public float Duration;

        public float GetCurrentRisk(float currentTime)
        {
            float elapsed = currentTime - CreatedTime;
            if (elapsed >= Duration || Duration <= 0f) return 0f;
            return InitialRisk * (1f - (elapsed / Duration));
        }
    }

    /// <summary>Registro de depuración de los últimos candidatos tácticos evaluados.</summary>
    public struct TacticalSampleDebug
    {
        public Vector3 Position;
        public float Score;
        public bool IsSelected;
    }

    #endregion

    #region Constantes

    private const float EYE_HEIGHT_OFFSET = 1.1f;
    private const float NAVMESH_SAMPLE_RADIUS = 3.5f;
    private const int COVER_SAMPLE_COUNT = 8;

    private static readonly float[] FLANK_ANGLES_DEGREES = { 65f, 95f, 125f, 45f };

    #endregion

    #region Singleton

    /// <summary>Instancia global activa del evaluador táctico del entorno.</summary>
    public static TacticalEnvironmentEvaluator Instance { get; private set; }

    #endregion

    #region Configuración en Inspector

    [Header("Mapa de Riesgo Dinámico")]
    [Tooltip("Radio en metros de la zona de peligro generada al morir un enemigo por disparo.")]
    public float deathDangerRadius = 9f;

    [Tooltip("Duración en segundos durante la cual persiste el riesgo en una zona de eliminación.")]
    public float deathDangerDuration = 22f;

    [Tooltip("Radio en metros de la zona de riesgo menor generada por un disparo del jugador.")]
    public float gunshotDangerRadius = 6f;

    [Tooltip("Duración en segundos del riesgo temporal por disparo.")]
    public float gunshotDangerDuration = 10f;

    [Header("Evaluación de Cobertura y Flanqueo")]
    [Tooltip("Máscara de capas considerada como obstáculos sólidos para evaluar cobertura y oclusión.")]
    public LayerMask obstacleLayerMask = ~0;

    [Tooltip("Distancia preferida (m) respecto al estímulo para posicionar un flanqueo táctico.")]
    public float preferredFlankDistance = 5.5f;

    [Tooltip("Radio de búsqueda (m) para seleccionar un punto de reposicionamiento o cobertura.")]
    public float coverSearchRadius = 8f;

    #endregion

    #region Estado Interno

    private readonly List<DangerZone> activeDangerZones = new List<DangerZone>();
    private readonly List<TacticalSampleDebug> lastDebugSamples = new List<TacticalSampleDebug>();
    private NavMeshPath reusablePath;

    /// <summary>Zonas de peligro activas para inspección y depuración.</summary>
    public IReadOnlyList<DangerZone> ActiveDangerZones => activeDangerZones;

    /// <summary>Últimos puntos tácticos evaluados para visualización con Gizmos.</summary>
    public IReadOnlyList<TacticalSampleDebug> LastDebugSamples => lastDebugSamples;

    #endregion

    #region Ciclo de Vida Unity

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        reusablePath = new NavMeshPath();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        PruneExpiredDangerZones();
    }

    #endregion

    #region Gestión del Mapa de Riesgo

    /// <summary>Registra una zona de peligro de alta severidad donde un enemigo fue eliminado.</summary>
    public void RegisterEnemyDeathZone(Vector3 deathPosition)
    {
        activeDangerZones.Add(new DangerZone
        {
            Position = deathPosition,
            Radius = deathDangerRadius,
            InitialRisk = 1.0f,
            CreatedTime = Time.time,
            Duration = deathDangerDuration
        });
    }

    /// <summary>Registra una zona de riesgo moderado en la coordenada donde el jugador disparó.</summary>
    public void RegisterGunshotZone(Vector3 shotOrigin)
    {
        activeDangerZones.Add(new DangerZone
        {
            Position = shotOrigin,
            Radius = gunshotDangerRadius,
            InitialRisk = 0.55f,
            CreatedTime = Time.time,
            Duration = gunshotDangerDuration
        });
    }

    /// <summary>Limpia todas las zonas de riesgo al iniciar un nuevo nivel.</summary>
    public void ClearAllDangerZones()
    {
        activeDangerZones.Clear();
        lastDebugSamples.Clear();
    }

    /// <summary>
    /// Evalúa el nivel de riesgo acumulado [0..1] en una coordenada del mapa.
    /// </summary>
    public float EvaluatePositionRisk(Vector3 worldPosition)
    {
        if (activeDangerZones.Count == 0) return 0f;

        float now = Time.time;
        float accumulatedRisk = 0f;

        for (int i = 0; i < activeDangerZones.Count; i++)
        {
            DangerZone zone = activeDangerZones[i];
            float dist = Vector3.Distance(worldPosition, zone.Position);
            if (dist >= zone.Radius) continue;

            float falloff = 1f - (dist / Mathf.Max(0.1f, zone.Radius));
            accumulatedRisk += zone.GetCurrentRisk(now) * falloff;
        }

        return Mathf.Clamp01(accumulatedRisk);
    }

    private void PruneExpiredDangerZones()
    {
        float now = Time.time;
        for (int i = activeDangerZones.Count - 1; i >= 0; i--)
        {
            if (activeDangerZones[i].GetCurrentRisk(now) <= 0.01f)
            {
                activeDangerZones.RemoveAt(i);
            }
        }
    }

    #endregion

    #region Selección Táctica de Posiciones, Flanqueo y Cobertura

    /// <summary>
    /// Calcula la mejor posición de flanqueo sobre el NavMesh alrededor de la amenaza,
    /// penalizando zonas de riesgo y premiando ángulos laterales con cobertura parcial.
    /// </summary>
    public bool TryFindFlankPosition(
        Vector3 agentPosition,
        Vector3 threatPosition,
        int preferredSideSign,
        out Vector3 bestPosition)
    {
        bestPosition = threatPosition;
        lastDebugSamples.Clear();

        Vector3 toAgent = agentPosition - threatPosition;
        toAgent.y = 0f;
        Vector3 baseDir = toAgent.sqrMagnitude > 0.01f ? toAgent.normalized : Vector3.forward;

        float bestScore = float.MinValue;
        bool found = false;
        int bestIndex = -1;

        int side = preferredSideSign >= 0 ? 1 : -1;

        for (int pass = 0; pass < 2; pass++)
        {
            int currentSide = pass == 0 ? side : -side;

            for (int i = 0; i < FLANK_ANGLES_DEGREES.Length; i++)
            {
                float angle = FLANK_ANGLES_DEGREES[i] * currentSide;
                Vector3 rotatedDir = Quaternion.Euler(0f, angle, 0f) * baseDir;
                Vector3 rawCandidate = threatPosition + rotatedDir * preferredFlankDistance;

                if (!NavMesh.SamplePosition(rawCandidate, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
                    continue;

                if (!HasReachablePath(agentPosition, hit.position))
                    continue;

                float risk = EvaluatePositionRisk(hit.position);
                bool hasCoverFromThreat = HasLineBlockedByObstacle(hit.position, threatPosition);
                float travelDist = Vector3.Distance(agentPosition, hit.position);
                float distToThreat = Vector3.Distance(hit.position, threatPosition);

                // Puntuación estratégica combinada
                float score = 1.0f;
                score -= risk * 0.85f;
                score += hasCoverFromThreat ? 0.35f : 0f;
                score -= Mathf.Clamp01(travelDist / 25f) * 0.30f;
                score -= Mathf.Abs(distToThreat - preferredFlankDistance) * 0.06f;
                if (pass == 0) score += 0.12f; // Preferencia por el lado asignado por el coordinador

                int sampleIdx = lastDebugSamples.Count;
                lastDebugSamples.Add(new TacticalSampleDebug
                {
                    Position = hit.position,
                    Score = score,
                    IsSelected = false
                });

                if (score > bestScore)
                {
                    bestScore = score;
                    bestPosition = hit.position;
                    bestIndex = sampleIdx;
                    found = true;
                }
            }
        }

        if (found && bestIndex >= 0 && bestIndex < lastDebugSamples.Count)
        {
            TacticalSampleDebug chosen = lastDebugSamples[bestIndex];
            chosen.IsSelected = true;
            lastDebugSamples[bestIndex] = chosen;
        }

        return found;
    }

    /// <summary>
    /// Busca una posición de cobertura o reposicionamiento seguro lejos de las zonas de riesgo
    /// y preferentemente oculta tras un obstáculo sólido respecto a la amenaza.
    /// </summary>
    public bool TryFindCoverPosition(
        Vector3 agentPosition,
        Vector3 threatPosition,
        out Vector3 bestCoverPosition)
    {
        bestCoverPosition = agentPosition;
        lastDebugSamples.Clear();

        float bestScore = float.MinValue;
        bool found = false;
        int bestIndex = -1;

        for (int i = 0; i < COVER_SAMPLE_COUNT; i++)
        {
            float angle = (360f / COVER_SAMPLE_COUNT) * i;
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            Vector3 rawCandidate = agentPosition + dir * coverSearchRadius;

            if (!NavMesh.SamplePosition(rawCandidate, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
                continue;

            if (!HasReachablePath(agentPosition, hit.position))
                continue;

            float risk = EvaluatePositionRisk(hit.position);
            bool blockedByWall = HasLineBlockedByObstacle(hit.position, threatPosition);
            float distFromThreat = Vector3.Distance(hit.position, threatPosition);

            float score = 0.5f;
            score += blockedByWall ? 0.55f : -0.15f;
            score -= risk * 0.90f;
            score += Mathf.Clamp01(distFromThreat / 16f) * 0.35f;

            int sampleIdx = lastDebugSamples.Count;
            lastDebugSamples.Add(new TacticalSampleDebug
            {
                Position = hit.position,
                Score = score,
                IsSelected = false
            });

            if (score > bestScore)
            {
                bestScore = score;
                bestCoverPosition = hit.position;
                bestIndex = sampleIdx;
                found = true;
            }
        }

        if (found && bestIndex >= 0 && bestIndex < lastDebugSamples.Count)
        {
            TacticalSampleDebug chosen = lastDebugSamples[bestIndex];
            chosen.IsSelected = true;
            lastDebugSamples[bestIndex] = chosen;
        }

        return found;
    }

    /// <summary>
    /// Identifica la puerta estratégica (cuello de botella o salida) más relevante cerca de la amenaza
    /// para que un agente con rol Centinela corte posibles rutas de escape.
    /// </summary>
    public bool TryFindStrategicChokepoint(
        Vector3 agentPosition,
        Vector3 threatPosition,
        out Vector3 guardPosition,
        out ExitDoorController chosenDoor)
    {
        guardPosition = threatPosition;
        chosenDoor = null;

        if (EnemyAndAmmoPoolManager.Instance == null) return false;
        IReadOnlyList<ExitDoorController> doors = EnemyAndAmmoPoolManager.Instance.AllActiveDoors;
        if (doors == null || doors.Count == 0) return false;

        float bestScore = float.MinValue;

        for (int i = 0; i < doors.Count; i++)
        {
            ExitDoorController door = doors[i];
            if (door == null || !door.gameObject.activeInHierarchy) continue;
            if (door.currentState == ExitDoorController.DoorState.SealedInactive) continue;

            if (!NavMesh.SamplePosition(door.transform.position, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
                continue;

            if (!HasReachablePath(agentPosition, hit.position))
                continue;

            float distToThreat = Vector3.Distance(hit.position, threatPosition);
            float distToAgent = Vector3.Distance(hit.position, agentPosition);
            float risk = EvaluatePositionRisk(hit.position);

            // Priorizar la puerta Exit desbloqueada o puertas abiertas/desbloqueadas cercanas a la amenaza
            float strategicBonus = 0f;
            if (door.isFinalExitDoor) strategicBonus += 0.50f;
            if (door.currentState == ExitDoorController.DoorState.UnlockedBlinking) strategicBonus += 0.35f;
            else if (door.currentState == ExitDoorController.DoorState.Open ||
                     door.currentState == ExitDoorController.DoorState.FreePassageOpen) strategicBonus += 0.20f;

            float score = strategicBonus - (distToThreat * 0.03f) - (distToAgent * 0.015f) - (risk * 0.5f);

            if (score > bestScore)
            {
                bestScore = score;
                guardPosition = hit.position;
                chosenDoor = door;
            }
        }

        return chosenDoor != null;
    }

    private bool HasReachablePath(Vector3 from, Vector3 to)
    {
        if (reusablePath == null) reusablePath = new NavMeshPath();
        return NavMesh.CalculatePath(from, to, NavMesh.AllAreas, reusablePath) &&
               reusablePath.status == NavMeshPathStatus.PathComplete;
    }

    private bool HasLineBlockedByObstacle(Vector3 from, Vector3 to)
    {
        Vector3 start = from + Vector3.up * EYE_HEIGHT_OFFSET;
        Vector3 end = to + Vector3.up * EYE_HEIGHT_OFFSET;

        if (Physics.Linecast(start, end, out RaycastHit hit, obstacleLayerMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider != null &&
                !hit.collider.CompareTag("Player") &&
                hit.collider.GetComponent<EnemyBlindAI>() == null)
            {
                return true;
            }
        }
        return false;
    }

    #endregion

    #region Visualización Gizmos

    private void OnDrawGizmos()
    {
        if (!Application.isPlaying) return;

        // Zonas de riesgo en rojo translúcido
        float now = Time.time;
        for (int i = 0; i < activeDangerZones.Count; i++)
        {
            DangerZone z = activeDangerZones[i];
            float risk = z.GetCurrentRisk(now);
            if (risk <= 0.01f) continue;

            Gizmos.color = new Color(1f, 0.15f, 0.15f, Mathf.Clamp(risk * 0.35f, 0.08f, 0.35f));
            Gizmos.DrawSphere(z.Position, z.Radius);
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.85f);
            Gizmos.DrawWireSphere(z.Position, z.Radius);
        }

        // Muestras tácticas recientes
        for (int i = 0; i < lastDebugSamples.Count; i++)
        {
            TacticalSampleDebug sample = lastDebugSamples[i];
            Gizmos.color = sample.IsSelected ? Color.green : new Color(1f, 0.85f, 0.1f, 0.65f);
            Gizmos.DrawSphere(sample.Position + Vector3.up * 0.25f, sample.IsSelected ? 0.32f : 0.18f);
        }
    }

    #endregion
}
