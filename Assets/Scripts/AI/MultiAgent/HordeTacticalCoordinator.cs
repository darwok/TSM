using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Estado global del escuadrón gestionado por la capa centralizada del sistema multiagente.
/// </summary>
public enum SquadTacticalMode
{
    Dormant,
    Searching,
    CoordinatedHunt
}

/// <summary>
/// Coordinador Multiagente (arquitectura híbrida Centralizada + Descentralizada).
/// Capa centralizada: mantiene una pizarra compartida (Shared Blackboard), propaga alertas
/// tácticas dentro de un radio acústico de manada y asigna roles complementarios
/// (Tracker, Flanker, Sentinel) para evitar que los enemigos se amontonen en un solo punto.
/// Capa descentralizada: cada EnemyBlindAI mantiene autonomía total mediante Lógica Difusa y Utility AI.
/// </summary>
public class HordeTacticalCoordinator : MonoBehaviour
{
    #region Constantes

    private const float ROLE_REASSIGN_INTERVAL = 0.5f;
    private const float SHARED_ALERT_DECAY_TIME = 12f;

    #endregion

    #region Singleton

    /// <summary>Instancia global activa del coordinador multiagente.</summary>
    public static HordeTacticalCoordinator Instance { get; private set; }

    #endregion

    #region Configuración en Inspector

    [Header("Comunicación Multiagente")]
    [Tooltip("Radio máximo (m) al que un enemigo puede propagar una alerta táctica a sus aliados.")]
    public float allyCommunicationRadius = 26f;

    [Tooltip("Certeza difusa mínima requerida para compartir una alerta con la manada.")]
    [Range(0.1f, 0.9f)]
    public float minCertaintyToShareAlert = 0.42f;

    [Tooltip("Cantidad máxima simultánea de agentes con rol Tracker (persecución directa).")]
    public int maxTrackers = 1;

    [Tooltip("Cantidad máxima simultánea de agentes con rol Flanker (corte lateral).")]
    public int maxFlankers = 2;

    #endregion

    #region Pizarra Compartida (Shared Blackboard)

    private readonly List<EnemyBlindAI> activeAgents = new List<EnemyBlindAI>();
    private readonly List<EnemyBlindAI> sortedBuffer = new List<EnemyBlindAI>();

    private float nextRoleAssignTime = 0f;

    /// <summary>Modo táctico actual del escuadrón.</summary>
    public SquadTacticalMode CurrentSquadMode { get; private set; } = SquadTacticalMode.Dormant;

    /// <summary>Última posición de amenaza confirmada en la pizarra compartida.</summary>
    public Vector3 SharedThreatPosition { get; private set; }

    /// <summary>Tipo del último estímulo compartido.</summary>
    public StimulusType SharedThreatType { get; private set; }

    /// <summary>Certeza máxima reportada actualmente en la pizarra compartida.</summary>
    public float SharedThreatCertainty { get; private set; }

    /// <summary>Instante en que se actualizó la amenaza compartida.</summary>
    public float SharedThreatTime { get; private set; } = -999f;

    /// <summary>Lista de solo lectura de agentes enemigos activos en la partida.</summary>
    public IReadOnlyList<EnemyBlindAI> ActiveAgents => activeAgents;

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
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        UpdateSharedAlertDecay();

