using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gestor de interfaz y flujo de escenas para la Entrega 4 (Beta).
/// Muestra la mira central, el Nivel y Zonas activas (1 a 6), balas, llaves de la salida y los popups
/// dinámicos en pantalla ("Ammo", "Key Piece [Zona]" y "Exit / Puerta [E]").
/// Incluye soporte opcional para conectar tu Canvas externo de Menú de Pausa y Tutorial (de Sombra Rural).
/// </summary>
public class PrototypeHUDManager : MonoBehaviour
{
    private const float CROSSHAIR_SIZE = 6f;
    private const float HUD_BOX_WIDTH = 380f;
    private const float HUD_BOX_HEIGHT = 168f;
    private const float HUD_MARGIN = 16f;
    private const float POPUP_WIDTH = 260f;
    private const float POPUP_HEIGHT = 34f;
    private const float POPUP_WORLD_Y_OFFSET = 0.65f;

    [Header("Configuración del HUD y Popups de Proximidad")]
    public bool showInGameHUD = true;
    [Tooltip("Distancia en metros a la que aparece en pantalla el tag/popup de Ammo, Key Piece o Exit.")]
    public float proximityPopupDistance = 3.2f;
    public string gameSceneName = "SampleScene";
    public string mainMenuSceneName = "MainMenu";
    public string victorySceneName = "Victory";
    public string gameOverSceneName = "GameOver";
    [Tooltip("Si está activo, carga las escenas dedicadas Victory / GameOver cuando termina la partida.")]
    public bool loadDedicatedEndScenes = false;

    [Header("Integración Opcional con tu Canvas de Pausa / Tutorial")]
    [Tooltip("Arrastra aquí el panel raíz de tu Canvas de Pausa (cuando lo pases de tu otro proyecto).")]
    public GameObject customPauseMenuCanvas;
    [Tooltip("Arrastra aquí el panel del Tutorial dentro de tu Canvas de Pausa.")]
    public GameObject customTutorialPanel;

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

    void OnEnable()
    {
        PlayerPrototypeController.OnAmmoChanged += HandleAmmoChanged;
        PlayerPrototypeController.OnFlashCooldownStarted += HandleFlashCooldown;
        PlayerPrototypeController.OnKeyPiecesChanged += HandleKeyPiecesChanged;
        EnemyAndAmmoPoolManager.OnEnemyProgressChanged += HandleEnemyProgressChanged;
        EnemyAndAmmoPoolManager.OnLevelAndZonesChanged += HandleLevelAndZonesChanged;
        EnemyAndAmmoPoolManager.OnGameEnded += HandleGameEnded;
    }

    void OnDisable()
    {
        PlayerPrototypeController.OnAmmoChanged -= HandleAmmoChanged;
        PlayerPrototypeController.OnFlashCooldownStarted -= HandleFlashCooldown;
        PlayerPrototypeController.OnKeyPiecesChanged -= HandleKeyPiecesChanged;
        EnemyAndAmmoPoolManager.OnEnemyProgressChanged -= HandleEnemyProgressChanged;
        EnemyAndAmmoPoolManager.OnLevelAndZonesChanged -= HandleLevelAndZonesChanged;
        EnemyAndAmmoPoolManager.OnGameEnded -= HandleGameEnded;
    }

    void Start()
    {
        whiteTexture = new Texture2D(1, 1);
        whiteTexture.SetPixel(0, 0, Color.white);
        whiteTexture.Apply();

        mainCam = Camera.main;
        playerController = FindFirstObjectByType<PlayerPrototypeController>();
    }

    private void HandleAmmoChanged(int newAmmo) => currentAmmo = newAmmo;
    private void HandleFlashCooldown(float cooldownDuration) => flashReadyTime = Time.time + cooldownDuration;

    private void HandleKeyPiecesChanged(int collected, int required)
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

