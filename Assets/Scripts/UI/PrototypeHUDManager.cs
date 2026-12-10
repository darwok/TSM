using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gestor de interfaz en partida (HUD), indicadores de proximidad y flujo de escenas.
/// Se suscribe de forma desacoplada a GameEvents para actualizar contadores de nivel, munición,
/// llaves de salida, enfriamiento del flash, enemigos y pantallas de finalización.
/// </summary>
public class PrototypeHUDManager : MonoBehaviour
{
    #region Constantes de Diseño de Interfaz

    private const float CROSSHAIR_SIZE = 6f;
    private const float CROSSHAIR_ALPHA = 0.75f;
    private const float HUD_BOX_WIDTH = 380f;
    private const float HUD_BOX_HEIGHT = 168f;
    private const float HUD_MARGIN = 16f;
    private const float HUD_PADDING_X = 12f;
    private const float HUD_RIGHT_PADDING = 20f;
    private const float HUD_FIRST_ROW_Y = 10f;
    private const float HUD_ROW_STEP_Y = 28f;
    private const float HUD_ROW_HEIGHT = 26f;

    private const float POPUP_WIDTH = 260f;
    private const float POPUP_HEIGHT = 34f;
    private const float POPUP_SCREEN_MARGIN = 10f;
    private const float POPUP_BEHIND_CAMERA_OFFSET_Y = 95f;
    private const float POPUP_WORLD_Y_OFFSET = 0.65f;
    private const float DOOR_POPUP_WORLD_Y_OFFSET = 0.5f;
    private const float DOOR_POPUP_RANGE_EXTRA = 0.5f;

    private const float END_PANEL_WIDTH = 500f;
    private const float END_PANEL_HEIGHT = 260f;
    private const float END_TITLE_MARGIN = 20f;
    private const float END_TITLE_HEIGHT = 45f;
    private const float END_BUTTON_MARGIN_X = 80f;
    private const float END_BUTTON_START_Y = 80f;
    private const float END_BUTTON_STEP_Y = 55f;
    private const float END_BUTTON_HEIGHT = 45f;

    private const int HUD_FONT_SIZE = 16;
    private const int POPUP_FONT_SIZE = 17;
    private const int TITLE_FONT_SIZE = 28;
    private const int BUTTON_FONT_SIZE = 19;
    private const float HALF_FACTOR = 0.5f;

    private static readonly Color HUD_TEXT_COLOR = new Color(0.9f, 0.94f, 1f, 1f);
    private static readonly Color POPUP_TEXT_COLOR = new Color(0f, 0.95f, 1f, 1f);
    private static readonly Color VICTORY_TITLE_COLOR = new Color(0.4f, 0.95f, 0.5f, 1f);
    private static readonly Color DEFEAT_TITLE_COLOR = new Color(0.95f, 0.3f, 0.3f, 1f);

    #endregion

    #region Configuración en Inspector

    [Header("HUD y Popups de Proximidad")]
    [Tooltip("Habilita el renderizado del HUD temporal y los indicadores de proximidad.")]
    public bool showInGameHUD = true;

    [Tooltip("Distancia máxima en metros para mostrar etiquetas de proximidad sobre objetos.")]
    public float proximityPopupDistance = 3.2f;

    [Header("Flujo de Escenas")]
    [Tooltip("Nombre de la escena principal jugable.")]
    public string gameSceneName = "SampleScene";

    [Tooltip("Nombre de la escena de menú principal.")]
    public string mainMenuSceneName = "MainMenu";

    [Tooltip("Nombre de la escena dedicada de victoria.")]
    public string victorySceneName = "Victory";

    [Tooltip("Nombre de la escena dedicada de derrota.")]
    public string gameOverSceneName = "GameOver";

    [Tooltip("Si está activo, carga escenas dedicadas al concluir la partida en lugar de mostrar el panel interno.")]
    public bool loadDedicatedEndScenes = false;

    [Header("Integración con Canvas de Pausa y Tutorial")]
    [Tooltip("Referencia opcional al objeto raíz del Canvas de menú de pausa.")]
    public GameObject customPauseMenuCanvas;

    [Tooltip("Referencia opcional al panel de tutorial dentro del Canvas de pausa.")]
    public GameObject customTutorialPanel;

    #endregion

    #region Estado Interno

