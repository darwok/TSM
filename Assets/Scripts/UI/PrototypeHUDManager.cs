using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gestor de interfaz distribuida en partida (HUD), detección automática de zona actual,
/// inventario de llaves por puerta, indicadores de proximidad, mensajes temporales de estado
/// y navegación de escenas. Utiliza una paleta sobria y semitransparente optimizada para entornos oscuros.
/// </summary>
public class PrototypeHUDManager : MonoBehaviour
{
    #region Constantes de Diseño y Paleta Oscura

    private const float SCREEN_MARGIN = 16f;
    private const float HALF_FACTOR = 0.5f;
    private const float CROSSHAIR_SIZE = 6f;
    private const float CROSSHAIR_ALPHA = 0.65f;

    // Panel superior centrado: Nivel, Zonas y Puntaje
    private const float TOP_CENTER_WIDTH = 340f;
    private const float TOP_CENTER_HEIGHT = 58f;

    // Panel superior izquierdo: Inventario de llaves
    private const float INVENTORY_WIDTH = 250f;
    private const float INVENTORY_HEADER_HEIGHT = 28f;
    private const float INVENTORY_ROW_HEIGHT = 22f;
    private const float INVENTORY_PADDING = 10f;

    // Panel superior derecho: Contador de enemigos
    private const float ENEMY_BOX_WIDTH = 210f;
    private const float ENEMY_BOX_HEIGHT = 40f;

    // Panel inferior izquierdo: Balas y Cooldown de Flash
    private const float BOTTOM_LEFT_WIDTH = 250f;
    private const float BOTTOM_LEFT_HEIGHT = 64f;

    // Panel lateral derecho: Referencia de controles
    private const float CONTROLS_WIDTH = 225f;
    private const float CONTROLS_HEIGHT = 126f;

    // Panel inferior centrado: Zona actual del jugador
    private const float ZONE_BADGE_WIDTH = 260f;
    private const float ZONE_BADGE_HEIGHT = 36f;

    // Mensajes de estado entre centro y borde inferior
    private const float STATUS_MSG_WIDTH = 420f;
    private const float STATUS_MSG_HEIGHT = 36f;
    private const float STATUS_MSG_SCREEN_Y_RATIO = 0.72f;
    private const float STATUS_MSG_FADE_DURATION = 0.6f;

    // Popups de proximidad sobre objetos en el mundo
    private const float POPUP_WIDTH = 250f;
    private const float POPUP_HEIGHT = 32f;
    private const float POPUP_SCREEN_MARGIN = 10f;
    private const float POPUP_BEHIND_CAMERA_OFFSET_Y = 95f;
    private const float POPUP_WORLD_Y_OFFSET = 0.65f;
    private const float DOOR_POPUP_WORLD_Y_OFFSET = 0.5f;
    private const float DOOR_POPUP_RANGE_EXTRA = 0.5f;

    // Panel de fin de partida
    private const float END_PANEL_WIDTH = 500f;
    private const float END_PANEL_HEIGHT = 260f;
    private const float END_TITLE_MARGIN = 20f;
    private const float END_TITLE_HEIGHT = 45f;
    private const float END_BUTTON_MARGIN_X = 80f;
    private const float END_BUTTON_START_Y = 80f;
    private const float END_BUTTON_STEP_Y = 55f;
    private const float END_BUTTON_HEIGHT = 45f;

    // Tipografía
    private const int HEADER_FONT_SIZE = 14;
    private const int BODY_FONT_SIZE = 15;
    private const int SMALL_FONT_SIZE = 13;
    private const int ZONE_FONT_SIZE = 16;
    private const int STATUS_FONT_SIZE = 16;
    private const int POPUP_FONT_SIZE = 15;
    private const int TITLE_FONT_SIZE = 26;
    private const int BUTTON_FONT_SIZE = 18;

    private const float ZONE_CHECK_INTERVAL = 0.2f;
    private const float MIN_ZONE_RADIUS = 1f;

    // Paleta de fondos semitransparentes sobrios (evita deslumbramiento en oscuridad total)
    private static readonly Color DARK_PANEL_BG = new Color(0.08f, 0.09f, 0.11f, 0.58f);
    private static readonly Color WHITE_GRAY_PANEL_BG = new Color(0.76f, 0.79f, 0.82f, 0.24f);
    private static readonly Color MUTED_GOLD_PANEL_BG = new Color(0.68f, 0.54f, 0.20f, 0.22f);
    private static readonly Color STATUS_BG = new Color(0.05f, 0.06f, 0.08f, 0.64f);
    private static readonly Color POPUP_BG = new Color(0.07f, 0.08f, 0.10f, 0.68f);

