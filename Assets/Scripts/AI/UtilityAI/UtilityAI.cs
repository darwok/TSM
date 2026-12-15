using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Contrato modular para cualquier acción evaluable por el motor de Utility AI.
/// Permite añadir o ajustar comportamientos sin modificar el cerebro principal (Open/Closed).
/// </summary>
public interface IUtilityAction
{
    UtilityActionType ActionType { get; }
    string ActionName { get; }
    float EvaluateUtility(EnemyBlindAI agent, EnemyBlackboard bb);
    void Enter(EnemyBlindAI agent, EnemyBlackboard bb);
    void Tick(EnemyBlindAI agent, EnemyBlackboard bb, float deltaTime);
    void Exit(EnemyBlindAI agent, EnemyBlackboard bb);
}

/// <summary>
/// Motor de Utility AI por agente. Evalúa periódicamente todas las acciones registradas,
/// aplica una pequeña histéresis para evitar oscilaciones y escribe todos los puntajes
/// en el Blackboard del enemigo para máxima trazabilidad.
/// </summary>
public class UtilityBrain
{
    #region Constantes

    private const float EVALUATION_INTERVAL = 0.22f;
    private const float HYSTERESIS_BONUS = 0.07f;

    #endregion

    private readonly List<IUtilityAction> actions = new List<IUtilityAction>();
    private IUtilityAction currentAction;
    private float evalTimer = 0f;

    /// <summary>Acción actualmente ejecutándose.</summary>
    public IUtilityAction CurrentAction => currentAction;

    public UtilityBrain()
    {
        actions.Add(new PatrolUtilityAction());
        actions.Add(new InvestigateUtilityAction());
        actions.Add(new FlankUtilityAction());
        actions.Add(new ChaseUtilityAction());
        actions.Add(new CautiousRepositionUtilityAction());
    }

    /// <summary>Reinicia el cerebro al salir del Object Pool iniciando en Patrulla.</summary>
    public void ResetToPatrol(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        currentAction?.Exit(agent, bb);
        evalTimer = 0f;
        currentAction = actions[0];
        bb.activeAction = currentAction.ActionType;
        currentAction.Enter(agent, bb);
    }

    /// <summary>Fuerza una reevaluación inmediata (por ejemplo al percibir un estímulo nuevo).</summary>
    public void ForceEvaluate(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        evalTimer = EVALUATION_INTERVAL;
        EvaluateAndSwitchIfNeeded(agent, bb);
    }

    /// <summary>Actualiza la evaluación periódica y ejecuta el Tick de la acción activa.</summary>
    public void Tick(EnemyBlindAI agent, EnemyBlackboard bb, float deltaTime)
    {
        evalTimer += deltaTime;
        if (evalTimer >= EVALUATION_INTERVAL)
        {
            evalTimer = 0f;
            EvaluateAndSwitchIfNeeded(agent, bb);
        }

        currentAction?.Tick(agent, bb, deltaTime);
    }

    private void EvaluateAndSwitchIfNeeded(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        IUtilityAction bestAction = null;
        float bestScore = float.MinValue;

        for (int i = 0; i < actions.Count; i++)
        {
            IUtilityAction action = actions[i];
            float rawScore = Mathf.Clamp01(action.EvaluateUtility(agent, bb));
            WriteScoreToBlackboard(bb, action.ActionType, rawScore);

            float effectiveScore = (action == currentAction) ? rawScore + HYSTERESIS_BONUS : rawScore;
            if (effectiveScore > bestScore)
            {
                bestScore = effectiveScore;
                bestAction = action;
            }
        }

        if (bestAction != null && bestAction != currentAction)
        {
            currentAction?.Exit(agent, bb);
            currentAction = bestAction;
            bb.activeAction = currentAction.ActionType;
            currentAction.Enter(agent, bb);
        }
    }

