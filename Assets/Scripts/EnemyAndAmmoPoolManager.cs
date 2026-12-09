using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Gestor principal para la Entrega 4 (Beta):
/// 1) Soporta progresión de niveles escalando de 1 Zona hasta un máximo de maxZonesCap (5 o 6 Zonas)
///    y escalando dificultad (enemigos y velocidad) en niveles superiores.
/// 2) Al iniciar cada nivel, restaura TODAS las puertas a su configuración original del Inspector
///    (ID, nombre, color, isFinalExitDoor) antes de generar el nuevo nivel.
/// 3) Construye las conexiones únicamente usando ConnectedZoneA / ConnectedZoneB (sin depender de números ni orden de IDs),
///    convierte una puerta fronteriza de las zonas activas en Exit cuando la zona de la Exit dedicada no participa,
///    y nunca asigna la Exit dedicada si su zona no forma parte de las zonas activas del nivel.
/// </summary>
public class EnemyAndAmmoPoolManager : MonoBehaviour
{
    private const int MAX_NAVMESH_SEARCH_ATTEMPTS = 60;
    private const float NAVMESH_SAMPLE_RADIUS = 5f;
    private const float AMMO_GROUND_OFFSET_Y = 0.25f;
    private const float KEY_PIECE_GROUND_OFFSET_Y = 0.35f;

    public static EnemyAndAmmoPoolManager Instance { get; private set; }

    public static event Action<int, int> OnEnemyProgressChanged;
    public static event Action<int, int> OnLevelAndZonesChanged; // (currentLevel, activeZonesCount)
    public static event Action<bool> OnGameEnded;

    [Header("Referencias Principales (Personalizables en Inspector)")]
    public Transform playerTransform;
    public EnemyBlindAI enemyPrefab;
    public GameObject ammoPrefab;
    [Tooltip("Prefab para las piezas de llave (si lo dejas vacío, crea una esfera automáticamente).")]
    public GameObject keyPiecePrefab;
    [Tooltip("Material base opcional para las piezas de llave.")]
    public Material customKeyPieceMaterial;
    [Tooltip("Puerta de salida final dedicada (ej. ID-9 en Zona 6). Cuando su zona no esté activa en un nivel bajo, otra puerta fronteriza se convertirá temporalmente en Exit.")]
    public ExitDoorController exitDoor;

    [Header("Personalización de Ondas de Ruido (Inspector)")]
    [Tooltip("Prefab opcional para la onda de paso del enemigo (si se deja vacío, crea un disco plano automáticamente).")]
    public GameObject noiseRipplePrefab;
    [Tooltip("Material opcional para la onda de paso (puedes ponerle tu propia textura de aro).")]
    public Material noiseRippleMaterial;
    [Tooltip("Textura opcional para las ondas de los enemigos.")]
    public Texture noiseRippleTexture;
    [Tooltip("Color de las ondas cuando el enemigo patrulla (Azul Cyan por defecto).")]
    public Color patrolRippleCyanColor = new Color(0f, 0.92f, 1f, 1f);
    [Tooltip("Color de las ondas cuando el enemigo te persigue.")]
    public Color chaseRippleAlertColor = new Color(1f, 0.22f, 0.35f, 1f);
    public int maxNoiseRipplesInPool = 20;
    public float rippleDuration = 0.55f;
    public float rippleMaxScale = 2.2f;

    [Header("Sistema Multi-Zona y Progresión de Niveles (1 a 6 Zonas)")]
    [Tooltip("Lista de zonas (ZoneRoomNode) de tu mapa en la escena.")]
    public List<ZoneRoomNode> mapZones = new List<ZoneRoomNode>();
    [Tooltip("Lista de todas las puertas (intermedias y de salida) que conectan tus zonas.")]
    public List<ExitDoorController> allMapDoors = new List<ExitDoorController>();
    [Tooltip("Nivel actual (Nivel 1 = 1 zona, Nivel 2 = 2 zonas ... hasta maxZonesCap).")]
    public int currentLevel = 1;
    [Tooltip("Máximo de zonas activas simultáneas (ej. 5 si omites Zona 5, o 6 con mapa completo).")]
    public int maxZonesCap = 6;
    [Tooltip("Si está activo, al abrir la puerta de salida final pasas al siguiente nivel con más zonas y dificultad.")]
    public bool endlessLevelProgression = true;
    [Tooltip("Probabilidad (0 a 1) de que dos zonas conectadas estén abiertas libremente sin pedir llave.")]
    [Range(0f, 0.65f)]
    public float freeOpenConnectionChance = 0.3f;
    [Tooltip("Piezas de llave necesarias por cada puerta cerrada.")]
    public int totalKeyPiecesRequired = 3;

    [Header("Separación de Llaves (Anti-Amontonamiento)")]
    [Tooltip("Distancia mínima deseada en metros entre dos piezas de llave para que queden bien esparcidas.")]
    public float minSeparationBetweenKeys = 7.5f;
    [Tooltip("Distancia mínima en metros entre una pieza de llave y el punto donde inicia el jugador.")]
    public float minKeyDistanceFromPlayer = 3.5f;

    [Header("Colores Distintivos por Puerta / Llave")]
    public Color[] doorKeyPalette = new Color[]
    {
        new Color(0f, 0.92f, 1f, 1f),      // Cyan
        new Color(0.95f, 0.3f, 0.85f, 1f), // Magenta
        new Color(0.25f, 0.95f, 0.45f, 1f),// Verde Esmeralda
        new Color(1f, 0.55f, 0.15f, 1f),   // Ámbar / Naranja
        new Color(0.55f, 0.4f, 1f, 1f),    // Violeta
        new Color(1f, 0.85f, 0.2f, 1f)     // Dorado (Salida Final)
    };

