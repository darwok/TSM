using System;
using UnityEngine;

/// <summary>
/// Roles tácticos dinámicos asignados por la capa centralizada (HordeTacticalCoordinator)
/// dentro de la arquitectura multiagente híbrida.
/// </summary>
public enum AgentTacticalRole
{
    Patrol,
    Tracker,
    Flanker,
    Sentinel
}

/// <summary>
/// Acciones evaluadas continuamente por el sistema Utility AI de cada enemigo.
/// </summary>
public enum UtilityActionType
{
    Patrol,
    Investigate,
    Flank,
    Chase,
    CautiousReposition
}

/// <summary>
/// Pizarra individual (Blackboard) de cada agente enemigo.
/// Centraliza la memoria sensorial, las salidas continuas de Lógica Difusa, la evaluación táctica
/// del entorno, el rol multiagente y los puntajes de Utility AI para desacoplar todos los módulos
/// y facilitar su inspección en tiempo real.
/// </summary>
[Serializable]
public class EnemyBlackboard
{
    #region Percepción Sensorial

    [Header("Memoria Sensorial")]
    [Tooltip("Indica si el agente cuenta con un estímulo activo en memoria.")]
    public bool hasActiveStimulus;

    [Tooltip("Última coordenada exacta reportada por un estímulo o alerta aliada.")]
    public Vector3 lastStimulusPosition;

    [Tooltip("Coordenada estimada de búsqueda aplicando el desplazamiento por incertidumbre difusa.")]
    public Vector3 estimatedTargetPosition;

    [Tooltip("Categoría del último estímulo percibido.")]
    public StimulusType lastStimulusType;

    [Tooltip("Radio original del último estímulo percibido.")]
    public float lastStimulusRadius;

    [Tooltip("Instante (Time.time) en que se registró el último estímulo.")]
    public float lastStimulusTime;

    [Tooltip("Distancia entre el agente y el último estímulo al momento de percibirlo.")]
    public float lastStimulusDistance;

    [Tooltip("Factor de oclusión acústica por muros (0 = línea despejada, 1 = oclusión máxima).")]
    [Range(0f, 1f)]
    public float lastStimulusOcclusion;

    [Tooltip("Indica si el estímulo actual proviene de una comunicación táctica de otro agente.")]
    public bool isAlertFromAlly;

    #endregion

    #region Salidas de Lógica Difusa

    [Header("Lógica Difusa (Incertidumbre)")]
    [Tooltip("Certeza de detección defuzzificada (0 = nula, 1 = máxima).")]
    [Range(0f, 1f)]
    public float fuzzyCertainty;

    [Tooltip("Urgencia táctica defuzzificada (0 = calma, 1 = alerta máxima).")]
    [Range(0f, 1f)]
    public float fuzzyUrgency;

    [Tooltip("Radio de incertidumbre en metros para búsqueda alrededor del estímulo.")]
    public float fuzzySearchRadius;

    [Tooltip("Multiplicador de velocidad derivado de la urgencia difusa.")]
    public float fuzzySpeedFactor = 1f;

    [Tooltip("Último desglose de grados de pertenencia difusos para depuración.")]
    public FuzzyDebugSnapshot lastFuzzySnapshot;

    #endregion

    #region Evaluación Táctica del Entorno

    [Header("Evaluación Táctica del Entorno")]
    [Tooltip("Nivel de riesgo estimado en la posición actual del agente por disparos o bajas aliadas.")]
    [Range(0f, 1f)]
    public float localRiskLevel;

    [Tooltip("Destino táctico seleccionado (flanqueo, cobertura o puerta estratégica).")]
    public Vector3 tacticalDestination;

    [Tooltip("Indica si el agente tiene un destino táctico válido asignado.")]
    public bool hasTacticalDestination;

    [Tooltip("Puerta estratégica asignada cuando el agente cumple rol de Centinela.")]
    public ExitDoorController assignedChokepointDoor;

    #endregion

    #region Coordinación Multiagente

    [Header("Coordinación Multiagente")]
    [Tooltip("Rol táctico actual asignado por el coordinador central.")]
    public AgentTacticalRole assignedRole = AgentTacticalRole.Patrol;

    [Tooltip("Dirección lateral preferida de flanqueo (-1 izquierda, +1 derecha) para evitar apilamiento.")]
    public int flankSideSign = 1;

    #endregion

    #region Puntuaciones de Utility AI

    [Header("Utility AI (Puntajes Normalizados)")]
    [Tooltip("Acción actualmente seleccionada por el cerebro de utilidad.")]
    public UtilityActionType activeAction = UtilityActionType.Patrol;

    [Range(0f, 1f)] public float patrolUtility;
    [Range(0f, 1f)] public float investigateUtility;
    [Range(0f, 1f)] public float flankUtility;
    [Range(0f, 1f)] public float chaseUtility;
    [Range(0f, 1f)] public float cautiousRepositionUtility;

    #endregion

    #region Utilidades y Reinicio para Object Pool

    /// <summary>Segundos transcurridos desde la última percepción registrada.</summary>
    public float TimeSinceLastStimulus => hasActiveStimulus ? Mathf.Max(0f, Time.time - lastStimulusTime) : 999f;

    /// <summary>
    /// Limpia por completo la memoria del agente al ser reactivado desde el Object Pool,
    /// evitando arrastrar estado sucio de oleadas anteriores.
    /// </summary>
    public void ResetForPool()
    {
        hasActiveStimulus = false;
        lastStimulusPosition = Vector3.zero;
        estimatedTargetPosition = Vector3.zero;
        lastStimulusType = StimulusType.Footstep;
        lastStimulusRadius = 0f;
        lastStimulusTime = -999f;
        lastStimulusDistance = 999f;
        lastStimulusOcclusion = 0f;
        isAlertFromAlly = false;

        fuzzyCertainty = 0f;
        fuzzyUrgency = 0f;
        fuzzySearchRadius = 4f;
        fuzzySpeedFactor = 1f;
        lastFuzzySnapshot = default;

        localRiskLevel = 0f;
        tacticalDestination = Vector3.zero;
        hasTacticalDestination = false;
        assignedChokepointDoor = null;

        assignedRole = AgentTacticalRole.Patrol;
        flankSideSign = 1;

        activeAction = UtilityActionType.Patrol;
        patrolUtility = 0f;
        investigateUtility = 0f;
        flankUtility = 0f;
        chaseUtility = 0f;
        cautiousRepositionUtility = 0f;
    }

    #endregion
}