    private static void WriteScoreToBlackboard(EnemyBlackboard bb, UtilityActionType type, float score)
    {
        switch (type)
        {
            case UtilityActionType.Patrol: bb.patrolUtility = score; break;
            case UtilityActionType.Investigate: bb.investigateUtility = score; break;
            case UtilityActionType.Flank: bb.flankUtility = score; break;
            case UtilityActionType.Chase: bb.chaseUtility = score; break;
            case UtilityActionType.CautiousReposition: bb.cautiousRepositionUtility = score; break;
        }
    }
}

#region Acciones Concretas de Utility AI

/// <summary>
/// Acción base de patrullaje autónomo sobre el NavMesh cuando no existen estímulos confiables.
/// </summary>
public class PatrolUtilityAction : IUtilityAction
{
    private const float ARRIVAL_THRESHOLD = 0.65f;
    private float waitTimer;

    public UtilityActionType ActionType => UtilityActionType.Patrol;
    public string ActionName => "Patrol";

    public float EvaluateUtility(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        // Utilidad inversamente proporcional a la certeza difusa
        float baseScore = 0.34f + (1f - bb.fuzzyCertainty) * 0.42f;
        if (bb.assignedRole == AgentTacticalRole.Patrol) baseScore += 0.12f;
        return Mathf.Clamp01(baseScore);
    }

    public void Enter(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        waitTimer = 0f;
        bb.hasTacticalDestination = false;
        agent.SyncVisualState(EnemyStateType.Patrol);
        agent.SetAgentSpeed(agent.EffectivePatrolSpeed);
        agent.SelectRandomPatrolDestination();
    }

    public void Tick(EnemyBlindAI agent, EnemyBlackboard bb, float deltaTime)
    {
        if (!agent.Agent.pathPending && agent.Agent.remainingDistance <= ARRIVAL_THRESHOLD)
        {
            waitTimer += deltaTime;
            if (waitTimer >= agent.waitTimeAtPoint)
            {
                agent.SelectRandomPatrolDestination();
                waitTimer = 0f;
            }
        }
    }

    public void Exit(EnemyBlindAI agent, EnemyBlackboard bb) => waitTimer = 0f;
}

/// <summary>
/// Acción de investigación bajo incertidumbre: acude a la zona estimada (con radio difuso)
/// o vigila una puerta estratégica cuando el coordinador asigna el rol Centinela.
/// </summary>
public class InvestigateUtilityAction : IUtilityAction
{
    private const float ARRIVAL_THRESHOLD = 0.9f;
    private const float SWEEP_INTERVAL = 2.2f;
    private float sweepTimer;

    public UtilityActionType ActionType => UtilityActionType.Investigate;
    public string ActionName => "Investigate";

    public float EvaluateUtility(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        if (!bb.hasActiveStimulus && bb.fuzzyCertainty < 0.12f) return 0.05f;

        // Curva en campana centrada en certeza media (0.45)
        float bellCurve = 1f - Mathf.Clamp01(Mathf.Abs(bb.fuzzyCertainty - 0.45f) / 0.45f);
        float score = 0.25f + (bellCurve * 0.55f);

        if (bb.assignedRole == AgentTacticalRole.Sentinel) score += 0.25f;
        if (bb.isAlertFromAlly) score += 0.08f;

        return Mathf.Clamp01(score);
    }

    public void Enter(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        sweepTimer = 0f;
        agent.SyncVisualState(EnemyStateType.Patrol);
        float speed = Mathf.Lerp(agent.EffectivePatrolSpeed, agent.EffectiveChaseSpeed, 0.45f) * bb.fuzzySpeedFactor;
        agent.SetAgentSpeed(speed);
        AssignInvestigationTarget(agent, bb);
    }

    public void Tick(EnemyBlindAI agent, EnemyBlackboard bb, float deltaTime)
    {
        float speed = Mathf.Lerp(agent.EffectivePatrolSpeed, agent.EffectiveChaseSpeed, 0.45f) * bb.fuzzySpeedFactor;
        agent.SetAgentSpeed(speed);

        if (!agent.Agent.pathPending && agent.Agent.remainingDistance <= ARRIVAL_THRESHOLD)
        {
            sweepTimer += deltaTime;
            if (sweepTimer >= SWEEP_INTERVAL)
            {
                sweepTimer = 0f;
                AssignLocalSweepPoint(agent, bb);
            }
        }
    }