    [Header("Configuración y Escalado de Oleadas de Enemigos")]
    [Tooltip("Enemigos máximos base en el Nivel 1.")]
    public int baseMaxEnemies = 6;
    [Tooltip("Enemigos extra que se suman al tope máximo por cada nivel superado.")]
    public int extraEnemiesPerLevel = 3;
    public int maxTotalEnemies = 12;
    public int initialEnemies = 3;
    public int enemiesPerWave = 3;
    public float timeBetweenWaves = 10f;
    public bool useWaveTimer = true;

    [Header("Distancias de Spawn (Enemigos y Munición)")]
    public float minSpawnDistanceFromPlayer = 8.5f;
    public float maxSpawnDistanceFromPlayer = 22f;
    public Transform[] spawnZoneCenters;

    [Header("Pool de Munición (Cajas de Balas)")]
    public int maxAmmoPickupsInPool = 8;
    public int initialAmmoPickups = 4;
    public float ammoRespawnDelay = 12f;

    // --- Listas internas del Object Pool ---
    private readonly List<EnemyBlindAI> enemyPool = new List<EnemyBlindAI>();
    private readonly List<GameObject> ammoPool = new List<GameObject>();
    private readonly List<GameObject> keyPiecePool = new List<GameObject>();
    private readonly List<NoiseRippleEffect> ripplePool = new List<NoiseRippleEffect>();
    private readonly List<ZoneRoomNode> activeZonesThisLevel = new List<ZoneRoomNode>();

    private ExitDoorController dedicatedExitDoor;
    private PlayerPrototypeController cachedPlayerController;

    private int totalEnemiesSpawnedSoFar = 0;
    private int totalEnemiesDefeated = 0;
    private float waveTimer = 0f;
    private bool isGameEnded = false;
    private float currentEnemySpeedMultiplier = 1f;

    public IReadOnlyList<GameObject> ActiveAmmoPickups => ammoPool;
    public IReadOnlyList<GameObject> ActiveKeyPieces => keyPiecePool;
    public IReadOnlyList<ExitDoorController> AllActiveDoors => allMapDoors;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        Time.timeScale = 1f;

