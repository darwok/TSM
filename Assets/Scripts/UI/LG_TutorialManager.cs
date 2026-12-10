using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controlador del panel de tutorial paso a paso dentro del Canvas principal.
/// Presenta las mecánicas reales del juego (oscuridad total, destello de cámara, disparo,
/// enemigos ciegos, recolección de llaves y pausa) y puede reabrirse desde el menú de pausa
/// ocultando temporalmente PauseScreen sin reanudar la partida.
/// </summary>
public class LG_TutorialManager : MonoBehaviour
{
    #region Constantes de Contenido

    private static readonly string[] DEFAULT_TUTORIAL_STEPS = new string[]
    {
        "OSCURIDAD Y DESTELLO\n\nMuévete con WASD y observa a tu alrededor con el mouse.\nPresiona F o Clic Derecho para activar el destello de cámara e iluminar brevemente el laboratorio (tiene tiempo de enfriamiento).",
        "COMBATE Y MUNICIÓN\n\nPresiona Clic Izquierdo para disparar. La munición es limitada, pero encontrarás cajas de recarga en las zonas activas.\nEl fogonazo del arma también ilumina por un instante.",
        "ENEMIGOS CIEGOS\n\nLos enemigos reaccionan al sonido de tus pasos, al destello y a los disparos.\nObserva sus ondas en el suelo y escucha sus pasos: cian indica patrullaje; rojo indica persecución rápida.",
        "LLAVES Y PUERTAS\n\nRecolecta 3 piezas de llave del mismo color para desbloquear cada puerta cerrada y la salida final (Exit).\nCuando el contorno de una puerta parpadee, acércate y presiona E para abrirla.",
        "PAUSA Y AJUSTES\n\nPresiona Esc o P en cualquier momento para pausar la partida, ajustar los volúmenes de audio, modificar la sensibilidad del mouse o consultar de nuevo este tutorial."
    };

    #endregion

    #region Configuración en Inspector

    [Header("Elementos de Interfaz")]
    [Tooltip("Objeto contenedor del panel de tutorial dentro del Canvas.")]
    [SerializeField] private GameObject tutorialPanel;

    [Tooltip("Texto TextMeshPro donde se muestra la instrucción del paso actual.")]
    [SerializeField] private TextMeshProUGUI tutorialText;

    [Tooltip("Botón para avanzar al siguiente paso del tutorial.")]
    [SerializeField] private Button continueButton;

    [Tooltip("Botón para omitir y cerrar inmediatamente el tutorial.")]
    [SerializeField] private Button skipButton;

    [Header("Configuración de Flujo")]
    [Tooltip("Muestra automáticamente el tutorial al iniciar la escena por primera vez.")]
    [SerializeField] private bool showOnStart = false;

    [Tooltip("Pasos personalizados del tutorial; si se deja vacío se utilizan los textos predeterminados del juego.")]
    [TextArea(3, 6)]
    [SerializeField] private string[] customSteps;

    #endregion

    #region Estado Interno

    private PlayerPrototypeController cachedPlayer;
    private string[] activeSteps;
    private int currentStepIndex = 0;
    private bool openedFromPause = false;
    private bool isTutorialActive = false;

    #endregion

    #region Ciclo de Vida Unity

    private void Awake()
    {
        activeSteps = (customSteps != null && customSteps.Length > 0) ? customSteps : DEFAULT_TUTORIAL_STEPS;

        if (continueButton != null) continueButton.onClick.AddListener(NextStep);
        if (skipButton != null) skipButton.onClick.AddListener(CloseTutorial);

        if (tutorialPanel != null) tutorialPanel.SetActive(false);
    }

    private void Start()
    {
        cachedPlayer = FindFirstObjectByType<PlayerPrototypeController>();

        if (showOnStart)
        {
            StartTutorial(false);
        }
    }

    private void Update()
    {
        if (!isTutorialActive) return;

        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void OnDestroy()
    {
        if (continueButton != null) continueButton.onClick.RemoveListener(NextStep);
        if (skipButton != null) skipButton.onClick.RemoveListener(CloseTutorial);
    }

    #endregion

    #region API Pública

    /// <summary>
    /// Inicia el tutorial desde el menú de pausa, ocultando temporalmente PauseScreen
    /// y restaurándolo al cerrar sin desbloquear el control del jugador.
    /// </summary>
    public void StartTutorialFromPause()
    {
        StartTutorial(true);
    }

    /// <summary>Inicia el recorrido de pasos del tutorial desde el principio.</summary>
    public void StartTutorial(bool fromPauseMenu)
    {
        if (tutorialPanel == null || activeSteps == null || activeSteps.Length == 0) return;

        openedFromPause = fromPauseMenu;
        isTutorialActive = true;
        currentStepIndex = 0;

        Time.timeScale = 0f;
        ResolvePlayerIfNeeded();
        cachedPlayer?.SetInputLocked(true);

        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.SetCanPause(false);
            if (openedFromPause)
            {
                TimeManager.Instance.SetPausePanelVisualVisible(false);
            }
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        tutorialPanel.SetActive(true);
        UpdateStepVisual();
    }

    /// <summary>Avanza al siguiente paso o cierra el tutorial al concluir el último.</summary>
    public void NextStep()
    {
        currentStepIndex++;
        if (activeSteps == null || currentStepIndex >= activeSteps.Length)
        {
            CloseTutorial();
            return;
        }

        UpdateStepVisual();
    }

    /// <summary>Cierra el panel de tutorial y restaura el menú de pausa o la partida en curso.</summary>
    public void CloseTutorial()
    {
        isTutorialActive = false;

        if (tutorialPanel != null)
        {
            tutorialPanel.SetActive(false);
        }

        if (openedFromPause)
        {
            if (TimeManager.Instance != null)
            {
                TimeManager.Instance.SetPausePanelVisualVisible(true);
                TimeManager.Instance.SetCanPause(true);
            }
            return;
        }

        Time.timeScale = 1f;
        TimeManager.Instance?.SetCanPause(true);
        StartCoroutine(UnlockPlayerNextFrameRoutine());
    }

    #endregion

    #region Utilidades Internas

    private IEnumerator UnlockPlayerNextFrameRoutine()
    {
        yield return null;

        ResolvePlayerIfNeeded();
        if (cachedPlayer != null)
        {
            cachedPlayer.SetInputLocked(false);
            if (cachedPlayer.lockCursorOnPC)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }

    private void UpdateStepVisual()
    {
        if (tutorialText == null || activeSteps == null || currentStepIndex >= activeSteps.Length) return;
        tutorialText.text = activeSteps[currentStepIndex];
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