    public void Exit(EnemyBlindAI agent, EnemyBlackboard bb) => sweepTimer = 0f;

    private static void AssignInvestigationTarget(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        // Si es Centinela, priorizar el cuello de botella / puerta estratégica cercana a la amenaza
        if (bb.assignedRole == AgentTacticalRole.Sentinel && TacticalEnvironmentEvaluator.Instance != null)
        {
            if (TacticalEnvironmentEvaluator.Instance.TryFindStrategicChokepoint(
                agent.transform.position,
                bb.lastStimulusPosition,
                out Vector3 guardPos,
                out ExitDoorController door))
            {
                bb.assignedChokepointDoor = door;
                bb.tacticalDestination = guardPos;
                bb.hasTacticalDestination = true;
                agent.MoveToPosition(guardPos);
                return;
            }
        }

        bb.tacticalDestination = bb.estimatedTargetPosition;
        bb.hasTacticalDestination = true;
        agent.MoveToPosition(bb.estimatedTargetPosition);
    }

    private static void AssignLocalSweepPoint(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        float radius = Mathf.Clamp(bb.fuzzySearchRadius, 1.5f, 6.5f);
        Vector2 offset = Random.insideUnitCircle * radius;
        Vector3 candidate = bb.lastStimulusPosition + new Vector3(offset.x, 0f, offset.y);

        if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, radius, NavMesh.AllAreas))
        {
            bb.tacticalDestination = hit.position;
            agent.MoveToPosition(hit.position);
        }
    }
}

/// <summary>
/// Acción táctica de flanqueo: selecciona una posición lateral o de corte de ruta evitando
/// líneas de fuego de alto riesgo. Se potencia cuando el coordinador asigna el rol Flanker.
/// </summary>
public class FlankUtilityAction : IUtilityAction
{
    private const float REPATH_INTERVAL = 2.0f;
    private float repathTimer;

    public UtilityActionType ActionType => UtilityActionType.Flank;
    public string ActionName => "Flank";

    public float EvaluateUtility(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        if (!bb.hasActiveStimulus || bb.fuzzyCertainty < 0.28f) return 0.02f;

        float score = bb.fuzzyCertainty * 0.58f;
        if (bb.assignedRole == AgentTacticalRole.Flanker) score += 0.34f;
        if (bb.localRiskLevel > 0.25f) score += bb.localRiskLevel * 0.24f;

        return Mathf.Clamp01(score);
    }

    public void Enter(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        repathTimer = 0f;
        agent.SyncVisualState(EnemyStateType.Chase);
        agent.SetAgentSpeed(agent.EffectiveChaseSpeed * 0.92f * bb.fuzzySpeedFactor);
        ComputeAndMoveToFlank(agent, bb);
    }

    public void Tick(EnemyBlindAI agent, EnemyBlackboard bb, float deltaTime)
    {
        repathTimer += deltaTime;
        if (repathTimer >= REPATH_INTERVAL || (!agent.Agent.pathPending && agent.Agent.remainingDistance <= 1.0f))
        {
            repathTimer = 0f;
            ComputeAndMoveToFlank(agent, bb);
        }
    }

    public void Exit(EnemyBlindAI agent, EnemyBlackboard bb) => repathTimer = 0f;

    private static void ComputeAndMoveToFlank(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        if (TacticalEnvironmentEvaluator.Instance != null &&
            TacticalEnvironmentEvaluator.Instance.TryFindFlankPosition(
                agent.transform.position,
                bb.lastStimulusPosition,
                bb.flankSideSign,
                out Vector3 flankPos))
        {
            bb.tacticalDestination = flankPos;
            bb.hasTacticalDestination = true;
            agent.MoveToPosition(flankPos);
            return;
        }

        agent.MoveToPosition(bb.estimatedTargetPosition);
    }
}

