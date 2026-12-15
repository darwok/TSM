using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

/// <summary>
/// Controlador de puertas intermedias entre zonas y de la puerta de salida final (Exit).
/// Implementa IInteractable, conserva una copia de la configuración inicial del Inspector para
/// restaurarse entre niveles, gestiona el contorno luminoso parpadeante al desbloquearse,
/// emite un estímulo acústico DoorInteract al abrirse y reproduce los efectos sonoros correspondientes.
/// </summary>
public class ExitDoorController : MonoBehaviour, IInteractable
{
    #region Constantes de Geometría y Animación

    private const float OUTLINE_BAR_THICKNESS = 0.06f;
    private const float OUTLINE_DEPTH_EXTRA = 0.04f;
    private const float OUTLINE_SPAN_SCALE = 1.04f;
    private const float OUTLINE_HALF_OFFSET = 0.5f;
    private const float WAVE_NORMALIZE_OFFSET = 1f;
    private const float WAVE_NORMALIZE_SCALE = 0.5f;
    private const float DOOR_OPEN_NOISE_RADIUS = 11f;

    #endregion

    #region Enumeraciones

    /// <summary>
    /// Estados operativos posibles de una puerta durante el ciclo de un nivel.
    /// </summary>
    public enum DoorState
    {
        FreePassageOpen,
        Locked,
        UnlockedBlinking,
        Open,
        SealedInactive
    }

    #endregion

    #region Variables de Configuración en Inspector

    [Header("Identificación y Tipo de Puerta")]
    [Tooltip("Identificador numérico único de la puerta.")]
    public int doorID = 0;

    [Tooltip("Nombre descriptivo mostrado en los indicadores de proximidad.")]
    public string doorDisplayName = "Puerta";

    [Tooltip("Indica si esta puerta corresponde a la salida final dedicada del mapa.")]
    public bool isFinalExitDoor = false;

    [Tooltip("Cantidad de piezas de llave requeridas para desbloquear la puerta.")]
    public int requiredKeysForThisDoor = 3;

    [Header("Conexión entre Zonas")]
    [Tooltip("Primera zona conectada por esta puerta (o zona contenedora si es la salida dedicada).")]
    public ZoneRoomNode connectedZoneA;

    [Tooltip("Segunda zona conectada por esta puerta (nulo en la puerta de salida dedicada).")]
    public ZoneRoomNode connectedZoneB;

    [Tooltip("Objeto de hoja sólida que se desactiva al abrir una puerta intermedia.")]
    public GameObject doorSolidPanel;

    [Header("Estado e Interacción")]
    [FormerlySerializedAs("estadoActual")]
    [Tooltip("Estado operativo actual de la puerta.")]
    public DoorState currentState = DoorState.Locked;

    [Tooltip("Distancia máxima en metros para interactuar con la puerta.")]
    public float interactionDistance = 2.8f;

    [Header("Contorno Luminoso Parpadeante")]
    [Tooltip("Color emisivo del contorno y de las llaves asociadas a esta puerta.")]
    public Color outlineGlowColor = new Color(1f, 0.82f, 0.28f, 1f);

    [Tooltip("Material base opcional para las barras del contorno.")]
    public Material customOutlineMaterial;

    [Tooltip("Renderers opcionales asignados manualmente como marco de contorno.")]
    public List<Renderer> customOutlineRenderers = new List<Renderer>();

    [Tooltip("Frecuencia de parpadeo del contorno al estar desbloqueada.")]
    public float outlinePulseSpeed = 1.2f;

    [Tooltip("Brillo mínimo del contorno durante el ciclo de parpadeo.")]
    public float minOutlineBrightness = 0.05f;

    [Tooltip("Brillo máximo del contorno durante el ciclo de parpadeo.")]
    public float maxOutlineBrightness = 0.85f;

    #endregion

    #region Estado Interno y Snapshot Inicial