    private int currentAmmo = 5;
    private int collectedExitKeys = 0;
    private int requiredExitKeys = 3;
    private int defeatedEnemies = 0;
    private int totalEnemies = 12;
    private int currentLevel = 1;
    private int activeZonesCount = 1;
    private float flashReadyTime = 0f;
    private bool gameEnded = false;
    private bool playerWon = false;

    private PlayerPrototypeController playerController;
    private Camera mainCam;
    private Texture2D whiteTexture;
    private GUIStyle hudTextStyle;
    private GUIStyle popupStyle;
    private GUIStyle titleStyle;
    private GUIStyle buttonStyle;

    #endregion

    #region Ciclo de Vida Unity

    private void OnEnable()
    {
        GameEvents.OnAmmoChanged += HandleAmmoChanged;
        GameEvents.OnFlashCooldownStarted += HandleFlashCooldown;
        GameEvents.OnExitKeyProgressChanged += HandleExitKeyProgressChanged;
        GameEvents.OnEnemyProgressChanged += HandleEnemyProgressChanged;
        GameEvents.OnLevelAndZonesChanged += HandleLevelAndZonesChanged;
        GameEvents.OnGameEnded += HandleGameEnded;
    }

    private void OnDisable()
    {
        GameEvents.OnAmmoChanged -= HandleAmmoChanged;
        GameEvents.OnFlashCooldownStarted -= HandleFlashCooldown;
        GameEvents.OnExitKeyProgressChanged -= HandleExitKeyProgressChanged;
        GameEvents.OnEnemyProgressChanged -= HandleEnemyProgressChanged;
        GameEvents.OnLevelAndZonesChanged -= HandleLevelAndZonesChanged;
        GameEvents.OnGameEnded -= HandleGameEnded;
    }

    private void Start()
    {
        whiteTexture = new Texture2D(1, 1);
        whiteTexture.SetPixel(0, 0, Color.white);
        whiteTexture.Apply();

        mainCam = Camera.main;
        playerController = FindFirstObjectByType<PlayerPrototypeController>();
    }

    private void OnGUI()
    {
        if (!showInGameHUD) return;
        if (customPauseMenuCanvas != null && customPauseMenuCanvas.activeInHierarchy) return;

        InitializeGUIStyles();

        if (!gameEnded)
        {
            DrawCenterCrosshair();
            DrawProximityPopups();
        }

        DrawStatusPanel();

        if (gameEnded && !loadDedicatedEndScenes)
        {
            DrawEndGamePanel();
        }
    }

    #endregion

    #region Manejadores de Eventos

    private void HandleAmmoChanged(int newAmmo) => currentAmmo = newAmmo;
    private void HandleFlashCooldown(float cooldownDuration) => flashReadyTime = Time.time + cooldownDuration;

    private void HandleExitKeyProgressChanged(int collected, int required)
    {
        collectedExitKeys = collected;
        requiredExitKeys = required;
    }

    private void HandleEnemyProgressChanged(int defeated, int total)
    {
        defeatedEnemies = defeated;
        totalEnemies = total;
    }

    private void HandleLevelAndZonesChanged(int level, int zones)
    {
        currentLevel = level;
        activeZonesCount = zones;
    }

