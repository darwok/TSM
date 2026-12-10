/// <summary>
/// Identificadores de estado observables en el Inspector para la máquina de estados del enemigo.
/// </summary>
public enum EnemyStateType
{
    Patrol,
    Chase,
    Attack
}

/// <summary>
/// Interfaz polimórfica del patrón State para comportamientos de enemigos.
/// Facilita la extensión con nuevos estados o arquitecturas de IA sin modificar el controlador base (Open/Closed).
/// </summary>
public interface IEnemyState
{
    /// <summary>Tipo enumerado que representa este estado.</summary>
    EnemyStateType StateType { get; }

    /// <summary>Se ejecuta una vez al entrar al estado.</summary>
    void Enter(EnemyBlindAI context);

    /// <summary>Se ejecuta en cada fotograma mientras el estado permanece activo.</summary>
    void Tick(EnemyBlindAI context, float deltaTime);

    /// <summary>Se ejecuta una vez al abandonar el estado.</summary>
    void Exit(EnemyBlindAI context);

    /// <summary>Gestiona la recepción de un estímulo sensorial mientras este estado está activo.</summary>
    void OnStimulusDetected(EnemyBlindAI context, SensoryStimulus stimulus);
}