    private bool hasSavedInitialConfig = false;
    private int initialDoorID;
    private string initialDisplayName;
    private bool initialIsFinalExitDoor;
    private int initialRequiredKeys;
    private Color initialOutlineGlowColor;

    private readonly List<Renderer> activeOutlineRenderers = new List<Renderer>();
    private Material runtimeOutlineMaterial;
    private Collider doorCollider;
    private NavMeshObstacle navObstacle;

    /// <summary>Nombre original configurado en el Inspector antes de modificaciones en ejecución.</summary>
    public string InitialDisplayName
    {
        get
        {
            CaptureInitialConfigIfNeeded();
            return initialDisplayName;
        }
    }

    /// <summary>Bandera original de salida final configurada en el Inspector.</summary>
    public bool InitialIsFinalExitDoor
    {
        get
        {
            CaptureInitialConfigIfNeeded();
            return initialIsFinalExitDoor;
        }
    }

    /// <inheritdoc />
    public float InteractionDistance => interactionDistance;

    /// <inheritdoc />
    public bool CanInteract =>
        currentState == DoorState.Locked || currentState == DoorState.UnlockedBlinking;

    #endregion

    #region Ciclo de Vida Unity

    private void OnEnable()
    {
        GameEvents.OnDoorKeyProgressChanged += HandleDoorKeyProgressChanged;
    }

    private void OnDisable()
    {
        GameEvents.OnDoorKeyProgressChanged -= HandleDoorKeyProgressChanged;
    }

    private void Awake()
    {
        CaptureInitialConfigIfNeeded();
        doorCollider = GetComponent<Collider>();
        navObstacle = GetComponent<NavMeshObstacle>();
        InitializeOutlineFrame();
    }

    private void Update()
    {
        if (currentState != DoorState.UnlockedBlinking) return;

        float wave = (Mathf.Sin(Time.time * outlinePulseSpeed * Mathf.PI) + WAVE_NORMALIZE_OFFSET) * WAVE_NORMALIZE_SCALE;
        float currentBrightness = Mathf.Lerp(minOutlineBrightness, maxOutlineBrightness, wave);
        ApplyOutlineBrightness(currentBrightness);
    }

    #endregion

    #region Gestión de Configuración y Estados

    /// <summary>
    /// Guarda una única copia de los valores configurados en el Inspector para permitir restauraciones entre niveles.
    /// </summary>
    public void CaptureInitialConfigIfNeeded()
    {
        if (hasSavedInitialConfig) return;

        initialDoorID = doorID;
        initialDisplayName = doorDisplayName;
        initialIsFinalExitDoor = isFinalExitDoor;
        initialRequiredKeys = requiredKeysForThisDoor;
        initialOutlineGlowColor = outlineGlowColor;
        hasSavedInitialConfig = true;
    }

    /// <summary>
    /// Restaura los parámetros originales configurados en el Inspector.
    /// </summary>
    public void RestoreInitialConfig()
    {
        CaptureInitialConfigIfNeeded();

        doorID = initialDoorID;
        doorDisplayName = initialDisplayName;
        isFinalExitDoor = initialIsFinalExitDoor;
        requiredKeysForThisDoor = initialRequiredKeys;
        outlineGlowColor = initialOutlineGlowColor;
    }

    /// <summary>
    /// Configura la puerta para el nivel actual como paso libre, puerta intermedia bloqueada o salida final.
    /// </summary>
    public void ConfigureForLevel(int id, string displayName, Color color, int keysNeeded, bool isFinalExit, bool startOpenFreePassage)
    {
        CaptureInitialConfigIfNeeded();

        doorID = id;
        doorDisplayName = displayName;
        outlineGlowColor = color;
        requiredKeysForThisDoor = keysNeeded;
        isFinalExitDoor = isFinalExit;

        InitializeOutlineFrame();

        if (startOpenFreePassage && !isFinalExit)
        {
            OpenIntermediatePassage(true);
        }
        else
        {
            CloseAndLockDoor();
        }
    }

