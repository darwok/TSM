/// <summary>
/// Contenedor estático ligero que conserva los resultados de la última partida
/// al transicionar hacia las escenas dedicadas de Victoria o Derrota.
/// </summary>
public static class MatchSessionStats
{
    /// <summary>Última puntuación total registrada en la partida.</summary>
    public static int LastTotalScore { get; private set; }

    /// <summary>Último nivel alcanzado durante la partida.</summary>
    public static int LastLevelReached { get; private set; } = 1;

    /// <summary>Total acumulado de enemigos eliminados en la partida.</summary>
    public static int TotalEnemiesDefeated { get; private set; }

    /// <summary>Indica si la partida concluyó en victoria.</summary>
    public static bool PlayerWon { get; private set; }

    /// <summary>Reinicia los contadores al comenzar una nueva partida.</summary>
    public static void Reset()
    {
        LastTotalScore = 0;
        LastLevelReached = 1;
        TotalEnemiesDefeated = 0;
        PlayerWon = false;
    }

    /// <summary>Actualiza la puntuación total registrada.</summary>
    public static void SetScore(int score)
    {
        LastTotalScore = score;
    }

    /// <summary>Actualiza el nivel más alto alcanzado.</summary>
    public static void SetLevel(int level)
    {
        LastLevelReached = level;
    }

    /// <summary>Incrementa el conteo global de enemigos eliminados en la partida.</summary>
    public static void IncrementEnemiesDefeated()
    {
        TotalEnemiesDefeated++;
    }

    /// <summary>Registra el desenlace final de la partida.</summary>
    public static void SetMatchOutcome(bool won)
    {
        PlayerWon = won;
    }
}