/// <summary>
/// Acción de persecución directa de alta certeza hacia el origen del estímulo.
/// </summary>
public class ChaseUtilityAction : IUtilityAction
{
    public UtilityActionType ActionType => UtilityActionType.Chase;
    public string ActionName => "Chase";

    public float EvaluateUtility(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        if (!bb.hasActiveStimulus || bb.fuzzyCertainty < 0.40f) return 0.02f;

        // Crece de forma no lineal con la certeza y urgencia difusas
        float score = (bb.fuzzyCertainty * 0.68f) + (bb.fuzzyUrgency * 0.24f);
        if (bb.assignedRole == AgentTacticalRole.Tracker) score += 0.16f;
        if (bb.assignedRole == AgentTacticalRole.Sentinel) score -= 0.18f;

        // Penalización por riesgo elevado en la zona actual (evitar correr ciegamente a una línea de disparo)
        score -= bb.localRiskLevel * 0.28f;

        return Mathf.Clamp01(score);
    }

    public void Enter(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        agent.SyncVisualState(EnemyStateType.Chase);
        agent.SetAgentSpeed(agent.EffectiveChaseSpeed * bb.fuzzySpeedFactor);
        bb.tacticalDestination = bb.lastStimulusPosition;
        bb.hasTacticalDestination = true;
        agent.MoveToPosition(bb.lastStimulusPosition);
    }

    public void Tick(EnemyBlindAI agent, EnemyBlackboard bb, float deltaTime)
    {
        agent.SetAgentSpeed(agent.EffectiveChaseSpeed * bb.fuzzySpeedFactor);
        if (Vector3.SqrMagnitude(bb.tacticalDestination - bb.lastStimulusPosition) > 0.25f)
        {
            bb.tacticalDestination = bb.lastStimulusPosition;
            agent.MoveToPosition(bb.lastStimulusPosition);
        }
    }

    public void Exit(EnemyBlindAI agent, EnemyBlackboard bb) { }
}

/// <summary>
/// Acción defensiva/estratégica: cuando el agente se encuentra en una zona de alto riesgo
/// (disparos recientes o baja aliada) o sufre un destello muy cercano, busca cobertura tras un muro
/// antes de volver a presionar.
/// </summary>
public class CautiousRepositionUtilityAction : IUtilityAction
{
    public UtilityActionType ActionType => UtilityActionType.CautiousReposition;
    public string ActionName => "Reposition";

    public float EvaluateUtility(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        float riskDrive = bb.localRiskLevel * 0.88f;

        // Destello de cámara muy cercano (< 4.5 m) y muy reciente (< 1.6 s) genera cautela breve
        float flashDisorient = 0f;
        if (bb.hasActiveStimulus &&
            bb.lastStimulusType == StimulusType.CameraFlash &&
            bb.lastStimulusDistance < 4.5f &&
            bb.TimeSinceLastStimulus < 1.6f)
        {
            flashDisorient = 0.72f;
        }

        return Mathf.Clamp01(Mathf.Max(riskDrive, flashDisorient));
    }

    public void Enter(EnemyBlindAI agent, EnemyBlackboard bb)
    {
        agent.SyncVisualState(EnemyStateType.Patrol);
        agent.SetAgentSpeed(agent.EffectiveChaseSpeed * 0.88f);

        if (TacticalEnvironmentEvaluator.Instance != null &&
            TacticalEnvironmentEvaluator.Instance.TryFindCoverPosition(
                agent.transform.position,
                bb.lastStimulusPosition,
                out Vector3 coverPos))
        {
            bb.tacticalDestination = coverPos;
            bb.hasTacticalDestination = true;
            agent.MoveToPosition(coverPos);
        }
        else
        {
            agent.SelectRandomPatrolDestination();
        }
    }

    public void Tick(EnemyBlindAI agent, EnemyBlackboard bb, float deltaTime) { }

    public void Exit(EnemyBlindAI agent, EnemyBlackboard bb) { }
}

#endregion
