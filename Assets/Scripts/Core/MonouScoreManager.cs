using UnityEngine;

/// <summary>
/// Gestor de puntuación de partida e integración desacoplada con el MonouGG Game Scraper SDK.
/// Escucha los eventos de GameEvents para notificar automáticamente el inicio de partida (Starts),
/// los incrementos parciales de puntuación (Advance) y el cierre con puntaje final (Finish).
/// </summary>
public class MonouScoreManager : MonoBehaviour
{
    #region Configuración de Puntuación en Inspector

    [Header("Puntos por Acción (MonouGG Advance)")]
    [Tooltip("Puntos otorgados por cada pieza de llave recolectada.")]
    public int pointsPerKeyCollected = 25;

    [Tooltip("Puntos otorgados por cada enemigo eliminado.")]
    public int pointsPerEnemyDefeated = 50;

    [Tooltip("Puntos base otorgados al completar un nivel (se multiplican por el número de nivel superado).")]
    public int pointsPerLevelCompleted = 150;

    [Header("Estado de Puntuación (Solo Lectura)")]
    [Tooltip("Puntuación total acumulada durante la partida actual.")]
    [SerializeField]
    private int totalScore = 0;

    #endregion

    #region Estado Interno

    private bool matchActive = false;

    /// <summary>Puntuación total acumulada en la partida en curso.</summary>
    public int TotalScore => totalScore;

    /// <summary>Calcula el bono de puntos correspondiente a un nivel completado.</summary>
    public int GetLevelCompletionBonus(int completedLevel) => pointsPerLevelCompleted * Mathf.Max(1, completedLevel);

    #endregion

    #region Ciclo de Vida Unity

    private void OnEnable()
    {
        GameEvents.OnMatchStarted += HandleMatchStarted;
        GameEvents.OnDoorKeyProgressChanged += HandleKeyCollected;
        GameEvents.OnEnemyDefeated += HandleEnemyDefeated;
        GameEvents.OnLevelCompleted += HandleLevelCompleted;
        GameEvents.OnGameEnded += HandleGameEnded;
    }

    private void OnDisable()
    {
        GameEvents.OnMatchStarted -= HandleMatchStarted;
        GameEvents.OnDoorKeyProgressChanged -= HandleKeyCollected;
        GameEvents.OnEnemyDefeated -= HandleEnemyDefeated;
        GameEvents.OnLevelCompleted -= HandleLevelCompleted;
        GameEvents.OnGameEnded -= HandleGameEnded;
    }

    #endregion

    #region Integración con MonouGG SDK

    /// <summary>
    /// Reinicia el marcador local y notifica al SDK de MonouGG el inicio oficial de la partida.
    /// </summary>
    private void HandleMatchStarted()
    {
        totalScore = 0;
        matchActive = true;
        MatchSessionStats.Reset();
        GameEvents.RaiseScoreChanged(totalScore);

        Monou.GameScraper.Starts();
    }

    /// <summary>
    /// Registra puntos incrementales al recolectar una pieza de llave válida.
    /// </summary>
    private void HandleKeyCollected(int doorID, int collectedCount, int requiredCount)
    {
        if (!matchActive || collectedCount <= 0) return;
        AwardPoints(pointsPerKeyCollected);
    }

    /// <summary>
    /// Registra puntos incrementales al eliminar un enemigo.
    /// </summary>
    private void HandleEnemyDefeated()
    {
        if (!matchActive) return;
        MatchSessionStats.IncrementEnemiesDefeated();
        AwardPoints(pointsPerEnemyDefeated);
    }

    /// <summary>
    /// Registra puntos incrementales escalados al completar un nivel.
    /// </summary>
    private void HandleLevelCompleted(int completedLevel)
    {
        if (!matchActive) return;
        int levelBonus = GetLevelCompletionBonus(completedLevel);
        AwardPoints(levelBonus);
    }

    /// <summary>
    /// Notifica al SDK de MonouGG el final de la partida enviando el puntaje total acumulado.
    /// </summary>
    private void HandleGameEnded(bool playerWon)
    {
        if (!matchActive) return;
        matchActive = false;
        MatchSessionStats.SetMatchOutcome(playerWon);
        MatchSessionStats.SetScore(totalScore);

        Monou.GameScraper.Finish(totalScore);
    }

    /// <summary>
    /// Suma los puntos recién obtenidos al total local y envía únicamente ese incremento a Advance(points).
    /// </summary>
    private void AwardPoints(int earnedPoints)
    {
        if (earnedPoints <= 0) return;

        totalScore += earnedPoints;
        MatchSessionStats.SetScore(totalScore);
        GameEvents.RaiseScoreChanged(totalScore);

        Monou.GameScraper.Advance(earnedPoints);
    }

    #endregion
}