    void OnGUI()
    {
        if (!showInGameHUD) return;
        if (customPauseMenuCanvas != null && customPauseMenuCanvas.activeInHierarchy) return;

        InicializarEstilosGUI();

        if (!gameEnded)
        {
            float centerX = (Screen.width - CROSSHAIR_SIZE) * 0.5f;
            float centerY = (Screen.height - CROSSHAIR_SIZE) * 0.5f;
            GUI.color = new Color(1f, 1f, 1f, 0.75f);
            GUI.DrawTexture(new Rect(centerX, centerY, CROSSHAIR_SIZE, CROSSHAIR_SIZE), whiteTexture);
            GUI.color = Color.white;

            DibujarPopupsDeProximidad();
        }

        Rect hudRect = new Rect(HUD_MARGIN, HUD_MARGIN, HUD_BOX_WIDTH, HUD_BOX_HEIGHT);
        GUI.Box(hudRect, GUIContent.none);

        string flashStatus = (Time.time >= flashReadyTime)
            ? "LISTO [Clic Der / F]"
            : $"RECARGANDO ({(flashReadyTime - Time.time):F1}s)";

        string keyStatus = (collectedExitKeys >= requiredExitKeys)
            ? $"{collectedExitKeys} / {requiredExitKeys} (¡SALIDA ILUMINADA!)"
            : $"{collectedExitKeys} / {requiredExitKeys}";

        GUI.Label(new Rect(HUD_MARGIN + 12f, HUD_MARGIN + 10f, HUD_BOX_WIDTH - 20f, 26f),
            $"Nivel {currentLevel} (Zonas activas: {activeZonesCount}/6)", hudTextStyle);
        GUI.Label(new Rect(HUD_MARGIN + 12f, HUD_MARGIN + 38f, HUD_BOX_WIDTH - 20f, 26f),
            $"Balas disponibles: {currentAmmo}", hudTextStyle);
        GUI.Label(new Rect(HUD_MARGIN + 12f, HUD_MARGIN + 66f, HUD_BOX_WIDTH - 20f, 26f),
            $"Llaves de Salida (Exit): {keyStatus}", hudTextStyle);
        GUI.Label(new Rect(HUD_MARGIN + 12f, HUD_MARGIN + 94f, HUD_BOX_WIDTH - 20f, 26f),
            $"Flash de Cámara: {flashStatus}", hudTextStyle);
        GUI.Label(new Rect(HUD_MARGIN + 12f, HUD_MARGIN + 122f, HUD_BOX_WIDTH - 20f, 26f),
            $"Enemigos eliminados: {defeatedEnemies} / {totalEnemies}", hudTextStyle);

        if (gameEnded && !loadDedicatedEndScenes)
        {
            DibujarPantallaFinDePartida();
        }
    }

    void DibujarPopupsDeProximidad()
    {
        if (EnemyAndAmmoPoolManager.Instance == null) return;
        if (mainCam == null) mainCam = Camera.main;
        if (playerController == null) playerController = FindFirstObjectByType<PlayerPrototypeController>();
        if (mainCam == null || playerController == null) return;

        Vector3 playerPos = playerController.transform.position;

        // 1. Popups para cajas de munición ("Ammo")
        foreach (GameObject ammoObj in EnemyAndAmmoPoolManager.Instance.ActiveAmmoPickups)
        {
            if (ammoObj != null && ammoObj.activeInHierarchy)
            {
                if (Vector3.Distance(playerPos, ammoObj.transform.position) <= proximityPopupDistance)
                {
                    DibujarEtiquetaEnPantalla(ammoObj.transform.position + Vector3.up * POPUP_WORLD_Y_OFFSET, "Ammo");
                }
            }
        }

        // 2. Popups para piezas de llave ("Key Piece")
        foreach (GameObject keyObj in EnemyAndAmmoPoolManager.Instance.ActiveKeyPieces)
        {
            if (keyObj != null && keyObj.activeInHierarchy)
            {
                if (Vector3.Distance(playerPos, keyObj.transform.position) <= proximityPopupDistance)
                {
                    KeyPieceItem item = keyObj.GetComponent<KeyPieceItem>();
                    string label = (item != null && !string.IsNullOrEmpty(item.keyDisplayName))
                        ? item.keyDisplayName
                        : "Key Piece";
                    DibujarEtiquetaEnPantalla(keyObj.transform.position + Vector3.up * POPUP_WORLD_Y_OFFSET, label);
                }
            }
        }

        // 3. Popups para puertas cerradas o desbloqueadas que SÍ forman parte del nivel actual
        string keyName = playerController.interactKey.ToString();
        foreach (ExitDoorController door in EnemyAndAmmoPoolManager.Instance.AllActiveDoors)
        {
            if (door == null || !door.gameObject.activeInHierarchy) continue;
            if (door.estadoActual == ExitDoorController.EstadoPuerta.Abierta ||
                door.estadoActual == ExitDoorController.EstadoPuerta.PasoLibreAbierta ||
                door.estadoActual == ExitDoorController.EstadoPuerta.SelladaInactiva)
                continue;

            float distToDoor = Vector3.Distance(playerPos, door.transform.position);
            float maxDoorPopupDist = Mathf.Max(proximityPopupDistance, door.interactionDistance + 0.5f);

            if (distToDoor <= maxDoorPopupDist)
            {
                int haveKeys = playerController.GetCollectedKeysForDoor(door.doorID);
                int needKeys = door.requiredKeysForThisDoor;
                string doorLabel = (haveKeys >= needKeys)
                    ? $"{door.doorDisplayName} [{keyName}]"
                    : $"{door.doorDisplayName} ({haveKeys}/{needKeys})";

                DibujarEtiquetaEnPantalla(door.transform.position + Vector3.up * 0.5f, doorLabel);
            }
        }
    }