    // Paleta de textos apagados legibles en oscuridad
    private static readonly Color PRIMARY_TEXT_COLOR = new Color(0.86f, 0.88f, 0.90f, 0.92f);
    private static readonly Color SUBTLE_TEXT_COLOR = new Color(0.70f, 0.74f, 0.78f, 0.88f);
    private static readonly Color GOLD_TEXT_COLOR = new Color(0.90f, 0.83f, 0.62f, 0.92f);
    private static readonly Color STATUS_TEXT_COLOR = new Color(0.92f, 0.87f, 0.72f, 1f);
    private static readonly Color POPUP_TEXT_COLOR = new Color(0.74f, 0.87f, 0.90f, 0.92f);
    private static readonly Color VICTORY_TITLE_COLOR = new Color(0.45f, 0.82f, 0.52f, 1f);
    private static readonly Color DEFEAT_TITLE_COLOR = new Color(0.85f, 0.35f, 0.35f, 1f);

    #endregion

    #region Estructuras Auxiliares

    private struct KeyInventoryEntry
    {
        public string DisplayName;
        public int Collected;
        public int Required;
    }

    #endregion

    #region Configuración en Inspector

    [Header("HUD y Popups de Proximidad")]
    [Tooltip("Habilita el renderizado del HUD en partida y los indicadores de proximidad.")]
    public bool showInGameHUD = true;

    [Tooltip("Distancia máxima en metros para mostrar etiquetas de proximidad sobre objetos.")]
    public float proximityPopupDistance = 3.2f;

    [Tooltip("Duración en segundos de los mensajes temporales de estado (ítems, puertas selladas).")]
    public float statusMessageDuration = 2.6f;

    [Header("Etiquetas de Controles (Panel Derecho)")]
    [Tooltip("Texto mostrado para la acción de desplazamiento.")]
    public string moveControlLabel = "WASD : Moverse";

    [Tooltip("Texto mostrado para la acción del destello de cámara.")]
    public string flashControlLabel = "F / Clic Der : Flash";

    [Tooltip("Texto mostrado para la acción de disparo.")]
    public string shootControlLabel = "Clic Izq : Disparar";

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
    private int defeatedEnemies = 0;
    private int totalEnemies = 12;
    private int currentLevel = 1;
    private int activeZonesCount = 1;
    private int currentScore = 0;
    private float flashReadyTime = 0f;
    private bool gameEnded = false;
    private bool playerWon = false;

    private string currentZoneName = "---";
    private float nextZoneCheckTime = 0f;

    private string activeStatusMessage = string.Empty;
    private float statusMessageExpireTime = 0f;

    private readonly Dictionary<int, KeyInventoryEntry> keyInventory = new Dictionary<int, KeyInventoryEntry>();

    private PlayerPrototypeController playerController;
    private Camera mainCam;

    private Texture2D whiteTexture;
    private Texture2D darkPanelTexture;
    private Texture2D whiteGrayPanelTexture;
    private Texture2D goldPanelTexture;
    private Texture2D statusPanelTexture;
    private Texture2D popupPanelTexture;

    private GUIStyle centeredTextStyle;
    private GUIStyle leftTextStyle;
    private GUIStyle headerTextStyle;
    private GUIStyle goldTextStyle;
    private GUIStyle zoneTextStyle;
    private GUIStyle statusTextStyle;
    private GUIStyle popupStyle;
    private GUIStyle titleStyle;
    private GUIStyle buttonStyle;

    #endregion

    #region Ciclo de Vida Unity

    private void OnEnable()
    {
        GameEvents.OnAmmoChanged += HandleAmmoChanged;
        GameEvents.OnFlashCooldownStarted += HandleFlashCooldown;
        GameEvents.OnDoorKeyProgressChanged += HandleDoorKeyProgressChanged;
        GameEvents.OnEnemyProgressChanged += HandleEnemyProgressChanged;
        GameEvents.OnLevelAndZonesChanged += HandleLevelAndZonesChanged;
        GameEvents.OnScoreChanged += HandleScoreChanged;
        GameEvents.OnStatusMessage += HandleStatusMessage;
        GameEvents.OnGameEnded += HandleGameEnded;
    }