    /// <summary>
    /// Cierra físicamente la puerta, reactiva colisiones y oculta el contorno luminoso.
    /// </summary>
    public void CloseAndLockDoor()
    {
        gameObject.SetActive(true);
        if (doorSolidPanel != null) doorSolidPanel.SetActive(true);
        if (doorCollider != null) doorCollider.enabled = true;
        if (navObstacle != null) navObstacle.enabled = true;

        MeshRenderer mainMesh = GetComponent<MeshRenderer>();
        if (mainMesh != null) mainMesh.enabled = true;

        currentState = DoorState.Locked;
        SetOutlineVisible(false);
        ApplyOutlineBrightness(0f);
    }

    /// <summary>
    /// Restaura la configuración original del Inspector y sella la puerta por quedar fuera de las zonas activas.
    /// </summary>
    public void SealForInactiveLevel()
    {
        RestoreInitialConfig();
        CloseAndLockDoor();
        currentState = DoorState.SealedInactive;
    }

    /// <summary>
    /// Desactiva la barrera física de una puerta intermedia para habilitar el tránsito entre zonas.
    /// </summary>
    private void OpenIntermediatePassage(bool isFreePassageFromStart)
    {
        currentState = isFreePassageFromStart ? DoorState.FreePassageOpen : DoorState.Open;
        SetOutlineVisible(false);

        if (doorSolidPanel != null && doorSolidPanel != gameObject)
        {
            doorSolidPanel.SetActive(false);
        }
        else
        {
            if (doorCollider != null) doorCollider.enabled = false;
            if (navObstacle != null) navObstacle.enabled = false;

            MeshRenderer mainMesh = GetComponent<MeshRenderer>();
            if (mainMesh != null) mainMesh.enabled = false;
        }
    }

    #endregion

    #region Interacción y Eventos

    /// <summary>
    /// Evalúa si el jugador completó las piezas de llave correspondientes para habilitar el parpadeo del contorno.
    /// </summary>
    private void HandleDoorKeyProgressChanged(int changedDoorID, int collectedCount, int requiredCount)
    {
        if (changedDoorID != doorID || !CanInteract) return;

        if (collectedCount >= requiredKeysForThisDoor && requiredKeysForThisDoor > 0)
        {
            currentState = DoorState.UnlockedBlinking;
            SetOutlineVisible(true);
            SoundList.Instance?.PlaySound(AudioNames.DOOR_UNLOCKED);
            GameEvents.RaiseStatusMessage($"Puerta desbloqueada: {doorDisplayName}");
        }
    }

    /// <inheritdoc />
    public bool TryInteract(Vector3 interactorPosition, PlayerPrototypeController player)
    {
        if (player == null) return false;
        if (Vector3.Distance(transform.position, interactorPosition) > interactionDistance) return false;

        if (currentState == DoorState.SealedInactive)
        {
            SoundList.Instance?.PlaySound(AudioNames.DOOR_LOCKED);
            GameEvents.RaiseStatusMessage("Puerta sellada");
            return true;
        }

        if (!CanInteract) return false;

        int collected = player.GetCollectedKeysForDoor(doorID);
        if (collected >= requiredKeysForThisDoor && currentState == DoorState.UnlockedBlinking)
        {
            SoundList.Instance?.PlaySound(AudioNames.DOOR_INTERACT);

            if (isFinalExitDoor)
            {
                currentState = DoorState.Open;
                SetOutlineVisible(false);
                if (EnemyAndAmmoPoolManager.Instance != null)
                {
                    EnemyAndAmmoPoolManager.Instance.CompleteCurrentLevelOrVictory();
                }
            }
            else
            {
                OpenIntermediatePassage(false);
                EmitDoorOpenStimulus();
                GameEvents.RaiseStatusMessage($"Puerta abierta: {doorDisplayName}");
            }
            return true;
        }

        SoundList.Instance?.PlaySound(AudioNames.DOOR_LOCKED);
        GameEvents.RaiseStatusMessage($"{doorDisplayName}: faltan llaves ({collected}/{requiredKeysForThisDoor})");
        return false;
    }