    void DibujarEtiquetaEnPantalla(Vector3 worldPos, string labelText)
    {
        Vector3 screenPos = mainCam.WorldToScreenPoint(worldPos);
        float rectX;
        float rectY;

        if (screenPos.z > 0f)
        {
            rectX = Mathf.Clamp(screenPos.x - (POPUP_WIDTH * 0.5f), 10f, Screen.width - POPUP_WIDTH - 10f);
            rectY = Mathf.Clamp(Screen.height - screenPos.y - (POPUP_HEIGHT * 0.5f), 10f, Screen.height - POPUP_HEIGHT - 10f);
        }
        else
        {
            rectX = (Screen.width - POPUP_WIDTH) * 0.5f;
            rectY = Screen.height - 95f;
        }

        Rect popupRect = new Rect(rectX, rectY, POPUP_WIDTH, POPUP_HEIGHT);
        GUI.Box(popupRect, $"[ {labelText} ]", popupStyle);
    }

    void InicializarEstilosGUI()
    {
        if (hudTextStyle == null)
        {
            hudTextStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold
            };
            hudTextStyle.normal.textColor = new Color(0.9f, 0.94f, 1f, 1f);
        }

        if (popupStyle == null)
        {
            popupStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 17,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            popupStyle.normal.textColor = new Color(0f, 0.95f, 1f, 1f);
        }

        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 28,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
        }

        if (buttonStyle == null)
        {
            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 19,
                fontStyle = FontStyle.Bold
            };
        }
    }

    void DibujarPantallaFinDePartida()
    {
        float panelW = 500f;
        float panelH = 260f;
        float panelX = (Screen.width - panelW) * 0.5f;
        float panelY = (Screen.height - panelH) * 0.5f;

        GUI.Box(new Rect(panelX, panelY, panelW, panelH), GUIContent.none);

        titleStyle.normal.textColor = playerWon ? new Color(0.4f, 0.95f, 0.5f) : new Color(0.95f, 0.3f, 0.3f);
        string titulo = playerWon ? "¡ABRISTE LA SALIDA Y ESCAPASTE!" : "¡TE ALCANZARON EN LA OSCURIDAD!";
        GUI.Label(new Rect(panelX + 20f, panelY + 20f, panelW - 40f, 45f), titulo, titleStyle);

        if (GUI.Button(new Rect(panelX + 80f, panelY + 80f, panelW - 160f, 45f), "Reiniciar Nivel", buttonStyle))
        {
            ReiniciarNivelActual();
        }

        if (GUI.Button(new Rect(panelX + 80f, panelY + 135f, panelW - 160f, 45f), "Menú Principal", buttonStyle))
        {
            CargarMenuPrincipal();
        }

        if (GUI.Button(new Rect(panelX + 80f, panelY + 190f, panelW - 160f, 45f), "Salir del Juego", buttonStyle))
        {
            SalirDelJuego();
        }
    }

    // --- Funciones públicas para botones de MainMenu, Victory, GameOver y tu Canvas de Pausa ---

    public void ReiniciarNivelActual()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void CargarEscenaDeJuego()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(gameSceneName);
    }

    public void CargarMenuPrincipal()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(mainMenuSceneName);
    }

    public void AbrirCerrarTutorial(bool mostrar)
    {
        if (customTutorialPanel != null)
        {
            customTutorialPanel.SetActive(mostrar);
        }
    }

    public void SalirDelJuego()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}