    private void OnDisable()
    {
        GameEvents.OnAmmoChanged -= HandleAmmoChanged;
        GameEvents.OnFlashCooldownStarted -= HandleFlashCooldown;
        GameEvents.OnDoorKeyProgressChanged -= HandleDoorKeyProgressChanged;
        GameEvents.OnEnemyProgressChanged -= HandleEnemyProgressChanged;
        GameEvents.OnLevelAndZonesChanged -= HandleLevelAndZonesChanged;
        GameEvents.OnScoreChanged -= HandleScoreChanged;
        GameEvents.OnStatusMessage -= HandleStatusMessage;
        GameEvents.OnGameEnded -= HandleGameEnded;
    }

    private void Start()
    {
        whiteTexture = CreateSolidTexture(Color.white);
        darkPanelTexture = CreateSolidTexture(DARK_PANEL_BG);
        whiteGrayPanelTexture = CreateSolidTexture(WHITE_GRAY_PANEL_BG);
        goldPanelTexture = CreateSolidTexture(MUTED_GOLD_PANEL_BG);
        statusPanelTexture = CreateSolidTexture(STATUS_BG);
        popupPanelTexture = CreateSolidTexture(POPUP_BG);

        mainCam = Camera.main;
        playerController = FindFirstObjectByType<PlayerPrototypeController>();
        UpdateCurrentPlayerZone();
    }

    private void Update()
    {
        if (Time.time >= nextZoneCheckTime)
        {
            nextZoneCheckTime = Time.time + ZONE_CHECK_INTERVAL;
            UpdateCurrentPlayerZone();
        }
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
            DrawStatusToast();
        }

        DrawTopCenterLevelAndScore();
        DrawTopLeftKeyInventory();
        DrawTopRightEnemies();
        DrawBottomLeftAmmoAndFlash();
        DrawRightControlsPanel();
        DrawBottomCenterCurrentZone();