        ResolverReferenciaJugador();
        RecopilarZonasYPuertasDeLaEscena();
        ImprimirMapaDeConexionesAlInicio();
        InicializarPoolsBase();
        IniciarNivel(currentLevel);
    }

    void Update()
    {
        if (isGameEnded || !useWaveTimer || totalEnemiesSpawnedSoFar >= maxTotalEnemies) return;

        waveTimer += Time.deltaTime;
        if (waveTimer >= timeBetweenWaves)
        {
            TriggerNextWave();
        }
    }

    void ResolverReferenciaJugador()
    {
        if (playerTransform != null)
        {
            cachedPlayerController = playerTransform.GetComponent<PlayerPrototypeController>()
                ?? playerTransform.GetComponentInParent<PlayerPrototypeController>()
                ?? playerTransform.GetComponentInChildren<PlayerPrototypeController>();
        }

        if (cachedPlayerController == null)
        {
            cachedPlayerController = FindFirstObjectByType<PlayerPrototypeController>();
        }

        if (cachedPlayerController != null)
        {
            playerTransform = cachedPlayerController.transform;
        }
        else if (playerTransform == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null) playerTransform = playerObj.transform;
        }
    }

    /// <summary>
    /// Recopila zonas y puertas (fusionando también las listas connectedDoors de cada zona),
    /// guarda el snapshot inicial del Inspector en cada puerta e identifica la puerta Exit dedicada.
    /// </summary>
    void RecopilarZonasYPuertasDeLaEscena()
    {
        mapZones.RemoveAll(z => z == null);
        allMapDoors.RemoveAll(d => d == null);

        if (mapZones.Count == 0)
        {
            ZoneRoomNode[] foundZones = FindObjectsByType<ZoneRoomNode>(FindObjectsSortMode.None);
            mapZones.AddRange(foundZones);
            mapZones.Sort((a, b) => a.zoneIndex.CompareTo(b.zoneIndex));
        }

        if (allMapDoors.Count == 0)
        {
            ExitDoorController[] foundDoors = FindObjectsByType<ExitDoorController>(FindObjectsSortMode.None);
            allMapDoors.AddRange(foundDoors);
        }

        foreach (ZoneRoomNode z in mapZones)
        {
            if (z == null || z.connectedDoors == null) continue;
            foreach (ExitDoorController d in z.connectedDoors)
            {
                if (d != null && !allMapDoors.Contains(d))
                {
                    allMapDoors.Add(d);
                }
            }
        }

        if (exitDoor != null && !allMapDoors.Contains(exitDoor))
        {
            allMapDoors.Add(exitDoor);
        }

        foreach (ExitDoorController d in allMapDoors)
        {
            if (d != null) d.GuardarConfiguracionInicialSiFalta();
        }

        dedicatedExitDoor = exitDoor;
        if (dedicatedExitDoor == null && allMapDoors.Count > 0)
        {
            foreach (ExitDoorController d in allMapDoors)
            {
                if (d != null && d.InitialIsFinalExitDoor && (d.connectedZoneA == null || d.connectedZoneB == null))
                {
                    dedicatedExitDoor = d;
                    break;
                }
            }

            if (dedicatedExitDoor == null)
            {
                foreach (ExitDoorController d in allMapDoors)
                {
                    if (d != null && (d.name.ToLower().Contains("exit") || d.InitialDisplayName.ToLower().Contains("exit")))
                    {
                        dedicatedExitDoor = d;
                        break;
                    }
                }
            }
        }

        if (mapZones.Count >= 2)
        {
            foreach (ExitDoorController door in allMapDoors)
            {
                if (door == null || door == dedicatedExitDoor) continue;

                if (door.connectedZoneA == null || door.connectedZoneB == null)
                {
                    IntentarAutoConectarPuertaIntermedia(door);
                }
            }
        }
    }

    /// <summary>
    /// Imprime una tabla clara del grafo de puertas leído del Inspector para detectar al instante
    /// cualquier referencia cruzada en ConnectedZoneA / ConnectedZoneB.
    /// </summary>
    void ImprimirMapaDeConexionesAlInicio()
    {
        Debug.Log($"[Grafo del Mapa] Zonas registradas: {mapZones.Count} | Puertas registradas: {allMapDoors.Count} | Exit dedicada: {(dedicatedExitDoor != null ? dedicatedExitDoor.name : "Ninguna")}");
        foreach (ExitDoorController d in allMapDoors)
        {
            if (d == null) continue;
            string zA = d.connectedZoneA != null ? d.connectedZoneA.zoneDisplayName : "NULL";
            string zB = d.connectedZoneB != null ? d.connectedZoneB.zoneDisplayName : "NULL";
            bool isDed = (d == dedicatedExitDoor);
            Debug.Log($"  [Puerta] '{d.name}' (ID={d.doorID}, Nombre='{d.doorDisplayName}') | A={zA} <-> B={zB} | ExitDedicada={isDed}");

            if (!isDed && d.connectedZoneA != null && d.connectedZoneB != null && d.connectedZoneA == d.connectedZoneB)
            {
                Debug.LogError($"[Grafo ERROR] La puerta '{d.name}' tiene la misma zona ({zA}) en ConnectedZoneA y ConnectedZoneB.");
            }
        }
    }

    void IntentarAutoConectarPuertaIntermedia(ExitDoorController door)
    {
        List<ZoneRoomNode> referencingZones = new List<ZoneRoomNode>();
        foreach (ZoneRoomNode z in mapZones)
        {
            if (z != null && z.connectedDoors != null && z.connectedDoors.Contains(door))
            {
                referencingZones.Add(z);
            }
        }

        if (referencingZones.Count >= 2)
        {
            door.connectedZoneA = referencingZones[0];
            door.connectedZoneB = referencingZones[1];
            return;
        }

        List<ZoneRoomNode> sortedByDist = new List<ZoneRoomNode>(mapZones);
        sortedByDist.RemoveAll(z => z == null);
        sortedByDist.Sort((a, b) =>
            Vector3.SqrMagnitude(a.transform.position - door.transform.position)
                .CompareTo(Vector3.SqrMagnitude(b.transform.position - door.transform.position)));

        if (sortedByDist.Count >= 2)
        {
            if (door.connectedZoneA == null) door.connectedZoneA = sortedByDist[0];
            if (door.connectedZoneB == null)
            {
                door.connectedZoneB = (sortedByDist[1] != door.connectedZoneA) ? sortedByDist[1] : sortedByDist[0];
            }
            Debug.LogWarning($"[PoolManager] La puerta '{door.name}' no tenía ConnectedZoneA/B asignadas; se auto-conectó entre {door.connectedZoneA.zoneDisplayName} y {door.connectedZoneB.zoneDisplayName}.");
        }
    }

    ZoneRoomNode ObtenerZonaDuenaDePuerta(ExitDoorController door)
    {
        if (door == null || mapZones.Count == 0) return null;

        if (door.connectedZoneA != null && mapZones.Contains(door.connectedZoneA))
            return door.connectedZoneA;
        if (door.connectedZoneB != null && mapZones.Contains(door.connectedZoneB))
            return door.connectedZoneB;

        foreach (ZoneRoomNode z in mapZones)
        {
            if (z != null && z.connectedDoors != null && z.connectedDoors.Contains(door))
                return z;
        }

        ZoneRoomNode nearest = null;
        float bestSqrDist = float.MaxValue;
        foreach (ZoneRoomNode z in mapZones)
        {
            if (z == null) continue;
            float sqrDist = Vector3.SqrMagnitude(z.transform.position - door.transform.position);
            if (sqrDist < bestSqrDist)
            {
                bestSqrDist = sqrDist;
                nearest = z;
            }
        }
        return nearest;
    }

    void InicializarPoolsBase()
    {
        int poolEnemyCapacity = baseMaxEnemies + (extraEnemiesPerLevel * 10);
        if (enemyPrefab != null)
        {
            for (int i = 0; i < poolEnemyCapacity; i++)
            {
                EnemyBlindAI newEnemy = Instantiate(enemyPrefab, transform);
                newEnemy.gameObject.SetActive(false);
                enemyPool.Add(newEnemy);
            }
        }

        if (ammoPrefab != null)
        {
            for (int i = 0; i < maxAmmoPickupsInPool; i++)
            {
                GameObject newAmmo = Instantiate(ammoPrefab, transform);
                newAmmo.SetActive(false);
                ammoPool.Add(newAmmo);
            }
        }

        int maxKeysCapacity = Mathf.Max(24, (maxZonesCap + 2) * totalKeyPiecesRequired);
        for (int i = 0; i < maxKeysCapacity; i++)
        {
            GameObject keyObj = (keyPiecePrefab != null)
                ? Instantiate(keyPiecePrefab, transform)
                : CrearPiezaDeLlavePrimitiva(i + 1);

            if (keyObj.GetComponent<KeyPieceItem>() == null)
            {
                keyObj.AddComponent<KeyPieceItem>();
            }
            keyObj.SetActive(false);
            keyPiecePool.Add(keyObj);
        }

        for (int i = 0; i < maxNoiseRipplesInPool; i++)
        {
            NoiseRippleEffect ripple = NoiseRippleEffect.CreateRippleInstance(
                transform,
                noiseRipplePrefab,
                noiseRippleMaterial,
                noiseRippleTexture,
                patrolRippleCyanColor,
                chaseRippleAlertColor);

            ripple.gameObject.SetActive(false);
            ripplePool.Add(ripple);
        }
    }

    GameObject CrearPiezaDeLlavePrimitiva(int index)
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = $"KeyPiece_Pooled_{index}";
        sphere.transform.SetParent(transform);
        sphere.transform.localScale = new Vector3(0.45f, 0.45f, 0.45f);
        sphere.tag = "KeyPiece";
        return sphere;
    }

    public void IniciarNivel(int levelNumber)
    {
        currentLevel = Mathf.Max(1, levelNumber);
        isGameEnded = false;
        waveTimer = 0f;
        totalEnemiesSpawnedSoFar = 0;
        totalEnemiesDefeated = 0;

        foreach (EnemyBlindAI e in enemyPool) if (e != null) e.gameObject.SetActive(false);
        foreach (GameObject a in ammoPool) if (a != null) a.SetActive(false);
        foreach (GameObject k in keyPiecePool) if (k != null) k.SetActive(false);

        maxTotalEnemies = Mathf.Min(enemyPool.Count > 0 ? enemyPool.Count : 30, baseMaxEnemies + (currentLevel - 1) * extraEnemiesPerLevel);
        initialEnemies = Mathf.Min(maxTotalEnemies, 2 + (currentLevel / 2));
        enemiesPerWave = Mathf.Min(maxTotalEnemies, 2 + (currentLevel / 2));
        currentEnemySpeedMultiplier = (currentLevel > maxZonesCap)
            ? 1f + ((currentLevel - maxZonesCap) * 0.06f)
            : 1f;

        int targetZonesCount = Mathf.Clamp(currentLevel, 1, Mathf.Min(maxZonesCap, Mathf.Max(1, mapZones.Count)));

        if (mapZones.Count > 0)
        {
            GenerarGrafoDeZonasYLlavesSinBloqueos(targetZonesCount);
        }
        else
        {
            ConfigurarNivelSimpleEnUnaZona();
        }

        SpawnearGrupoDeEnemigos(Mathf.Min(initialEnemies, maxTotalEnemies));

        int firstAmmoCount = Mathf.Min(initialAmmoPickups, maxAmmoPickupsInPool);
        for (int i = 0; i < firstAmmoCount; i++)
        {
            SpawnearMunicionDesdePool();
        }

        OnEnemyProgressChanged?.Invoke(totalEnemiesDefeated, maxTotalEnemies);
        OnLevelAndZonesChanged?.Invoke(currentLevel, activeZonesThisLevel.Count > 0 ? activeZonesThisLevel.Count : targetZonesCount);
    }

    void GenerarGrafoDeZonasYLlavesSinBloqueos(int targetZonesCount)
    {
        activeZonesThisLevel.Clear();
        List<Vector3> usedKeyPositions = new List<Vector3>();
        HashSet<ExitDoorController> usedTreeDoors = new HashSet<ExitDoorController>();

        // 0. Restaurar TODAS las puertas a sus valores originales del Inspector y sellarlas antes de armar el nuevo nivel
        foreach (ExitDoorController d in allMapDoors)
        {
            if (d == null) continue;
            d.SellarPuertaFueraDeNivel();
        }

        // 1. Elegir zona inicial al azar entre TODAS las zonas del mapa
        ZoneRoomNode startZone = mapZones[UnityEngine.Random.Range(0, mapZones.Count)];
        activeZonesThisLevel.Add(startZone);

        Vector3 spawnPos = startZone.GetPlayerSpawnPosition();
        if (cachedPlayerController != null)
        {
            cachedPlayerController.PrepararJugadorParaNuevoNivel(spawnPos, totalKeyPiecesRequired);
        }
        else if (playerTransform != null)
        {
            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            playerTransform.position = spawnPos;
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
        }

        // 2. Expandir exactamente hasta targetZonesCount zonas conectadas únicamente por puertas válidas
        int nextDoorID = 10;
        int colorIndex = 0;
        int lockedIntermediateDoorsCount = 0;

        while (activeZonesThisLevel.Count < targetZonesCount)
        {
            List<(ZoneRoomNode fromZone, ZoneRoomNode toZone, ExitDoorController door)> candidateEdges =
                new List<(ZoneRoomNode, ZoneRoomNode, ExitDoorController)>();

            foreach (ExitDoorController door in allMapDoors)
            {
                if (door == null || door == dedicatedExitDoor) continue;
                if (door.connectedZoneA == null || door.connectedZoneB == null) continue;
                if (!mapZones.Contains(door.connectedZoneA) || !mapZones.Contains(door.connectedZoneB)) continue;

                bool aVisited = activeZonesThisLevel.Contains(door.connectedZoneA);
                bool bVisited = activeZonesThisLevel.Contains(door.connectedZoneB);

                if (aVisited && !bVisited)
                {
                    candidateEdges.Add((door.connectedZoneA, door.connectedZoneB, door));
                }
                else if (bVisited && !aVisited)
                {
                    candidateEdges.Add((door.connectedZoneB, door.connectedZoneA, door));
                }
            }

            if (candidateEdges.Count == 0)
            {
                Debug.LogWarning($"[PoolManager] No hay más puertas intermedias conectadas para expandir desde {activeZonesThisLevel.Count} zonas hacia {targetZonesCount}.");
                break;
            }

            var chosenEdge = candidateEdges[UnityEngine.Random.Range(0, candidateEdges.Count)];
            ZoneRoomNode fromZone = chosenEdge.fromZone;
            ZoneRoomNode newZone = chosenEdge.toZone;
            ExitDoorController connectingDoor = chosenEdge.door;
            usedTreeDoors.Add(connectingDoor);

            bool isLastTreeStep = (activeZonesThisLevel.Count + 1 == targetZonesCount);
            bool makeFreePassage = (UnityEngine.Random.value < freeOpenConnectionChance);
            if (isLastTreeStep && lockedIntermediateDoorsCount == 0 && freeOpenConnectionChance < 0.99f)
            {
                makeFreePassage = false;
            }

            int doorID = nextDoorID++;
            string doorTitle = !string.IsNullOrEmpty(connectingDoor.InitialDisplayName) &&
                               connectingDoor.InitialDisplayName != "Puerta" &&
                               connectingDoor.InitialDisplayName != "Exit"
                ? connectingDoor.InitialDisplayName
                : $"Puerta {newZone.zoneDisplayName}";

            Color doorColor = doorKeyPalette[colorIndex % Mathf.Max(1, doorKeyPalette.Length - 1)];
            colorIndex++;

            connectingDoor.ConfigurarPuertaParaNivel(
                doorID,
                doorTitle,
                doorColor,
                totalKeyPiecesRequired,
                false,
                makeFreePassage);

            Debug.Log($"  [Nivel {currentLevel} Conexión] {fromZone.zoneDisplayName} --('{connectingDoor.name}')--> {newZone.zoneDisplayName} ({(makeFreePassage ? "Paso Libre" : "Con Llave")})");

            if (!makeFreePassage)
            {
                lockedIntermediateDoorsCount++;
                RepartirPiezasDeLlaveEnZonasAccesibles(
                    doorID,
                    $"Key Piece ({newZone.zoneDisplayName})",
                    doorColor,
                    activeZonesThisLevel,
                    usedKeyPositions);
            }

            activeZonesThisLevel.Add(newZone);
        }

        // 3. Elegir qué puerta será la Salida Final ("Exit") en este nivel
        ExitDoorController levelExitDoor = ElegirPuertaExitParaNivelActual(usedTreeDoors, out bool wasConvertedDynamically);

        if (levelExitDoor != null)
        {
            exitDoor = levelExitDoor;
            int exitID = 99;
            Color finalGoldColor = doorKeyPalette[doorKeyPalette.Length - 1];

            levelExitDoor.ConfigurarPuertaParaNivel(
                exitID,
                "Exit",
                finalGoldColor,
                totalKeyPiecesRequired,
                true,
                false);

            RepartirPiezasDeLlaveEnZonasAccesibles(
                exitID,
                "Key Piece (Exit)",
                finalGoldColor,
                activeZonesThisLevel,
                usedKeyPositions);
        }
        else
        {
            Debug.LogError($"[Nivel {currentLevel}] No se encontró ninguna puerta tocando las zonas activas para convertir en Exit. Revisa ConnectedZoneA/B en tus puertas.");
        }

        ImprimirResumenDeNivelEnConsola(startZone, levelExitDoor, wasConvertedDynamically, usedTreeDoors);
    }

    /// <summary>
    /// Selecciona la puerta Exit para el nivel actual:
    /// - Prioridad 1: Si la puerta Exit dedicada (ej. ID-9 en Zona 6) pertenece a una zona activa, usa esa puerta.
    /// - Prioridad 2: Convierte una puerta fronteriza (conectada a una zona activa y a otra inactiva) en Exit,
    ///                priorizando la zona más alejada del inicio.
    /// - Prioridad 3 (respaldo): Cualquier puerta no usada que toque una zona activa.
    /// - NUNCA devuelve la Exit dedicada si su zona NO está en activeZonesThisLevel.
    /// </summary>
    ExitDoorController ElegirPuertaExitParaNivelActual(HashSet<ExitDoorController> usedTreeDoors, out bool wasConvertedDynamically)
    {
        wasConvertedDynamically = false;

        // Prioridad 1: La puerta Exit dedicada está dentro de las zonas activas de este nivel
        if (dedicatedExitDoor != null)
        {
            ZoneRoomNode dedicatedZone = ObtenerZonaDuenaDePuerta(dedicatedExitDoor);
            if (dedicatedZone != null && activeZonesThisLevel.Contains(dedicatedZone))
            {
                return dedicatedExitDoor;
            }
        }

        // Prioridad 2: Buscar puertas fronterizas (1 lado en zona activa, 1 lado en zona inactiva)
        for (int zIdx = activeZonesThisLevel.Count - 1; zIdx >= 0; zIdx--)
        {
            ZoneRoomNode targetZone = activeZonesThisLevel[zIdx];
            List<ExitDoorController> borderDoorsOnZone = new List<ExitDoorController>();

            foreach (ExitDoorController door in allMapDoors)
            {
                if (door == null || door == dedicatedExitDoor || usedTreeDoors.Contains(door)) continue;

                bool touchesTargetByFields = (door.connectedZoneA == targetZone || door.connectedZoneB == targetZone);
                bool touchesTargetByList = (targetZone.connectedDoors != null && targetZone.connectedDoors.Contains(door));
                if (!touchesTargetByFields && !touchesTargetByList) continue;

                ZoneRoomNode otherZone = null;
                if (door.connectedZoneA == targetZone) otherZone = door.connectedZoneB;
                else if (door.connectedZoneB == targetZone) otherZone = door.connectedZoneA;

                if (otherZone == null || !activeZonesThisLevel.Contains(otherZone))
                {
                    if (!borderDoorsOnZone.Contains(door))
                    {
                        borderDoorsOnZone.Add(door);
                    }
                }
            }

            if (borderDoorsOnZone.Count > 0)
            {
                wasConvertedDynamically = true;
                ExitDoorController picked = borderDoorsOnZone[UnityEngine.Random.Range(0, borderDoorsOnZone.Count)];
                Debug.Log($"[Nivel {currentLevel}] Puertas fronterizas candidatas en {targetZone.zoneDisplayName}: {borderDoorsOnZone.Count} -> Elegida como Exit: '{picked.name}'");
                return picked;
            }
        }

        // Prioridad 3 (respaldo): cualquier puerta no usada que toque al menos una zona activa (excepto dedicatedExitDoor si su zona está inactiva)
        List<ExitDoorController> anyUnusedTouchingActive = new List<ExitDoorController>();
        foreach (ExitDoorController door in allMapDoors)
        {
            if (door == null || door == dedicatedExitDoor || usedTreeDoors.Contains(door)) continue;

            bool touchesActive = (door.connectedZoneA != null && activeZonesThisLevel.Contains(door.connectedZoneA)) ||
                                 (door.connectedZoneB != null && activeZonesThisLevel.Contains(door.connectedZoneB));
            if (!touchesActive)
            {
                foreach (ZoneRoomNode z in activeZonesThisLevel)
                {
                    if (z.connectedDoors != null && z.connectedDoors.Contains(door))
                    {
                        touchesActive = true;
                        break;
                    }
                }
            }

            if (touchesActive)
            {
                anyUnusedTouchingActive.Add(door);
            }
        }

        if (anyUnusedTouchingActive.Count > 0)
        {
            ExitDoorController picked = anyUnusedTouchingActive[UnityEngine.Random.Range(0, anyUnusedTouchingActive.Count)];
            wasConvertedDynamically = true;
            return picked;
        }

        return null;
    }

    void ImprimirResumenDeNivelEnConsola(
        ZoneRoomNode startZone,
        ExitDoorController levelExitDoor,
        bool wasConvertedDynamically,
        HashSet<ExitDoorController> usedTreeDoors)
    {
        List<string> zoneNames = new List<string>();
        foreach (ZoneRoomNode z in activeZonesThisLevel) zoneNames.Add(z.zoneDisplayName);

        string exitInfo = levelExitDoor != null
            ? $"{levelExitDoor.name} [Estado: {levelExitDoor.estadoActual}] ({(wasConvertedDynamically ? "convertida dinámicamente en Exit" : "Exit dedicada")})"
            : "NINGUNA";

        Debug.Log(
            $"[Nivel {currentLevel}] Zonas activas ({activeZonesThisLevel.Count}): {string.Join(", ", zoneNames)} | " +
            $"Inicio jugador: {startZone.zoneDisplayName} pos={startZone.GetPlayerSpawnPosition()} | " +
            $"Puerta Exit: {exitInfo} | Puertas intermedias activas: {usedTreeDoors.Count}");
    }

    void RepartirPiezasDeLlaveEnZonasAccesibles(
        int doorID,
        string keyLabel,
        Color keyColor,
        List<ZoneRoomNode> accessibleZones,
        List<Vector3> usedPositions)
    {
        if (accessibleZones == null || accessibleZones.Count == 0) return;

        List<ZoneRoomNode> shuffledZones = new List<ZoneRoomNode>(accessibleZones);
        for (int i = shuffledZones.Count - 1; i > 0; i--)
        {
            int swapIndex = UnityEngine.Random.Range(0, i + 1);
            ZoneRoomNode temp = shuffledZones[i];
            shuffledZones[i] = shuffledZones[swapIndex];
            shuffledZones[swapIndex] = temp;
        }

        for (int i = 0; i < totalKeyPiecesRequired; i++)
        {
            GameObject keyObj = ObtenerLlaveInactivaDelPool();
            if (keyObj == null)
            {
                Debug.LogWarning($"[PoolManager] Pool de llaves agotado al generar '{keyLabel}'.");
                break;
            }

            ZoneRoomNode chosenZone = shuffledZones[i % shuffledZones.Count];
            if (EncontrarPuntoCaminableEnZona(chosenZone, usedPositions, out Vector3 spawnPos))
            {
                usedPositions.Add(spawnPos);
                keyObj.transform.position = spawnPos + Vector3.up * KEY_PIECE_GROUND_OFFSET_Y;

                KeyPieceItem item = keyObj.GetComponent<KeyPieceItem>();
                if (item != null)
                {
                    item.ConfigurarPieza(doorID, keyLabel, keyColor, customKeyPieceMaterial);
                }
                keyObj.SetActive(true);
                Debug.Log($"  -> Llave '{keyLabel}' #{i + 1} spawneada en [{chosenZone.zoneDisplayName}] pos={spawnPos}");
            }
            else
            {
                Debug.LogWarning($"[PoolManager] No se encontró punto NavMesh válido en '{chosenZone.zoneDisplayName}' para '{keyLabel}'.");
            }
        }
    }

    void ConfigurarNivelSimpleEnUnaZona()
    {
        if (cachedPlayerController != null)
        {
            cachedPlayerController.PrepararJugadorParaNuevoNivel(playerTransform.position, totalKeyPiecesRequired);
        }

        int exitID = 99;
        Color finalGoldColor = doorKeyPalette[doorKeyPalette.Length - 1];

        if (exitDoor != null)
        {
            exitDoor.ConfigurarPuertaParaNivel(exitID, "Exit", finalGoldColor, totalKeyPiecesRequired, true, false);
        }

        List<Vector3> usedPositions = new List<Vector3>();
        for (int i = 0; i < totalKeyPiecesRequired; i++)
        {
            GameObject keyObj = ObtenerLlaveInactivaDelPool();
            if (keyObj != null && EncontrarPuntoCaminableValido(out Vector3 validPos, null))
            {
                usedPositions.Add(validPos);
                keyObj.transform.position = validPos + Vector3.up * KEY_PIECE_GROUND_OFFSET_Y;
                KeyPieceItem item = keyObj.GetComponent<KeyPieceItem>();
                if (item != null)
                {
                    item.ConfigurarPieza(exitID, "Key Piece", finalGoldColor, customKeyPieceMaterial);
                }
                keyObj.SetActive(true);
            }
        }
    }

    GameObject ObtenerLlaveInactivaDelPool()
    {
        foreach (GameObject k in keyPiecePool)
        {
            if (k != null && !k.activeInHierarchy) return k;
        }
        return null;
    }

    public void ReturnKeyPieceToPool(GameObject keyObj)
    {
        if (keyObj != null) keyObj.SetActive(false);
    }

    public void CompleteCurrentLevelOrVictory()
    {
        if (endlessLevelProgression)
        {
            int nextLevel = currentLevel + 1;
            Debug.Log($"¡Nivel {currentLevel} superado! Avanzando al Nivel {nextLevel} ({Mathf.Min(nextLevel, maxZonesCap)} zonas activas).");
            IniciarNivel(nextLevel);
        }
        else
        {
            TriggerVictory();
        }
    }

    public void TriggerNextWave(Transform customZoneCenter = null)
    {
        if (isGameEnded || totalEnemiesSpawnedSoFar >= maxTotalEnemies) return;

        waveTimer = 0f;
        int remainingQuota = maxTotalEnemies - totalEnemiesSpawnedSoFar;
        int countToSpawn = Mathf.Min(enemiesPerWave, remainingQuota);

        SpawnearGrupoDeEnemigos(countToSpawn, customZoneCenter);
    }

    void SpawnearGrupoDeEnemigos(int count, Transform customZoneCenter = null)
    {
        for (int i = 0; i < count; i++)
        {
            if (totalEnemiesSpawnedSoFar >= maxTotalEnemies) break;

            EnemyBlindAI enemy = ObtenerEnemigoInactivoDelPool();
            if (enemy != null && EncontrarPuntoCaminableValido(out Vector3 validPos, customZoneCenter))
            {
                enemy.ActivarDesdePool(validPos, currentEnemySpeedMultiplier);
                totalEnemiesSpawnedSoFar++;
            }
        }
    }

    EnemyBlindAI ObtenerEnemigoInactivoDelPool()
    {
        foreach (EnemyBlindAI enemy in enemyPool)
        {
            if (!enemy.gameObject.activeInHierarchy) return enemy;
        }
        return null;
    }

    public void ReturnEnemyToPool(EnemyBlindAI enemy)
    {
        enemy.gameObject.SetActive(false);
        totalEnemiesDefeated++;
        OnEnemyProgressChanged?.Invoke(totalEnemiesDefeated, maxTotalEnemies);
    }

    public void SpawnearMunicionDesdePool()
    {
        foreach (GameObject ammoObj in ammoPool)
        {
            if (!ammoObj.activeInHierarchy)
            {
                if (EncontrarPuntoCaminableValido(out Vector3 validPos, null))
                {
                    ammoObj.transform.position = validPos + Vector3.up * AMMO_GROUND_OFFSET_Y;
                    ammoObj.SetActive(true);
                }
                return;
            }
        }
    }

    public void ReturnAmmoToPool(GameObject ammoObj)
    {
        ammoObj.SetActive(false);
        if (ammoRespawnDelay > 0f && !isGameEnded)
        {
            StartCoroutine(RutinaReaparicionMunicion());
        }
    }

    IEnumerator RutinaReaparicionMunicion()
    {
        yield return new WaitForSeconds(ammoRespawnDelay);
        SpawnearMunicionDesdePool();
    }

    public void SpawnFootstepRipple(Vector3 exactFootPosition, bool isChasing)
    {
        foreach (NoiseRippleEffect ripple in ripplePool)
        {
            if (!ripple.gameObject.activeInHierarchy)
            {
                ripple.PlayRipple(exactFootPosition, rippleDuration, rippleMaxScale, isChasing);
                return;
            }
        }
    }

    public void TriggerVictory()
    {
        if (isGameEnded) return;
        isGameEnded = true;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        OnGameEnded?.Invoke(true);
    }

    public void TriggerGameOver()
    {
        if (isGameEnded) return;
        isGameEnded = true;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        OnGameEnded?.Invoke(false);
    }

    bool EncontrarPuntoCaminableEnZona(ZoneRoomNode zone, List<Vector3> usedPositions, out Vector3 result)
    {
        Vector3 playerPos = playerTransform != null ? playerTransform.position : Vector3.zero;
        bool hasBestCandidate = false;
        Vector3 bestCandidate = Vector3.zero;
        float bestMinDistToKeys = -1f;

        if (zone.customSpawnPoints != null && zone.customSpawnPoints.Length > 0)
        {
            foreach (Transform pt in zone.customSpawnPoints)
            {
                if (pt == null) continue;
                if (NavMesh.SamplePosition(pt.position, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
                {
                    float distToPlayer = Vector3.Distance(hit.position, playerPos);
                    if (distToPlayer < minKeyDistanceFromPlayer && usedPositions.Count > 0) continue;

                    float minDist = ObtenerDistanciaMinimaALlaves(hit.position, usedPositions);
                    if (minDist > bestMinDistToKeys)
                    {
                        bestMinDistToKeys = minDist;
                        bestCandidate = hit.position;
                        hasBestCandidate = true;
                    }
                }
            }

            if (hasBestCandidate && bestMinDistToKeys >= minSeparationBetweenKeys)
            {
                result = bestCandidate;
                return true;
            }
        }

        float sampleRadius = Mathf.Max(2f, zone.zoneRadius);
        for (int attempt = 0; attempt < MAX_NAVMESH_SEARCH_ATTEMPTS; attempt++)
        {
            Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized;
            if (dir == Vector2.zero) dir = Vector2.right;
            float dist = Mathf.Sqrt(UnityEngine.Random.value) * sampleRadius;

            Vector3 candidate = zone.transform.position + new Vector3(dir.x * dist, 0f, dir.y * dist);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
            {
                float distFromZoneCenter = Vector3.Distance(
                    new Vector3(hit.position.x, zone.transform.position.y, hit.position.z),
                    zone.transform.position);
                if (distFromZoneCenter > sampleRadius * 1.15f) continue;

                float distToPlayer = Vector3.Distance(hit.position, playerPos);
                if (distToPlayer < minKeyDistanceFromPlayer) continue;

                float minDist = ObtenerDistanciaMinimaALlaves(hit.position, usedPositions);
                if (minDist > bestMinDistToKeys)
                {
                    bestMinDistToKeys = minDist;
                    bestCandidate = hit.position;
                    hasBestCandidate = true;
                }
            }
        }

        if (hasBestCandidate)
        {
            result = bestCandidate;
            return true;
        }

        if (NavMesh.SamplePosition(zone.transform.position, out NavMeshHit fallbackHit, sampleRadius, NavMesh.AllAreas))
        {
            result = fallbackHit.position;
            return true;
        }

        result = Vector3.zero;
        return false;
    }

    float ObtenerDistanciaMinimaALlaves(Vector3 pos, List<Vector3> usedPositions)
    {
        if (usedPositions == null || usedPositions.Count == 0) return float.MaxValue;

        float minDist = float.MaxValue;
        foreach (Vector3 used in usedPositions)
        {
            float d = Vector3.Distance(pos, used);
            if (d < minDist) minDist = d;
        }
        return minDist;
    }

    bool EncontrarPuntoCaminableValido(out Vector3 result, Transform preferredCenter)
    {
        Vector3 playerPos = playerTransform != null ? playerTransform.position : Vector3.zero;

        if (preferredCenter == null && activeZonesThisLevel.Count > 0)
        {
            for (int attempt = 0; attempt < MAX_NAVMESH_SEARCH_ATTEMPTS; attempt++)
            {
                ZoneRoomNode randomZone = activeZonesThisLevel[UnityEngine.Random.Range(0, activeZonesThisLevel.Count)];
                if (randomZone == null) continue;

                float r = Mathf.Max(2f, randomZone.zoneRadius);
                Vector2 rndCircle = UnityEngine.Random.insideUnitCircle * r;
                Vector3 candidate = randomZone.transform.position + new Vector3(rndCircle.x, 0f, rndCircle.y);

                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
                {
                    float distToPlayer = Vector3.Distance(hit.position, playerPos);
                    float effectiveMinDist = (activeZonesThisLevel.Count == 1)
                        ? Mathf.Min(minSpawnDistanceFromPlayer, r * 0.7f)
                        : minSpawnDistanceFromPlayer;

                    if (distToPlayer >= effectiveMinDist)
                    {
                        result = hit.position;
                        return true;
                    }
                }
            }
        }

        for (int attempt = 0; attempt < MAX_NAVMESH_SEARCH_ATTEMPTS; attempt++)
        {
            Vector3 searchCenter = playerPos;

            if (preferredCenter != null)
            {
                searchCenter = preferredCenter.position;
            }
            else if (spawnZoneCenters != null && spawnZoneCenters.Length > 0)
            {
                Transform randomZone = spawnZoneCenters[UnityEngine.Random.Range(0, spawnZoneCenters.Length)];
                if (randomZone != null) searchCenter = randomZone.position;
            }

            Vector2 randomCircle = UnityEngine.Random.insideUnitCircle.normalized;
            if (randomCircle == Vector2.zero) randomCircle = Vector2.right;

            float randomDist = UnityEngine.Random.Range(minSpawnDistanceFromPlayer, maxSpawnDistanceFromPlayer);
            Vector3 candidatePoint = searchCenter + new Vector3(randomCircle.x * randomDist, 0f, randomCircle.y * randomDist);

            if (NavMesh.SamplePosition(candidatePoint, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
            {
                if (Vector3.Distance(hit.position, playerPos) >= minSpawnDistanceFromPlayer)
                {
                    result = hit.position;
                    return true;
                }
            }
        }

        result = Vector3.zero;
        return false;
    }
}