        if (Time.time >= nextRoleAssignTime)
        {
            nextRoleAssignTime = Time.time + ROLE_REASSIGN_INTERVAL;
            ReassignTacticalRoles();
        }
    }

    #endregion

    #region Registro de Agentes y Ciclo de Nivel

    /// <summary>Registra un enemigo al activarse desde el Object Pool.</summary>
    public void RegisterAgent(EnemyBlindAI agent)
    {
        if (agent == null || activeAgents.Contains(agent)) return;
        activeAgents.Add(agent);
    }

    /// <summary>Retira un enemigo cuando regresa al Object Pool o es desactivado.</summary>
    public void UnregisterAgent(EnemyBlindAI agent)
    {
        if (agent == null) return;
        activeAgents.Remove(agent);
    }

    /// <summary>Notifica la eliminación de un agente por disparo para actualizar el mapa de riesgo táctico.</summary>
    public void ReportAgentEliminated(EnemyBlindAI agent, Vector3 deathPosition)
    {
        UnregisterAgent(agent);

        if (TacticalEnvironmentEvaluator.Instance != null)
        {
            TacticalEnvironmentEvaluator.Instance.RegisterEnemyDeathZone(deathPosition);
        }

        // Propagar la alerta de disparo mortal a aliados cercanos
        SensoryStimulus deathAlert = new SensoryStimulus(deathPosition, StimulusType.Gunshot, allyCommunicationRadius);
        BroadcastToNearbyAllies(agent, deathAlert, 0.72f);
    }

    /// <summary>Reinicia la pizarra compartida al comenzar un nuevo nivel.</summary>
    public void ResetForNewLevel()
    {
        activeAgents.Clear();
        CurrentSquadMode = SquadTacticalMode.Dormant;
        SharedThreatPosition = Vector3.zero;
        SharedThreatCertainty = 0f;
        SharedThreatTime = -999f;

        if (TacticalEnvironmentEvaluator.Instance != null)
        {
            TacticalEnvironmentEvaluator.Instance.ClearAllDangerZones();
        }
    }

    #endregion

    #region Comunicación Táctica y Asignación de Roles

    /// <summary>
    /// Recibe un reporte sensorial de un agente y, si supera el umbral difuso, actualiza la pizarra
    /// compartida y propaga la alerta a los aliados dentro del radio de comunicación.
    /// </summary>
    public void ReportStimulusFromAgent(EnemyBlindAI reporter, SensoryStimulus stimulus, float reporterCertainty)
    {
        if (reporterCertainty < minCertaintyToShareAlert) return;

        bool isNewerOrStronger =
            (Time.time - SharedThreatTime > 1.5f) ||
            (reporterCertainty >= SharedThreatCertainty - 0.1f);

        if (isNewerOrStronger)
        {
            SharedThreatPosition = stimulus.OriginPosition;
            SharedThreatType = stimulus.Type;
            SharedThreatCertainty = reporterCertainty;
            SharedThreatTime = Time.time;
            CurrentSquadMode = reporterCertainty >= 0.65f
                ? SquadTacticalMode.CoordinatedHunt
                : SquadTacticalMode.Searching;
        }

        BroadcastToNearbyAllies(reporter, stimulus, reporterCertainty);
    }

    private void BroadcastToNearbyAllies(EnemyBlindAI sender, SensoryStimulus stimulus, float sourceCertainty)
    {
        for (int i = 0; i < activeAgents.Count; i++)
        {
            EnemyBlindAI ally = activeAgents[i];
            if (ally == null || ally == sender || !ally.gameObject.activeInHierarchy) continue;

            float distToSender = sender != null
                ? Vector3.Distance(ally.transform.position, sender.transform.position)
                : Vector3.Distance(ally.transform.position, stimulus.OriginPosition);

            if (distToSender <= allyCommunicationRadius)
            {
                ally.ReceiveSharedSquadAlert(stimulus, sourceCertainty);
            }
        }
    }

    private void UpdateSharedAlertDecay()
    {
        if (CurrentSquadMode == SquadTacticalMode.Dormant) return;

        float elapsed = Time.time - SharedThreatTime;
        if (elapsed >= SHARED_ALERT_DECAY_TIME)
        {
            SharedThreatCertainty = 0f;
            CurrentSquadMode = SquadTacticalMode.Dormant;
            return;
        }

        SharedThreatCertainty = Mathf.Clamp01(SharedThreatCertainty * (1f - (Time.deltaTime / SHARED_ALERT_DECAY_TIME)));
        if (SharedThreatCertainty < 0.2f)
        {
            CurrentSquadMode = SquadTacticalMode.Searching;
        }
    }

    /// <summary>
    /// Asigna roles complementarios (Tracker, Flanker izquierdo/derecho, Sentinel) a los agentes
    /// activos según su cercanía a la amenaza compartida.
    /// </summary>
    private void ReassignTacticalRoles()
    {
        activeAgents.RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);
        if (activeAgents.Count == 0) return;

        if (CurrentSquadMode == SquadTacticalMode.Dormant)
        {
            for (int i = 0; i < activeAgents.Count; i++)
            {
                activeAgents[i].Blackboard.assignedRole = AgentTacticalRole.Patrol;
                activeAgents[i].Blackboard.assignedChokepointDoor = null;
            }
            return;
        }

        sortedBuffer.Clear();
        sortedBuffer.AddRange(activeAgents);

        Vector3 threatPos = SharedThreatPosition;
        sortedBuffer.Sort((a, b) =>
        {
            float distA = Vector3.SqrMagnitude(a.transform.position - threatPos);
            float distB = Vector3.SqrMagnitude(b.transform.position - threatPos);
            return distA.CompareTo(distB);
        });

        int trackersAssigned = 0;
        int flankersAssigned = 0;

        for (int i = 0; i < sortedBuffer.Count; i++)
        {
            EnemyBlindAI agent = sortedBuffer[i];
            EnemyBlackboard bb = agent.Blackboard;

            // Si el agente no tiene ninguna señal activa ni compartida, permanece en patrulla
            if (!bb.hasActiveStimulus && bb.fuzzyCertainty < 0.15f)
            {
                bb.assignedRole = AgentTacticalRole.Patrol;
                continue;
            }

            if (trackersAssigned < maxTrackers)
            {
                bb.assignedRole = AgentTacticalRole.Tracker;
                trackersAssigned++;
            }
            else if (flankersAssigned < maxFlankers)
            {
                bb.assignedRole = AgentTacticalRole.Flanker;
                bb.flankSideSign = (flankersAssigned % 2 == 0) ? 1 : -1;
                flankersAssigned++;
            }
            else
            {
                bb.assignedRole = AgentTacticalRole.Sentinel;
            }
        }
    }

    #endregion
}
