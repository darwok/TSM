using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gestor de HUD basado completamente en Unity Canvas y TextMeshPro (sin OnGUI).
/// Administra los paneles distribuidos (nivel/zonas/puntaje, inventario dinámico de llaves,
/// enemigos, munición/flash, zona actual, mensajes temporales y aviso de proximidad a puertas)
/// y la transición automática hacia escenas de Victoria o Derrota.
/// </summary>
public class PrototypeHUDManager : MonoBehaviour
{
    #region Constantes

    private const float ZONE_CHECK_INTERVAL = 0.2f;
    private const float MIN_ZONE_RADIUS = 1f;
    private const float DOOR_PROMPT_RANGE_EXTRA = 0.5f;
    private const float STATUS_FADE_DURATION = 0.55f;
    private const string UNKNOWN_ZONE_LABEL = "---";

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

    [Header("Contenedor Raíz del HUD")]
    [Tooltip("Objeto padre que agrupa todos los elementos del HUD en partida (se oculta al terminar la partida).")]
    [SerializeField] private GameObject hudRoot;

    [Tooltip("Objeto visual de la mira central (Crosshair).")]
    [SerializeField] private GameObject crosshairObject;

    [Header("Superior Centrado: Nivel, Zonas y Puntaje")]
    [Tooltip("Texto para el nivel actual y la cantidad de zonas activas.")]
    [SerializeField] private TextMeshProUGUI levelZonesText;

    [Tooltip("Texto para la puntuación acumulada en tiempo real.")]
    [SerializeField] private TextMeshProUGUI scoreText;

    [Header("Superior Izquierda: Inventario de Llaves")]
    [Tooltip("Texto multilínea donde se listan las llaves recolectadas por puerta.")]
    [SerializeField] private TextMeshProUGUI inventoryListText;

    [Header("Superior Derecha: Enemigos")]
    [Tooltip("Texto para el contador de enemigos eliminados respecto al total del nivel.")]
    [SerializeField] private TextMeshProUGUI enemiesText;

    [Header("Inferior Izquierda: Munición y Flash")]
    [Tooltip("Texto para la munición disponible.")]
    [SerializeField] private TextMeshProUGUI ammoText;

    [Tooltip("Texto para el estado y cooldown del destello de cámara.")]
    [SerializeField] private TextMeshProUGUI flashStatusText;

    [Header("Inferior Centrado: Zona Actual")]
    [Tooltip("Texto que muestra el nombre de la zona donde se encuentra el jugador.")]
    [SerializeField] private TextMeshProUGUI currentZoneText;

    [Header("Centro-Inferior: Mensajes de Estado")]
    [Tooltip("CanvasGroup del recuadro de mensajes temporales (ítems recolectados, puerta sellada).")]
    [SerializeField] private CanvasGroup statusMessageGroup;

    [Tooltip("Texto de los mensajes temporales de estado.")]
    [SerializeField] private TextMeshProUGUI statusMessageText;

    [Tooltip("Duración total en segundos de cada mensaje temporal.")]
    [SerializeField] private float statusMessageDuration = 2.6f;

    [Header("Indicador de Proximidad a Puertas")]
    [Tooltip("Objeto contenedor del aviso de interacción cuando el jugador se acerca a una puerta.")]
    [SerializeField] private GameObject proximityPromptObject;

    [Tooltip("Texto del aviso de proximidad (ej. [E] Abrir Exit).")]
    [SerializeField] private TextMeshProUGUI proximityPromptText;

    [Header("Flujo de Escenas de Fin de Partida")]
    [Tooltip("Si está activo, carga las escenas dedicadas de Victoria o Derrota al concluir la partida.")]
    public bool loadDedicatedEndScenes = true;

    [Tooltip("Nombre de la escena dedicada de victoria.")]
    public string victorySceneName = "Victory";

    [Tooltip("Nombre de la escena dedicada de derrota.")]
    public string gameOverSceneName = "GameOver";

    #endregion

    #region Estado Interno

    private readonly Dictionary<int, KeyInventoryEntry> keyInventory = new Dictionary<int, KeyInventoryEntry>();
    private readonly StringBuilder inventoryBuilder = new StringBuilder();

    private PlayerPrototypeController playerController;
    private int currentAmmo = 5;
    private int defeatedEnemies = 0;
    private int totalEnemies = 12;
    private int currentLevel = 1;
    private int activeZonesCount = 1;
    private int currentScore = 0;
    private float flashReadyTime = 0f;
    private float nextZoneCheckTime = 0f;
    private float statusExpireTime = 0f;
    private bool gameEnded = false;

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
        playerController = FindFirstObjectByType<PlayerPrototypeController>();