        if (gameEnded && !loadDedicatedEndScenes)
        {
            DrawEndGamePanel();
        }
    }

    #endregion

    #region Manejadores de Eventos

    private void HandleAmmoChanged(int newAmmo) => currentAmmo = newAmmo;
    private void HandleFlashCooldown(float cooldownDuration) => flashReadyTime = Time.time + cooldownDuration;
    private void HandleScoreChanged(int newScore) => currentScore = newScore;

    private void HandleEnemyProgressChanged(int defeated, int total)
    {
        defeatedEnemies = defeated;
        totalEnemies = total;
    }

    private void HandleLevelAndZonesChanged(int level, int zones)
    {
        currentLevel = level;
        activeZonesCount = zones;
        keyInventory.Clear();
        UpdateCurrentPlayerZone();
    }

    private void HandleDoorKeyProgressChanged(int doorID, int collected, int required)
    {
        string doorName = ResolveDoorDisplayName(doorID);
        keyInventory[doorID] = new KeyInventoryEntry
        {
            DisplayName = doorName,
            Collected = collected,
            Required = required
        };
    }

    private void HandleStatusMessage(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        activeStatusMessage = message;
        statusMessageExpireTime = Time.time + statusMessageDuration;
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

    #region Detección Automática de Zona Actual

    /// <summary>
    /// Identifica la zona actual del jugador evaluando la distancia normalizada respecto al centro
    /// y radio de cada ZoneRoomNode registrado, sin requerir colliders ni objetos adicionales.
    /// </summary>
    private void UpdateCurrentPlayerZone()
    {
        if (playerController == null) playerController = FindFirstObjectByType<PlayerPrototypeController>();
        if (playerController == null || EnemyAndAmmoPoolManager.Instance == null) return;

        IReadOnlyList<ZoneRoomNode> zones = EnemyAndAmmoPoolManager.Instance.MapZones;
        if (zones == null || zones.Count == 0) return;

        Vector3 playerPos = playerController.transform.position;
        ZoneRoomNode bestZone = null;
        float bestNormalizedScore = float.MaxValue;

        foreach (ZoneRoomNode zone in zones)
        {
            if (zone == null) continue;
            float radius = Mathf.Max(MIN_ZONE_RADIUS, zone.zoneRadius);
            float dist = Vector3.Distance(
                new Vector3(playerPos.x, zone.transform.position.y, playerPos.z),
                zone.transform.position);
            float normalizedScore = dist / radius;

            if (normalizedScore < bestNormalizedScore)
            {
                bestNormalizedScore = normalizedScore;
                bestZone = zone;
            }
        }

        if (bestZone != null && !string.IsNullOrEmpty(bestZone.zoneDisplayName))
        {
            currentZoneName = bestZone.zoneDisplayName;
        }
    }

    private string ResolveDoorDisplayName(int doorID)
    {
        if (EnemyAndAmmoPoolManager.Instance != null)
        {
            foreach (ExitDoorController door in EnemyAndAmmoPoolManager.Instance.AllActiveDoors)
            {
                if (door != null && door.doorID == doorID)
                {
                    return door.doorDisplayName;
                }
            }
        }
        return $"Puerta {doorID}";
    }

    #endregion

    #region Renderizado de Paneles Distribuidos del HUD

    private void DrawCenterCrosshair()
    {
        float centerX = (Screen.width - CROSSHAIR_SIZE) * HALF_FACTOR;
        float centerY = (Screen.height - CROSSHAIR_SIZE) * HALF_FACTOR;
        GUI.color = new Color(1f, 1f, 1f, CROSSHAIR_ALPHA);
        GUI.DrawTexture(new Rect(centerX, centerY, CROSSHAIR_SIZE, CROSSHAIR_SIZE), whiteTexture);
        GUI.color = Color.white;
    }

    /// <summary>Borde superior centrado: Nivel, zonas activas y puntaje en vivo.</summary>
    private void DrawTopCenterLevelAndScore()
    {
        float x = (Screen.width - TOP_CENTER_WIDTH) * HALF_FACTOR;
        Rect panel = new Rect(x, SCREEN_MARGIN, TOP_CENTER_WIDTH, TOP_CENTER_HEIGHT);
        GUI.DrawTexture(panel, darkPanelTexture);

        int maxZonesDisplay = EnemyAndAmmoPoolManager.Instance != null
            ? EnemyAndAmmoPoolManager.Instance.maxZonesCap
            : activeZonesCount;

        GUI.Label(new Rect(x, SCREEN_MARGIN + 6f, TOP_CENTER_WIDTH, 22f),
            $"NIVEL {currentLevel}  |  ZONAS ACTIVAS: {activeZonesCount}/{maxZonesDisplay}", centeredTextStyle);
        GUI.Label(new Rect(x, SCREEN_MARGIN + 30f, TOP_CENTER_WIDTH, 22f),
            $"Puntaje: {currentScore}", centeredTextStyle);
    }

    /// <summary>Esquina superior izquierda: Inventario de llaves recolectadas por puerta/zona.</summary>
    private void DrawTopLeftKeyInventory()
    {
        int rowCount = Mathf.Max(1, keyInventory.Count);
        float boxHeight = INVENTORY_HEADER_HEIGHT + (rowCount * INVENTORY_ROW_HEIGHT) + INVENTORY_PADDING;
        Rect panel = new Rect(SCREEN_MARGIN, SCREEN_MARGIN, INVENTORY_WIDTH, boxHeight);
        GUI.DrawTexture(panel, darkPanelTexture);

        GUI.Label(new Rect(SCREEN_MARGIN + INVENTORY_PADDING, SCREEN_MARGIN + 6f, INVENTORY_WIDTH - (INVENTORY_PADDING * 2f), INVENTORY_HEADER_HEIGHT),
            "INVENTARIO DE LLAVES", headerTextStyle);

        float rowY = SCREEN_MARGIN + INVENTORY_HEADER_HEIGHT + 2f;
        if (keyInventory.Count == 0)
        {
            GUI.Label(new Rect(SCREEN_MARGIN + INVENTORY_PADDING, rowY, INVENTORY_WIDTH - (INVENTORY_PADDING * 2f), INVENTORY_ROW_HEIGHT),
                "Sin llaves recolectadas", leftTextStyle);
            return;
        }

        foreach (KeyValuePair<int, KeyInventoryEntry> pair in keyInventory)
        {
            KeyInventoryEntry entry = pair.Value;
            string suffix = entry.Collected >= entry.Required ? " (LISTA)" : string.Empty;
            GUI.Label(new Rect(SCREEN_MARGIN + INVENTORY_PADDING, rowY, INVENTORY_WIDTH - (INVENTORY_PADDING * 2f), INVENTORY_ROW_HEIGHT),
                $"{entry.DisplayName}: {entry.Collected}/{entry.Required}{suffix}", leftTextStyle);
            rowY += INVENTORY_ROW_HEIGHT;
        }
    }

    /// <summary>Esquina superior derecha: Cantidad de enemigos eliminados respecto al total.</summary>
    private void DrawTopRightEnemies()
    {
        float x = Screen.width - ENEMY_BOX_WIDTH - SCREEN_MARGIN;
        Rect panel = new Rect(x, SCREEN_MARGIN, ENEMY_BOX_WIDTH, ENEMY_BOX_HEIGHT);
        GUI.DrawTexture(panel, darkPanelTexture);

        GUI.Label(panel, $"Enemigos: {defeatedEnemies} / {totalEnemies}", centeredTextStyle);
    }

    /// <summary>Esquina inferior izquierda: Recuadro blanco-gris semitransparente con balas y cooldown de flash.</summary>
    private void DrawBottomLeftAmmoAndFlash()
    {
        float y = Screen.height - BOTTOM_LEFT_HEIGHT - SCREEN_MARGIN;
        Rect panel = new Rect(SCREEN_MARGIN, y, BOTTOM_LEFT_WIDTH, BOTTOM_LEFT_HEIGHT);
        GUI.DrawTexture(panel, whiteGrayPanelTexture);

        string flashText = (Time.time >= flashReadyTime)
            ? "Flash: LISTO"
            : $"Flash: {(flashReadyTime - Time.time):F1}s";

        GUI.Label(new Rect(SCREEN_MARGIN + 12f, y + 9f, BOTTOM_LEFT_WIDTH - 24f, 22f), $"Balas: {currentAmmo}", leftTextStyle);
        GUI.Label(new Rect(SCREEN_MARGIN + 12f, y + 34f, BOTTOM_LEFT_WIDTH - 24f, 22f), flashText, leftTextStyle);
    }

    /// <summary>Borde lateral derecho: Recuadro dorado semitransparente con los controles del juego.</summary>
    private void DrawRightControlsPanel()
    {
        float x = Screen.width - CONTROLS_WIDTH - SCREEN_MARGIN;
        float y = (Screen.height - CONTROLS_HEIGHT) * HALF_FACTOR;
        Rect panel = new Rect(x, y, CONTROLS_WIDTH, CONTROLS_HEIGHT);
        GUI.DrawTexture(panel, goldPanelTexture);

        string interactKeyName = (playerController != null) ? playerController.interactKey.ToString() : "E";
        float textX = x + 12f;
        float textW = CONTROLS_WIDTH - 24f;

        GUI.Label(new Rect(textX, y + 8f, textW, 20f), "CONTROLES", goldTextStyle);
        GUI.Label(new Rect(textX, y + 32f, textW, 20f), moveControlLabel, goldTextStyle);
        GUI.Label(new Rect(textX, y + 54f, textW, 20f), flashControlLabel, goldTextStyle);
        GUI.Label(new Rect(textX, y + 76f, textW, 20f), shootControlLabel, goldTextStyle);
        GUI.Label(new Rect(textX, y + 98f, textW, 20f), $"{interactKeyName} : Interactuar", goldTextStyle);
    }

    /// <summary>Borde inferior centrado: Zona actual donde se encuentra el jugador.</summary>
    private void DrawBottomCenterCurrentZone()
    {
        float x = (Screen.width - ZONE_BADGE_WIDTH) * HALF_FACTOR;
        float y = Screen.height - ZONE_BADGE_HEIGHT - SCREEN_MARGIN;
        Rect panel = new Rect(x, y, ZONE_BADGE_WIDTH, ZONE_BADGE_HEIGHT);
        GUI.DrawTexture(panel, darkPanelTexture);

        GUI.Label(panel, currentZoneName, zoneTextStyle);
    }

    /// <summary>Entre el centro y el borde inferior: Mensajes temporales de estado con desvanecimiento.</summary>
    private void DrawStatusToast()
    {
        if (string.IsNullOrEmpty(activeStatusMessage) || Time.time >= statusMessageExpireTime) return;

        float remaining = statusMessageExpireTime - Time.time;
        float alpha = Mathf.Clamp01(remaining / STATUS_MSG_FADE_DURATION);

        float x = (Screen.width - STATUS_MSG_WIDTH) * HALF_FACTOR;
        float y = (Screen.height * STATUS_MSG_SCREEN_Y_RATIO) - (STATUS_MSG_HEIGHT * HALF_FACTOR);
        Rect toastRect = new Rect(x, y, STATUS_MSG_WIDTH, STATUS_MSG_HEIGHT);

        Color previousColor = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(toastRect, statusPanelTexture);
        GUI.Label(toastRect, activeStatusMessage, statusTextStyle);
        GUI.color = previousColor;
    }

    private void DrawProximityPopups()
    {
        if (EnemyAndAmmoPoolManager.Instance == null) return;
        if (mainCam == null) mainCam = Camera.main;
        if (playerController == null) playerController = FindFirstObjectByType<PlayerPrototypeController>();
        if (mainCam == null || playerController == null) return;

        Vector3 playerPos = playerController.transform.position;

        foreach (GameObject ammoObj in EnemyAndAmmoPoolManager.Instance.ActiveAmmoPickups)
        {
            if (ammoObj != null && ammoObj.activeInHierarchy &&
                Vector3.Distance(playerPos, ammoObj.transform.position) <= proximityPopupDistance)
            {
                DrawWorldTag(ammoObj.transform.position + Vector3.up * POPUP_WORLD_Y_OFFSET, "Ammo");
            }
        }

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

        Rect rect = new Rect(rectX, rectY, POPUP_WIDTH, POPUP_HEIGHT);
        GUI.DrawTexture(rect, popupPanelTexture);
        GUI.Label(rect, $"[ {labelText} ]", popupStyle);
    }

    private void DrawEndGamePanel()
    {
        float panelX = (Screen.width - END_PANEL_WIDTH) * HALF_FACTOR;
        float panelY = (Screen.height - END_PANEL_HEIGHT) * HALF_FACTOR;
        float buttonWidth = END_PANEL_WIDTH - (END_BUTTON_MARGIN_X * 2f);

        GUI.DrawTexture(new Rect(panelX, panelY, END_PANEL_WIDTH, END_PANEL_HEIGHT), darkPanelTexture);

        titleStyle.normal.textColor = playerWon ? VICTORY_TITLE_COLOR : DEFEAT_TITLE_COLOR;
        string title = playerWon ? $"SALIDA ABIERTA - PUNTAJE: {currentScore}" : $"DERROTA - PUNTAJE: {currentScore}";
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

    #endregion

    #region Inicialización de Texturas y Estilos

    private static Texture2D CreateSolidTexture(Color color)
    {
        Texture2D tex = new Texture2D(1, 1);
        tex.SetPixel(0, 0, color);
        tex.Apply();
        return tex;
    }

    private void InitializeGUIStyles()
    {
        if (centeredTextStyle == null)
        {
            centeredTextStyle = new GUIStyle(GUI.skin.label) { fontSize = BODY_FONT_SIZE, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            centeredTextStyle.normal.textColor = PRIMARY_TEXT_COLOR;
        }

        if (leftTextStyle == null)
        {
            leftTextStyle = new GUIStyle(GUI.skin.label) { fontSize = BODY_FONT_SIZE, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleLeft };
            leftTextStyle.normal.textColor = PRIMARY_TEXT_COLOR;
        }

        if (headerTextStyle == null)
        {
            headerTextStyle = new GUIStyle(GUI.skin.label) { fontSize = HEADER_FONT_SIZE, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            headerTextStyle.normal.textColor = SUBTLE_TEXT_COLOR;
        }

        if (goldTextStyle == null)
        {
            goldTextStyle = new GUIStyle(GUI.skin.label) { fontSize = SMALL_FONT_SIZE, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            goldTextStyle.normal.textColor = GOLD_TEXT_COLOR;
        }

        if (zoneTextStyle == null)
        {
            zoneTextStyle = new GUIStyle(GUI.skin.label) { fontSize = ZONE_FONT_SIZE, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            zoneTextStyle.normal.textColor = PRIMARY_TEXT_COLOR;
        }

        if (statusTextStyle == null)
        {
            statusTextStyle = new GUIStyle(GUI.skin.label) { fontSize = STATUS_FONT_SIZE, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            statusTextStyle.normal.textColor = STATUS_TEXT_COLOR;
        }

        if (popupStyle == null)
        {
            popupStyle = new GUIStyle(GUI.skin.label) { fontSize = POPUP_FONT_SIZE, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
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
