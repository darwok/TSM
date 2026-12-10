using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Gestor global del estado de pausa y escala de tiempo basado en Singleton.
/// Controla la apertura/cierre del menú de pausa (teclas Esc o P), desvanecimiento suave
/// mediante corrutina en tiempo no escalado (sin dependencia de DOTween) y bloqueo seguro
/// de las entradas de PlayerPrototypeController.
/// </summary>
public class TimeManager : MonoBehaviour
{
    #region Constantes

    private const float DEFAULT_FADE_DURATION = 0.2f;

    #endregion

    #region Singleton

    /// <summary>Instancia global activa del gestor de pausa.</summary>
    public static TimeManager Instance { get; private set; }

    #endregion

    #region Configuración en Inspector

    [Header("Interfaz de Pausa")]
    [Tooltip("CanvasGroup raíz de la pantalla de pausa (PauseScreen).")]
    [SerializeField] private CanvasGroup pauseScreen;

    [Tooltip("Duración en segundos de la transición visual de aparición y cierre.")]
    [SerializeField] private float fadeDuration = DEFAULT_FADE_DURATION;

    [Header("Escenas donde la Pausa está Deshabilitada")]
    [Tooltip("Nombres de escenas en las que no debe abrirse el menú de pausa.")]
    [SerializeField] private string[] nonPausableScenes = new string[] { "MainMenu", "Victory", "GameOver" };

    #endregion

    #region Estado Interno

    private PlayerPrototypeController cachedPlayer;
    private Coroutine fadeCoroutine;
    private bool isPaused = false;
    private bool canPause = true;

    /// <summary>Indica si la partida se encuentra actualmente pausada.</summary>
    public bool IsPaused => isPaused;

    #endregion

    #region Ciclo de Vida Unity

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        HidePauseImmediate();
    }

    private void Start()
    {
        cachedPlayer = FindFirstObjectByType<PlayerPrototypeController>();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (!canPause || IsCurrentSceneNonPausable()) return;
        if (Keyboard.current == null) return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame || Keyboard.current.pKey.wasPressedThisFrame)
        {
            TogglePause();
        }
    }

    #endregion

    #region API Pública de Pausa

    /// <summary>Habilita o deshabilita temporalmente la apertura o cierre del menú de pausa mediante teclado.</summary>
    public void SetCanPause(bool allowed)
    {
        canPause = allowed;
    }

    /// <summary>
    /// Oculta o vuelve a mostrar visualmente el panel de pausa sin reanudar el juego ni desbloquear al jugador.
    /// Útil al abrir subpaneles como el tutorial desde el menú de pausa.
    /// </summary>
    public void SetPausePanelVisualVisible(bool visible)
    {
        if (pauseScreen == null) return;

        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
            fadeCoroutine = null;
        }

        if (visible)
        {
            pauseScreen.gameObject.SetActive(true);
            pauseScreen.alpha = 1f;
            pauseScreen.interactable = true;
            pauseScreen.blocksRaycasts = true;
        }
        else
        {
            pauseScreen.alpha = 0f;
            pauseScreen.interactable = false;
            pauseScreen.blocksRaycasts = false;
            pauseScreen.gameObject.SetActive(false);
        }
    }

    /// <summary>Alterna entre pausar y reanudar la partida.</summary>
    public void TogglePause()
    {
        if (isPaused)
        {
            ResumeGame();
        }
        else
        {
            PauseGame();
        }
    }

    /// <summary>Detiene la simulación, muestra la pantalla de pausa y libera el cursor.</summary>
    public void PauseGame()
    {
        if (isPaused) return;

        isPaused = true;
        Time.timeScale = 0f;

        ResolvePlayerIfNeeded();
        cachedPlayer?.SetInputLocked(true);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        ShowPausePanel();
    }

    /// <summary>Reanuda la simulación, oculta la pantalla de pausa y bloquea nuevamente el cursor.</summary>
    public void ResumeGame()
    {
        if (!isPaused) return;

        isPaused = false;
        Time.timeScale = 1f;

        ResolvePlayerIfNeeded();
        cachedPlayer?.SetInputLocked(false);

        if (cachedPlayer == null || cachedPlayer.lockCursorOnPC)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        HidePausePanel();
    }

    #endregion

    #region Transiciones y Utilidades Internas

    private void ShowPausePanel()
    {
        if (pauseScreen == null) return;

        pauseScreen.gameObject.SetActive(true);
        pauseScreen.interactable = true;
        pauseScreen.blocksRaycasts = true;

        if (fadeCoroutine != null) StopCoroutine(fadeCoroutine);
        fadeCoroutine = StartCoroutine(FadeRoutine(pauseScreen, pauseScreen.alpha, 1f, fadeDuration, false));
    }

    private void HidePausePanel()
    {
        if (pauseScreen == null) return;

        pauseScreen.interactable = false;
        pauseScreen.blocksRaycasts = false;

        if (fadeCoroutine != null) StopCoroutine(fadeCoroutine);
        fadeCoroutine = StartCoroutine(FadeRoutine(pauseScreen, pauseScreen.alpha, 0f, fadeDuration, true));
    }

    private void HidePauseImmediate()
    {
        if (pauseScreen == null) return;

        pauseScreen.alpha = 0f;
        pauseScreen.interactable = false;
        pauseScreen.blocksRaycasts = false;
        pauseScreen.gameObject.SetActive(false);
    }

    private static IEnumerator FadeRoutine(CanvasGroup group, float from, float to, float duration, bool deactivateOnComplete)
    {
        if (duration <= 0f)
        {
            group.alpha = to;
        }
        else
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
            group.alpha = to;
        }

        if (deactivateOnComplete)
        {
            group.gameObject.SetActive(false);
        }
    }

    private bool IsCurrentSceneNonPausable()
    {
        string currentScene = SceneManager.GetActiveScene().name;
        if (nonPausableScenes == null) return false;

        foreach (string sceneName in nonPausableScenes)
        {
            if (!string.IsNullOrEmpty(sceneName) && sceneName == currentScene)
            {
                return true;
            }
        }
        return false;
    }

    private void ResolvePlayerIfNeeded()
    {
        if (cachedPlayer == null)
        {
            cachedPlayer = FindFirstObjectByType<PlayerPrototypeController>();
        }
    }

    #endregion
}