    private void EmitDoorOpenStimulus()
    {
        SensoryStimulus stimulus = new SensoryStimulus(transform.position, StimulusType.DoorInteract, DOOR_OPEN_NOISE_RADIUS);
        Collider[] hits = Physics.OverlapSphere(transform.position, DOOR_OPEN_NOISE_RADIUS);

        for (int i = 0; i < hits.Length; i++)
        {
            ISensoryListener listener = hits[i].GetComponent<ISensoryListener>();
            if (listener != null && hits[i].gameObject.activeInHierarchy)
            {
                listener.OnStimulusDetected(stimulus);
            }
        }
    }

    #endregion

    #region Contorno Visual

    /// <summary>
    /// Inicializa el material y las barras visuales del contorno perimetral de la puerta.
    /// </summary>
    private void InitializeOutlineFrame()
    {
        if (runtimeOutlineMaterial == null)
        {
            runtimeOutlineMaterial = MaterialUtility.CreateRuntimeMaterial(customOutlineMaterial);
            MaterialUtility.ApplyColor(runtimeOutlineMaterial, Color.black);
        }

        if (activeOutlineRenderers.Count > 0) return;

        if (customOutlineRenderers != null && customOutlineRenderers.Count > 0)
        {
            foreach (Renderer renderer in customOutlineRenderers)
            {
                if (renderer != null)
                {
                    renderer.material = runtimeOutlineMaterial;
                    activeOutlineRenderers.Add(renderer);
                }
            }
        }
        else
        {
            float depthScale = 1f + OUTLINE_DEPTH_EXTRA;
            CreateOutlineBar("Outline_Top", new Vector3(0f, OUTLINE_HALF_OFFSET, 0f), new Vector3(OUTLINE_SPAN_SCALE, OUTLINE_BAR_THICKNESS, depthScale));
            CreateOutlineBar("Outline_Bottom", new Vector3(0f, -OUTLINE_HALF_OFFSET, 0f), new Vector3(OUTLINE_SPAN_SCALE, OUTLINE_BAR_THICKNESS, depthScale));
            CreateOutlineBar("Outline_Left", new Vector3(-OUTLINE_HALF_OFFSET, 0f, 0f), new Vector3(OUTLINE_BAR_THICKNESS, OUTLINE_SPAN_SCALE, depthScale));
            CreateOutlineBar("Outline_Right", new Vector3(OUTLINE_HALF_OFFSET, 0f, 0f), new Vector3(OUTLINE_BAR_THICKNESS, OUTLINE_SPAN_SCALE, depthScale));
        }

        SetOutlineVisible(false);
    }

    /// <summary>
    /// Instancia una barra primitiva temporal sin colisionador para conformar el contorno luminoso.
    /// </summary>
    private void CreateOutlineBar(string barName, Vector3 localPosition, Vector3 localScale)
    {
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = barName;
        bar.transform.SetParent(transform, false);
        bar.transform.localPosition = localPosition;
        bar.transform.localScale = localScale;

        Collider barCollider = bar.GetComponent<Collider>();
        if (barCollider != null) Destroy(barCollider);

        Renderer barRenderer = bar.GetComponent<Renderer>();
        if (barRenderer != null)
        {
            barRenderer.material = runtimeOutlineMaterial;
            barRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            barRenderer.receiveShadows = false;
            activeOutlineRenderers.Add(barRenderer);
        }
    }

    private void SetOutlineVisible(bool visible)
    {
        foreach (Renderer renderer in activeOutlineRenderers)
        {
            if (renderer != null) renderer.enabled = visible;
        }
    }

    private void ApplyOutlineBrightness(float brightness)
    {
        Color currentColor = Color.Lerp(Color.black, outlineGlowColor, brightness);
        MaterialUtility.ApplyColor(runtimeOutlineMaterial, currentColor);
    }

    #endregion
}