    private void HandleGameEnded(bool won)
    {
        gameEnded = true;
        playerWon = won;

        if (loadDedicatedEndScenes)
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(won ? victorySceneName : gameOverSceneName);
        }
    }

    #endregion

    #region Renderizado de HUD y Popups

    private void DrawCenterCrosshair()
    {
        float centerX = (Screen.width - CROSSHAIR_SIZE) * HALF_FACTOR;
        float centerY = (Screen.height - CROSSHAIR_SIZE) * HALF_FACTOR;
        GUI.color = new Color(1f, 1f, 1f, CROSSHAIR_ALPHA);
        GUI.DrawTexture(new Rect(centerX, centerY, CROSSHAIR_SIZE, CROSSHAIR_SIZE), whiteTexture);
        GUI.color = Color.white;
    }

    private void DrawStatusPanel()
    {
        Rect hudRect = new Rect(HUD_MARGIN, HUD_MARGIN, HUD_BOX_WIDTH, HUD_BOX_HEIGHT);
        GUI.Box(hudRect, GUIContent.none);

        string flashStatus = (Time.time >= flashReadyTime)
            ? "LISTO [Clic Der / F]"
            : $"RECARGANDO ({(flashReadyTime - Time.time):F1}s)";

        string keyStatus = (collectedExitKeys >= requiredExitKeys)
            ? $"{collectedExitKeys} / {requiredExitKeys} (SALIDA ILUMINADA)"
            : $"{collectedExitKeys} / {requiredExitKeys}";

        int maxZonesDisplay = EnemyAndAmmoPoolManager.Instance != null
            ? EnemyAndAmmoPoolManager.Instance.maxZonesCap
            : activeZonesCount;

        DrawHudRow(0, $"Nivel {currentLevel} (Zonas activas: {activeZonesCount}/{maxZonesDisplay})");
        DrawHudRow(1, $"Balas disponibles: {currentAmmo}");
        DrawHudRow(2, $"Llaves de Salida (Exit): {keyStatus}");
        DrawHudRow(3, $"Flash de Cámara: {flashStatus}");
        DrawHudRow(4, $"Enemigos eliminados: {defeatedEnemies} / {totalEnemies}");
    }

    private void DrawHudRow(int rowIndex, string content)
    {
        float posY = HUD_MARGIN + HUD_FIRST_ROW_Y + (rowIndex * HUD_ROW_STEP_Y);
        GUI.Label(new Rect(HUD_MARGIN + HUD_PADDING_X, posY, HUD_BOX_WIDTH - HUD_RIGHT_PADDING, HUD_ROW_HEIGHT), content, hudTextStyle);
    }

    private void DrawProximityPopups()
    {
        if (EnemyAndAmmoPoolManager.Instance == null) return;
        if (mainCam == null) mainCam = Camera.main;
        if (playerController == null) playerController = FindFirstObjectByType<PlayerPrototypeController>();
        if (mainCam == null || playerController == null) return;

        Vector3 playerPos = playerController.transform.position;

        // Indicadores para cajas de munición
        foreach (GameObject ammoObj in EnemyAndAmmoPoolManager.Instance.ActiveAmmoPickups)
        {
            if (ammoObj != null && ammoObj.activeInHierarchy &&
                Vector3.Distance(playerPos, ammoObj.transform.position) <= proximityPopupDistance)
            {
                DrawWorldTag(ammoObj.transform.position + Vector3.up * POPUP_WORLD_Y_OFFSET, "Ammo");
            }
        }

        // Indicadores para piezas de llave
        foreach (GameObject keyObj in EnemyAndAmmoPoolManager.Instance.ActiveKeyPieces)
        {
            if (keyObj != null && keyObj.activeInHierarchy &&
                Vector3.Distance(playerPos, keyObj.transform.position) <= proximityPopupDistance)
            {
                KeyPieceItem item = keyObj.GetComponent<KeyPieceItem>();
                string label = (item != null && !string.IsNullOrEmpty(item.keyDisplayName)) ? item.keyDisplayName : "Key Piece";
                DrawWorldTag(keyObj.transform.position + Vector3.up * POPUP_WORLD_Y_OFFSET, label);
            }
        }

        // Indicadores para puertas interactuables activas en el nivel
        string interactKeyName = playerController.interactKey.ToString();
        foreach (ExitDoorController door in EnemyAndAmmoPoolManager.Instance.AllActiveDoors)
        {
            if (door == null || !door.gameObject.activeInHierarchy || !door.CanInteract) continue;

            float maxPopupRange = Mathf.Max(proximityPopupDistance, door.interactionDistance + DOOR_POPUP_RANGE_EXTRA);
            if (Vector3.Distance(playerPos, door.transform.position) <= maxPopupRange)
            {
                int haveKeys = playerController.GetCollectedKeysForDoor(door.doorID);
                int needKeys = door.requiredKeysForThisDoor;
                string doorLabel = (haveKeys >= needKeys)
                    ? $"{door.doorDisplayName} [{interactKeyName}]"
                    : $"{door.doorDisplayName} ({haveKeys}/{needKeys})";

                DrawWorldTag(door.transform.position + Vector3.up * DOOR_POPUP_WORLD_Y_OFFSET, doorLabel);
            }
        }
    }

    private void DrawWorldTag(Vector3 worldPos, string labelText)
    {
        Vector3 screenPos = mainCam.WorldToScreenPoint(worldPos);
        float rectX;
        float rectY;

        if (screenPos.z > 0f)
        {
            rectX = Mathf.Clamp(screenPos.x - (POPUP_WIDTH * HALF_FACTOR), POPUP_SCREEN_MARGIN, Screen.width - POPUP_WIDTH - POPUP_SCREEN_MARGIN);
            rectY = Mathf.Clamp(Screen.height - screenPos.y - (POPUP_HEIGHT * HALF_FACTOR), POPUP_SCREEN_MARGIN, Screen.height - POPUP_HEIGHT - POPUP_SCREEN_MARGIN);
        }
        else
        {
            rectX = (Screen.width - POPUP_WIDTH) * HALF_FACTOR;
            rectY = Screen.height - POPUP_BEHIND_CAMERA_OFFSET_Y;
        }

        GUI.Box(new Rect(rectX, rectY, POPUP_WIDTH, POPUP_HEIGHT), $"[ {labelText} ]", popupStyle);
    }

    private void DrawEndGamePanel()
    {
        float panelX = (Screen.width - END_PANEL_WIDTH) * HALF_FACTOR;
        float panelY = (Screen.height - END_PANEL_HEIGHT) * HALF_FACTOR;
        float buttonWidth = END_PANEL_WIDTH - (END_BUTTON_MARGIN_X * 2f);

        GUI.Box(new Rect(panelX, panelY, END_PANEL_WIDTH, END_PANEL_HEIGHT), GUIContent.none);

        titleStyle.normal.textColor = playerWon ? VICTORY_TITLE_COLOR : DEFEAT_TITLE_COLOR;
        string title = playerWon ? "SALIDA ABIERTA - VICTORIA" : "DERROTA EN LA OSCURIDAD";
        GUI.Label(new Rect(panelX + END_TITLE_MARGIN, panelY + END_TITLE_MARGIN, END_PANEL_WIDTH - (END_TITLE_MARGIN * 2f), END_TITLE_HEIGHT), title, titleStyle);

        if (GUI.Button(new Rect(panelX + END_BUTTON_MARGIN_X, panelY + END_BUTTON_START_Y, buttonWidth, END_BUTTON_HEIGHT), "Reiniciar Nivel", buttonStyle))
        {
            RestartCurrentLevel();
        }

        if (GUI.Button(new Rect(panelX + END_BUTTON_MARGIN_X, panelY + END_BUTTON_START_Y + END_BUTTON_STEP_Y, buttonWidth, END_BUTTON_HEIGHT), "Menú Principal", buttonStyle))
        {
            LoadMainMenu();
        }

        if (GUI.Button(new Rect(panelX + END_BUTTON_MARGIN_X, panelY + END_BUTTON_START_Y + (END_BUTTON_STEP_Y * 2f), buttonWidth, END_BUTTON_HEIGHT), "Salir del Juego", buttonStyle))
        {
            QuitApplication();
        }
    }

    private void InitializeGUIStyles()
    {
        if (hudTextStyle == null)
        {
            hudTextStyle = new GUIStyle(GUI.skin.label) { fontSize = HUD_FONT_SIZE, fontStyle = FontStyle.Bold };
            hudTextStyle.normal.textColor = HUD_TEXT_COLOR;
        }

        if (popupStyle == null)
        {
            popupStyle = new GUIStyle(GUI.skin.box) { fontSize = POPUP_FONT_SIZE, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            popupStyle.normal.textColor = POPUP_TEXT_COLOR;
        }

        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = TITLE_FONT_SIZE, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }

        if (buttonStyle == null)
        {
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = BUTTON_FONT_SIZE, fontStyle = FontStyle.Bold };
        }
    }

    #endregion

    #region Navegación de Escenas y Menús (Botones UI)

    /// <summary>Recarga la escena activa restableciendo la escala de tiempo.</summary>
    public void RestartCurrentLevel()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    /// <summary>Carga la escena principal de juego configurada.</summary>
    public void LoadGameScene()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(gameSceneName);
    }

    /// <summary>Carga la escena del menú principal configurada.</summary>
    public void LoadMainMenu()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(mainMenuSceneName);
    }

    /// <summary>Muestra u oculta el panel de tutorial asociado al menú de pausa.</summary>
    public void SetTutorialPanelActive(bool isActive)
    {
        if (customTutorialPanel != null)
        {
            customTutorialPanel.SetActive(isActive);
        }
    }

    /// <summary>Finaliza la ejecución de la aplicación o detiene el modo Play en el Editor.</summary>
    public void QuitApplication()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    #endregion
}
