using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gestor central de navegación entre escenas para botones de menú principal,
/// menú de pausa y pantallas finales (Victoria y Derrota).
/// Utiliza nombres de escena serializados en lugar de índices numéricos fijos.
/// </summary>
public class MenuManager : MonoBehaviour
{
    #region Configuración en Inspector

    [Header("Nombres de Escenas (Build Profiles)")]
    [Tooltip("Nombre de la escena del menú principal.")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";

    [Tooltip("Nombre de la escena principal jugable.")]
    [SerializeField] private string gameSceneName = "SampleScene";

    [Tooltip("Nombre de la escena de victoria.")]
    [SerializeField] private string victorySceneName = "Victory";

    [Tooltip("Nombre de la escena de derrota.")]
    [SerializeField] private string gameOverSceneName = "GameOver";

    [Tooltip("Nombre opcional de la escena de créditos.")]
    [SerializeField] private string creditsSceneName = "Credits";

    #endregion

    #region Navegación de Escenas

    /// <summary>Inicia una nueva partida cargando la escena jugable principal.</summary>
    public void PlayGame() => LoadSceneSafely(gameSceneName);

    /// <summary>Regresa a la escena del menú principal.</summary>
    public void LoadMainMenu() => LoadSceneSafely(mainMenuSceneName);

    /// <summary>Carga la escena dedicada de victoria.</summary>
    public void LoadVictory() => LoadSceneSafely(victorySceneName);

    /// <summary>Carga la escena dedicada de derrota.</summary>
    public void LoadGameOver() => LoadSceneSafely(gameOverSceneName);

    /// <summary>Carga la escena opcional de créditos.</summary>
    public void LoadCredits() => LoadSceneSafely(creditsSceneName);

    /// <summary>Reinicia la escena activa actualmente.</summary>
    public void RestartCurrentScene()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    /// <summary>Reanuda la partida si el menú de pausa está activo.</summary>
    public void ResumeFromPause()
    {
        TimeManager.Instance?.ResumeGame();
    }

    /// <summary>Cierra la aplicación ejecutada en build o detiene el modo Play en el Editor.</summary>
    public void QuitGame()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    #endregion

    #region Utilidades Internas

    private static void LoadSceneSafely(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return;

        Time.timeScale = 1f;
        SceneManager.LoadScene(sceneName);
    }

    #endregion
}