        if (statusMessageGroup != null)
        {
            statusMessageGroup.alpha = 0f;
        }

        if (proximityPromptObject != null)
        {
            proximityPromptObject.SetActive(false);
        }

        RefreshAllStaticFields();
        UpdateCurrentPlayerZone();
    }

    private void Update()
    {
        if (gameEnded) return;

        bool isGameplayActive = Time.timeScale > 0f;
        if (crosshairObject != null)
        {
            crosshairObject.SetActive(isGameplayActive);
        }

        UpdateFlashStatusLabel();
        UpdateStatusMessageFade();

        if (!isGameplayActive)
        {
            if (proximityPromptObject != null) proximityPromptObject.SetActive(false);
            return;
        }

        if (Time.time >= nextZoneCheckTime)
        {
            nextZoneCheckTime = Time.time + ZONE_CHECK_INTERVAL;
            UpdateCurrentPlayerZone();
        }

        UpdateDoorProximityPrompt();
    }

    #endregion

    #region Manejadores de Eventos

    private void HandleAmmoChanged(int ammo)
    {
        currentAmmo = ammo;
        if (ammoText != null)
        {
            ammoText.text = $"Balas: {currentAmmo}";
        }
    }

    private void HandleFlashCooldown(float duration)
    {
        flashReadyTime = Time.time + duration;
        UpdateFlashStatusLabel();
    }

    private void HandleEnemyProgressChanged(int defeated, int total)
    {
        defeatedEnemies = defeated;
        totalEnemies = total;
        if (enemiesText != null)
        {
            enemiesText.text = $"Enemigos: {defeatedEnemies} / {totalEnemies}";
        }
    }

    private void HandleLevelAndZonesChanged(int level, int zones)
    {
        currentLevel = level;
        activeZonesCount = zones;
        keyInventory.Clear();

        if (levelZonesText != null)
        {
            levelZonesText.text = $"Nivel {currentLevel}  |  Zonas: {activeZonesCount}";
        }

        RefreshInventoryLabel();
        UpdateCurrentPlayerZone();
    }

    private void HandleScoreChanged(int totalScore)
    {
        currentScore = totalScore;
        if (scoreText != null)
        {
            scoreText.text = $"Puntaje: {currentScore}";
        }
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

        RefreshInventoryLabel();
    }

    private void HandleStatusMessage(string message)
    {
        if (string.IsNullOrEmpty(message)) return;

        if (statusMessageText != null)
        {
            statusMessageText.text = message;
        }

        statusExpireTime = Time.time + statusMessageDuration;
        if (statusMessageGroup != null)
        {
            statusMessageGroup.alpha = 1f;
        }
    }

    private void HandleGameEnded(bool won)
    {
        gameEnded = true;

        if (hudRoot != null)
        {
            hudRoot.SetActive(false);
        }

        if (loadDedicatedEndScenes)
        {
            string targetScene = won ? victorySceneName : gameOverSceneName;
            if (!string.IsNullOrEmpty(targetScene))
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(targetScene);
            }
        }
    }

    #endregion

    #region Actualización de Textos y Proximidad

    private void RefreshAllStaticFields()
    {
        HandleAmmoChanged(currentAmmo);
        HandleEnemyProgressChanged(defeatedEnemies, totalEnemies);
        HandleScoreChanged(currentScore);
        if (levelZonesText != null)
        {
            levelZonesText.text = $"Nivel {currentLevel}  |  Zonas: {activeZonesCount}";
        }
        RefreshInventoryLabel();
        UpdateFlashStatusLabel();
    }

    private void UpdateFlashStatusLabel()
    {
        if (flashStatusText == null) return;

        float remaining = Mathf.Max(0f, flashReadyTime - Time.time);
        flashStatusText.text = remaining <= 0.01f
            ? "Flash: LISTO"
            : $"Flash: {remaining:F1}s";
    }

    private void RefreshInventoryLabel()
    {
        if (inventoryListText == null) return;

        if (keyInventory.Count == 0)
        {
            inventoryListText.text = "Sin llaves";
            return;
        }

        inventoryBuilder.Clear();
        bool first = true;
        foreach (KeyInventoryEntry entry in keyInventory.Values)
        {
            if (!first) inventoryBuilder.Append('\n');
            inventoryBuilder.Append(entry.DisplayName)
                            .Append(": ")
                            .Append(entry.Collected)
                            .Append('/')
                            .Append(entry.Required);
            first = false;
        }

        inventoryListText.text = inventoryBuilder.ToString();
    }

    private void UpdateStatusMessageFade()
    {
        if (statusMessageGroup == null) return;

        float remaining = statusExpireTime - Time.time;
        if (remaining <= 0f)
        {
            statusMessageGroup.alpha = 0f;
            return;
        }

        statusMessageGroup.alpha = remaining < STATUS_FADE_DURATION
            ? Mathf.Clamp01(remaining / STATUS_FADE_DURATION)
            : 1f;
    }

    /// <summary>
    /// Determina la zona actual del jugador evaluando la distancia normalizada respecto al radio de cada ZoneRoomNode.
    /// </summary>
    private void UpdateCurrentPlayerZone()
    {
        if (currentZoneText == null) return;

        if (playerController == null)
        {
            playerController = FindFirstObjectByType<PlayerPrototypeController>();
        }

        if (playerController == null || EnemyAndAmmoPoolManager.Instance == null)
        {
            currentZoneText.text = UNKNOWN_ZONE_LABEL;
            return;
        }

        IReadOnlyList<ZoneRoomNode> zones = EnemyAndAmmoPoolManager.Instance.MapZones;
        if (zones == null || zones.Count == 0)
        {
            currentZoneText.text = UNKNOWN_ZONE_LABEL;
            return;
        }

        Vector3 playerPos = playerController.transform.position;
        ZoneRoomNode bestZone = null;
        float bestNormalizedDistance = float.MaxValue;

        foreach (ZoneRoomNode zone in zones)
        {
            if (zone == null) continue;

            float radius = Mathf.Max(MIN_ZONE_RADIUS, zone.zoneRadius);
            float normalizedDist = Vector3.Distance(playerPos, zone.transform.position) / radius;
            if (normalizedDist < bestNormalizedDistance)
            {
                bestNormalizedDistance = normalizedDist;
                bestZone = zone;
            }
        }

        currentZoneText.text = (bestZone != null && !string.IsNullOrEmpty(bestZone.zoneDisplayName))
            ? bestZone.zoneDisplayName
            : UNKNOWN_ZONE_LABEL;
    }

    /// <summary>
    /// Muestra en el Canvas el aviso de interacción para la puerta más cercana dentro del rango permitido.
    /// </summary>
    private void UpdateDoorProximityPrompt()
    {
        if (proximityPromptObject == null || proximityPromptText == null) return;

        if (playerController == null || EnemyAndAmmoPoolManager.Instance == null)
        {
            proximityPromptObject.SetActive(false);
            return;
        }

        Vector3 playerPos = playerController.transform.position;
        ExitDoorController closestDoor = null;
        float closestDistance = float.MaxValue;

        foreach (ExitDoorController door in EnemyAndAmmoPoolManager.Instance.AllActiveDoors)
        {
            if (door == null || !door.gameObject.activeInHierarchy) continue;
            if (door.currentState == ExitDoorController.DoorState.Open ||
                door.currentState == ExitDoorController.DoorState.FreePassageOpen)
                continue;

            float maxDist = door.interactionDistance + DOOR_PROMPT_RANGE_EXTRA;
            float dist = Vector3.Distance(playerPos, door.transform.position);
            if (dist <= maxDist && dist < closestDistance)
            {
                closestDistance = dist;
                closestDoor = door;
            }
        }

        if (closestDoor == null)
        {
            proximityPromptObject.SetActive(false);
            return;
        }

        proximityPromptObject.SetActive(true);
        string keyLabel = playerController.interactKey.ToString();

        if (closestDoor.currentState == ExitDoorController.DoorState.SealedInactive)
        {
            proximityPromptText.text = "Puerta sellada";
            return;
        }

        int collected = playerController.GetCollectedKeysForDoor(closestDoor.doorID);
        if (closestDoor.currentState == ExitDoorController.DoorState.UnlockedBlinking)
        {
            proximityPromptText.text = $"[{keyLabel}] Abrir {closestDoor.doorDisplayName}";
        }
        else
        {
            proximityPromptText.text = $"{closestDoor.doorDisplayName} ({collected}/{closestDoor.requiredKeysForThisDoor})";
        }
    }

    private static string ResolveDoorDisplayName(int doorID)
    {
        if (EnemyAndAmmoPoolManager.Instance != null)
        {
            foreach (ExitDoorController door in EnemyAndAmmoPoolManager.Instance.AllActiveDoors)
            {
                if (door != null && door.doorID == doorID && !string.IsNullOrEmpty(door.doorDisplayName))
                {
                    return door.doorDisplayName;
                }
            }
        }
        return $"Puerta {doorID}";
    }

    #endregion
}
