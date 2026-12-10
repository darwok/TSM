using UnityEngine;

/// <summary>
/// Estado terminal de ataque cuerpo a cuerpo del enemigo al alcanzar al jugador dentro del radio de ataque.
/// </summary>
public class EnemyAttackState : IEnemyState
{
    /// <inheritdoc />
    public EnemyStateType StateType => EnemyStateType.Attack;

    /// <inheritdoc />
    public void Enter(EnemyBlindAI context)
    {
        if (EnemyAndAmmoPoolManager.Instance != null)
        {
            EnemyAndAmmoPoolManager.Instance.TriggerGameOver();
        }
        else
        {
            Time.timeScale = 0f;
        }
    }

    /// <inheritdoc />
    public void Tick(EnemyBlindAI context, float deltaTime)
    {
    }

    /// <inheritdoc />
    public void Exit(EnemyBlindAI context)
    {
    }

    /// <inheritdoc />
    public void OnStimulusDetected(EnemyBlindAI context, SensoryStimulus stimulus)
    {
    }
}
