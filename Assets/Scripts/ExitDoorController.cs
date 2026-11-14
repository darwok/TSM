using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Controlador universal de Puerta (sirve tanto para puertas intermedias que conectan dos zonas
/// como para la Puerta de Salida Final "Exit").
/// Soporta paso libre (sin llave), bloqueo por 3 piezas de llave específicas de esa puerta con
/// contorno parpadeante lento al desbloquearse, y personalización completa en el Inspector.
/// </summary>
public class ExitDoorController : MonoBehaviour
{
    private const float OUTLINE_BAR_THICKNESS = 0.06f;
    private const float OUTLINE_DEPTH_EXTRA = 0.04f;

    public enum EstadoPuerta
    {
        PasoLibreAbierta,
        Bloqueada,
        DesbloqueadaParpadeando,
        Abierta
    }

    [Header("Identificación y Tipo de Puerta")]
    [Tooltip("ID único de esta puerta (ej. 10 para Puerta Zona 2, 99 para Salida Final).")]
    public int doorID = 0;
    [Tooltip("Nombre que mostrará en los popups y llaves asociadas (ej. Puerta Galería o Exit).")]
    public string doorDisplayName = "Exit";
    [Tooltip("Marca esta casilla si esta es la Puerta de Salida Final que te hace ganar/pasar al siguiente nivel.")]
    public bool isFinalExitDoor = true;
    [Tooltip("Cantidad de piezas de llave de esta puerta necesarias para desbloquearla (por defecto 3).")]
    public int requiredKeysForThisDoor = 3;

    [Header("Conexión entre Zonas (Para Puertas Intermedias)")]
    [Tooltip("Primera zona que conecta esta puerta.")]
    public ZoneRoomNode connectedZoneA;
    [Tooltip("Segunda zona que conecta esta puerta.")]
    public ZoneRoomNode connectedZoneB;
    [Tooltip("Objeto visual/collider de la hoja de la puerta que se apaga al abrir una puerta intermedia (si se deja vacío, usa este mismo objeto).")]
    public GameObject doorSolidPanel;

    [Header("Estado e Interacción")]
    [Tooltip("Estado actual de la puerta.")]
    public EstadoPuerta estadoActual = EstadoPuerta.Bloqueada;
    [Tooltip("Distancia máxima en metros a la que el jugador puede abrir la puerta con la tecla E.")]
    public float interactionDistance = 2.8f;

    [Header("Contorno Parpadeante (Personalizable en Inspector)")]
    [Tooltip("Color del contorno de esta puerta y de las 3 piezas de llave que la abren.")]
    public Color outlineGlowColor = new Color(1f, 0.82f, 0.28f, 1f);
    [Tooltip("Material opcional para las barras del contorno (si se deja vacío, crea uno Unlit).")]
    public Material customOutlineMaterial;
    [Tooltip("Barras del contorno asignadas manualmente en el Inspector (si se deja vacío, genera las 4 barras automáticamente).")]
    public List<Renderer> customOutlineRenderers = new List<Renderer>();
    [Tooltip("Velocidad del parpadeo lento del contorno cuando ya tienes sus 3 piezas de llave.")]
    public float outlinePulseSpeed = 1.2f;
    [Tooltip("Intensidad mínima del contorno durante el parpadeo.")]
    public float minOutlineBrightness = 0.05f;
    [Tooltip("Intensidad máxima del contorno durante el parpadeo.")]
    public float maxOutlineBrightness = 0.85f;

    private readonly List<Renderer> activeOutlineRenderers = new List<Renderer>();
    private Material runtimeOutlineMaterial;
    private Collider doorCollider;
    private NavMeshObstacle navObstacle;

    void OnEnable()
    {
        PlayerPrototypeController.OnSpecificDoorKeyChanged += HandleSpecificDoorKeyChanged;
    }

    void OnDisable()
    {
        PlayerPrototypeController.OnSpecificDoorKeyChanged -= HandleSpecificDoorKeyChanged;
    }

    void Awake()
    {
        doorCollider = GetComponent<Collider>();
        navObstacle = GetComponent<NavMeshObstacle>();
        InicializarMarcoDeContorno();
    }

    void Update()
    {
        if (estadoActual != EstadoPuerta.DesbloqueadaParpadeando) return;

        float wave = (Mathf.Sin(Time.time * outlinePulseSpeed * Mathf.PI) + 1f) * 0.5f;
        float currentBrightness = Mathf.Lerp(minOutlineBrightness, maxOutlineBrightness, wave);
        AplicarBrilloAlContorno(currentBrightness);
    }

    /// <summary>
    /// Configura esta puerta al inicio del nivel como paso libre (abierta desde el principio)
    /// o como puerta cerrada que requiere 3 piezas de llave de su color.
    /// </summary>
    public void ConfigurarPuertaParaNivel(int id, string displayName, Color color, int keysNeeded, bool isFinalExit, bool startOpenFreePassage)
    {
        doorID = id;
        doorDisplayName = displayName;
        outlineGlowColor = color;
        requiredKeysForThisDoor = keysNeeded;
        isFinalExitDoor = isFinalExit;

        InicializarMarcoDeContorno();

        if (startOpenFreePassage && !isFinalExit)
        {
            AbrirPasoFisicoDePuertaIntermedia(true);
        }
        else
        {
            RestaurarPuertaCerrada();
        }
    }

    /// <summary>
    /// Cierra físicamente la puerta y apaga su contorno hasta que el jugador junte sus 3 piezas de llave.
    /// </summary>
    public void RestaurarPuertaCerrada()
    {
        gameObject.SetActive(true);
        if (doorSolidPanel != null) doorSolidPanel.SetActive(true);
        if (doorCollider != null) doorCollider.enabled = true;
        if (navObstacle != null) navObstacle.enabled = true;

        MeshRenderer mainMesh = GetComponent<MeshRenderer>();
        if (mainMesh != null) mainMesh.enabled = true;

        estadoActual = EstadoPuerta.Bloqueada;
        SetOutlineVisible(false);
        AplicarBrilloAlContorno(0f);
    }

    /// <summary>
    /// Abre físicamente una puerta intermedia para permitir el paso entre dos zonas conectadas.
    /// </summary>
    void AbrirPasoFisicoDePuertaIntermedia(bool isFreePassageFromStart)
    {
        estadoActual = isFreePassageFromStart ? EstadoPuerta.PasoLibreAbierta : EstadoPuerta.Abierta;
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

    /// <summary>
    /// Escucha cuando el jugador recoge una pieza de llave; si completa las 3 de esta puerta, enciende el contorno parpadeante.
    /// </summary>
    private void HandleSpecificDoorKeyChanged(int changedDoorID, int collectedCount, int requiredCount)
    {
        if (changedDoorID != doorID) return;
        if (estadoActual == EstadoPuerta.Abierta || estadoActual == EstadoPuerta.PasoLibreAbierta) return;

        if (collectedCount >= requiredKeysForThisDoor && requiredKeysForThisDoor > 0)
        {
            estadoActual = EstadoPuerta.DesbloqueadaParpadeando;
            SetOutlineVisible(true);
            Debug.Log($"¡Reuniste las {requiredKeysForThisDoor} piezas de [{doorDisplayName}]! Su contorno ya está parpadeando.");
        }
    }

    /// <summary>
    /// Intenta abrir esta puerta cuando el jugador está cerca y presiona la tecla de interacción (E).
    /// </summary>
    public bool TryInteract(Vector3 playerPosition, PlayerPrototypeController player)
    {
        if (estadoActual == EstadoPuerta.Abierta || estadoActual == EstadoPuerta.PasoLibreAbierta)
            return false;

        float distance = Vector3.Distance(transform.position, playerPosition);
        if (distance > interactionDistance) return false;

        int collected = player.GetCollectedKeysForDoor(doorID);

        if (collected >= requiredKeysForThisDoor && estadoActual == EstadoPuerta.DesbloqueadaParpadeando)
        {
            if (isFinalExitDoor)
            {
                estadoActual = EstadoPuerta.Abierta;
                SetOutlineVisible(false);
                if (EnemyAndAmmoPoolManager.Instance != null)
                {
                    EnemyAndAmmoPoolManager.Instance.CompleteCurrentLevelOrVictory();
                }
            }
            else
            {
                AbrirPasoFisicoDePuertaIntermedia(false);
                Debug.Log($"¡Abriste [{doorDisplayName}]! El paso hacia la siguiente zona está despejado.");
            }
            return true;
        }
        else
        {
            Debug.Log($"[{doorDisplayName}] cerrada. Piezas recolectadas: {collected}/{requiredKeysForThisDoor}.");
            return false;
        }
    }

    /// <summary>
    /// Usa las barras asignadas en el Inspector o genera automáticamente las 4 barras del contorno si la lista está vacía.
    /// </summary>
    void InicializarMarcoDeContorno()
    {
        if (runtimeOutlineMaterial == null)
        {
            if (customOutlineMaterial != null)
            {
                runtimeOutlineMaterial = new Material(customOutlineMaterial);
            }
            else
            {
                Shader unlitShader = Shader.Find("Unlit/Color")
                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Standard");
                runtimeOutlineMaterial = new Material(unlitShader);
            }
            runtimeOutlineMaterial.color = Color.black;
        }

        if (activeOutlineRenderers.Count > 0) return;

        // Si el usuario asignó sus propias barras en el Inspector, las usamos directamente
        if (customOutlineRenderers != null && customOutlineRenderers.Count > 0)
        {
            foreach (Renderer r in customOutlineRenderers)
            {
                if (r != null)
                {
                    r.material = runtimeOutlineMaterial;
                    activeOutlineRenderers.Add(r);
                }
            }
        }
        else
        {
            CrearBarraDeContorno("Outline_Top", new Vector3(0f, 0.5f, 0f), new Vector3(1.04f, OUTLINE_BAR_THICKNESS, 1f + OUTLINE_DEPTH_EXTRA));
            CrearBarraDeContorno("Outline_Bottom", new Vector3(0f, -0.5f, 0f), new Vector3(1.04f, OUTLINE_BAR_THICKNESS, 1f + OUTLINE_DEPTH_EXTRA));
            CrearBarraDeContorno("Outline_Left", new Vector3(-0.5f, 0f, 0f), new Vector3(OUTLINE_BAR_THICKNESS, 1.04f, 1f + OUTLINE_DEPTH_EXTRA));
            CrearBarraDeContorno("Outline_Right", new Vector3(0.5f, 0f, 0f), new Vector3(OUTLINE_BAR_THICKNESS, 1.04f, 1f + OUTLINE_DEPTH_EXTRA));
        }

        SetOutlineVisible(false);
    }

    void CrearBarraDeContorno(string barName, Vector3 localPos, Vector3 localScale)
    {
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = barName;
        bar.transform.SetParent(transform, false);
        bar.transform.localPosition = localPos;
        bar.transform.localScale = localScale;

        Collider col = bar.GetComponent<Collider>();
        if (col != null) Destroy(col);

        Renderer rend = bar.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.material = runtimeOutlineMaterial;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
            activeOutlineRenderers.Add(rend);
        }
    }

    void SetOutlineVisible(bool visible)
    {
        foreach (Renderer rend in activeOutlineRenderers)
        {
            if (rend != null) rend.enabled = visible;
        }
    }

    void AplicarBrilloAlContorno(float brightness)
    {
        if (runtimeOutlineMaterial == null) return;

        Color currentColor = Color.Lerp(Color.black, outlineGlowColor, brightness);
        runtimeOutlineMaterial.color = currentColor;
        if (runtimeOutlineMaterial.HasProperty("_BaseColor"))
        {
            runtimeOutlineMaterial.SetColor("_BaseColor", currentColor);
        }
    }
}