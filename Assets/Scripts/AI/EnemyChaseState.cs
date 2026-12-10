/// <summary>
/// Estado de persecución del enemigo: desplaza al agente a mayor velocidad hacia el último
/// punto donde se detectó un estímulo sonoro o luminoso y regresa a patrullaje al llegar.
/// </summary>
public class EnemyChaseState : IEnemyState
{
    private const float CHASE_ARRIVAL_THRESHOLD = 0.6f;

    /// <inheritdoc />
    public EnemyStateType StateType => EnemyStateType.Chase;

    /// <inheritdoc />
    public void Enter(EnemyBlindAI context)
    {
        context.SetAgentSpeed(context.EffectiveChaseSpeed);
        context.MoveToPosition(context.LastDetectedStimulusPosition);
    }

    /// <inheritdoc />
    public void Tick(EnemyBlindAI context, float deltaTime)
    {
        if (!context.Agent.pathPending && context.Agent.remainingDistance <= CHASE_ARRIVAL_THRESHOLD)
        {
            context.TransitionToState(context.PatrolState);
        }
    }

    /// <inheritdoc />
    public void Exit(EnemyBlindAI context)
    {
    }

    /// <inheritdoc />
    public void OnStimulusDetected(EnemyBlindAI context, SensoryStimulus stimulus)
    {
        context.LastDetectedStimulusPosition = stimulus.OriginPosition;
        context.MoveToPosition(context.LastDetectedStimulusPosition);
    }
}
