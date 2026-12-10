/// <summary>
/// Estado de patrullaje del enemigo: navega entre puntos aleatorios sobre el NavMesh
/// con pausas breves al alcanzar cada destino hasta percibir un estímulo.
/// </summary>
public class EnemyPatrolState : IEnemyState
{
    private const float PATROL_ARRIVAL_THRESHOLD = 0.5f;

    private float waitTimer;

    /// <inheritdoc />
    public EnemyStateType StateType => EnemyStateType.Patrol;

    /// <inheritdoc />
    public void Enter(EnemyBlindAI context)
    {
        waitTimer = 0f;
        context.SetAgentSpeed(context.EffectivePatrolSpeed);
        context.SelectRandomPatrolDestination();
    }

    /// <inheritdoc />
    public void Tick(EnemyBlindAI context, float deltaTime)
    {
        if (!context.Agent.pathPending && context.Agent.remainingDistance <= PATROL_ARRIVAL_THRESHOLD)
        {
            waitTimer += deltaTime;
            if (waitTimer >= context.waitTimeAtPoint)
            {
                context.SelectRandomPatrolDestination();
                waitTimer = 0f;
            }
        }
    }

    /// <inheritdoc />
    public void Exit(EnemyBlindAI context)
    {
        waitTimer = 0f;
    }

    /// <inheritdoc />
    public void OnStimulusDetected(EnemyBlindAI context, SensoryStimulus stimulus)
    {
        context.LastDetectedStimulusPosition = stimulus.OriginPosition;
        context.TransitionToState(context.ChaseState);
    }
}
