using System;

/// <summary>
/// Datos resumidos de un nivel recién completado para la pantalla de desglose entre niveles.
/// </summary>
public struct LevelSummaryData
{
    public int CompletedLevel;
    public int ActiveZonesCount;
    public int EnemiesDefeated;
    public int TotalEnemies;
    public int KeysCollected;
    public int LevelBonusPoints;
    public int TotalScore;
}

/// <summary>
/// Bus centralizado de eventos del juego basado en el patrón Observer.
/// Desacopla la comunicación entre el jugador, las puertas, la IA, el gestor de niveles,
/// la puntuación (MonouGG SDK) y la interfaz (HUD y resumen de nivel).
/// </summary>
public static class GameEvents
{
    #region Eventos de Jugador y Recursos

    /// <summary>Notifica cambios en la munición disponible del jugador.</summary>
    public static event Action<int> OnAmmoChanged;

    /// <summary>Notifica el inicio del tiempo de enfriamiento (cooldown) del destello de cámara.</summary>
    public static event Action<float> OnFlashCooldownStarted;

    /// <summary>Notifica el progreso de recolección de piezas de llave de la puerta de salida final (Exit).</summary>
    public static event Action<int, int> OnExitKeyProgressChanged;

    /// <summary>Notifica el progreso de piezas de llave para una puerta específica (doorID, recolectadas, requeridas).</summary>
    public static event Action<int, int, int> OnDoorKeyProgressChanged;

    #endregion

    #region Eventos de Progreso de Partida y Puntuación

    /// <summary>Notifica el inicio efectivo de una nueva partida tras generar el nivel inicial.</summary>
    public static event Action OnMatchStarted;

    /// <summary>Notifica la eliminación individual de un enemigo durante la partida.</summary>
    public static event Action OnEnemyDefeated;

    /// <summary>Notifica la superación de un nivel al abrir su puerta de salida (Exit).</summary>
    public static event Action<int> OnLevelCompleted;

    /// <summary>Solicita mostrar el panel de resumen de resultados antes de iniciar el siguiente nivel.</summary>
    public static event Action<LevelSummaryData> OnLevelSummaryRequested;

    /// <summary>Notifica la actualización de la puntuación total acumulada de la partida.</summary>
    public static event Action<int> OnScoreChanged;

    /// <summary>Notifica cambios en el contador de enemigos eliminados respecto al total del nivel.</summary>
    public static event Action<int, int> OnEnemyProgressChanged;

    /// <summary>Notifica el inicio de un nivel y la cantidad de zonas activas configuradas.</summary>
    public static event Action<int, int> OnLevelAndZonesChanged;

    /// <summary>Notifica la finalización de la partida (true = victoria, false = derrota).</summary>
    public static event Action<bool> OnGameEnded;

    /// <summary>Notifica un mensaje breve de estado para mostrar temporalmente en el HUD.</summary>
    public static event Action<string> OnStatusMessage;

    #endregion

    #region Métodos de Emisión

    /// <summary>Emite una actualización de munición disponible.</summary>
    public static void RaiseAmmoChanged(int currentAmmo) => OnAmmoChanged?.Invoke(currentAmmo);

    /// <summary>Emite el inicio del cooldown del flash de cámara.</summary>
    public static void RaiseFlashCooldownStarted(float durationSeconds) => OnFlashCooldownStarted?.Invoke(durationSeconds);

    /// <summary>Emite el progreso de llaves de la puerta de salida final.</summary>
    public static void RaiseExitKeyProgressChanged(int collected, int required) => OnExitKeyProgressChanged?.Invoke(collected, required);

    /// <summary>Emite el progreso de llaves de una puerta específica.</summary>
    public static void RaiseDoorKeyProgressChanged(int doorID, int collected, int required) => OnDoorKeyProgressChanged?.Invoke(doorID, collected, required);

    /// <summary>Emite el inicio de una nueva partida.</summary>
    public static void RaiseMatchStarted() => OnMatchStarted?.Invoke();

    /// <summary>Emite la eliminación de un enemigo.</summary>
    public static void RaiseEnemyDefeated() => OnEnemyDefeated?.Invoke();

    /// <summary>Emite la superación del nivel especificado.</summary>
    public static void RaiseLevelCompleted(int completedLevel) => OnLevelCompleted?.Invoke(completedLevel);

    /// <summary>Emite la solicitud de despliegue del resumen de resultados del nivel completado.</summary>
    public static void RaiseLevelSummaryRequested(LevelSummaryData summaryData) => OnLevelSummaryRequested?.Invoke(summaryData);

    /// <summary>Emite el puntaje total acumulado actualizado.</summary>
    public static void RaiseScoreChanged(int totalScore) => OnScoreChanged?.Invoke(totalScore);

    /// <summary>Emite el progreso de eliminación de enemigos.</summary>
    public static void RaiseEnemyProgressChanged(int defeated, int total) => OnEnemyProgressChanged?.Invoke(defeated, total);

    /// <summary>Emite el nivel actual y el número de zonas activas.</summary>
    public static void RaiseLevelAndZonesChanged(int level, int activeZones) => OnLevelAndZonesChanged?.Invoke(level, activeZones);

    /// <summary>Emite el resultado de fin de partida.</summary>
    public static void RaiseGameEnded(bool playerWon) => OnGameEnded?.Invoke(playerWon);

    /// <summary>Emite un mensaje temporal de estado para el jugador.</summary>
    public static void RaiseStatusMessage(string message) => OnStatusMessage?.Invoke(message);

    #endregion
}
