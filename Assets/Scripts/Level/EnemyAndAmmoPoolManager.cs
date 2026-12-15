using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gestor central de Object Pools (enemigos, munición, llaves y ondas visuales), progresión de niveles
/// y oleadas. Aplica el patrón Singleton, delega la generación del grafo a LevelGraphGenerator,
/// garantiza la presencia de los gestores de IA avanzada (TacticalEnvironmentEvaluator,
/// HordeTacticalCoordinator y AIDebugOverlay) y coordina el despliegue del resumen entre niveles.
/// </summary>
public class EnemyAndAmmoPoolManager : MonoBehaviour
{
    #region Constantes

    private const int EXTRA_ENEMY_POOL_LEVELS = 10;
    private const int DEFAULT_FALLBACK_MAX_ENEMIES = 30;
    private const int BASE_INITIAL_WAVE_ENEMIES = 2;
    private const int WAVE_SCALING_LEVEL_DIVISOR = 2;
    private const int MIN_KEY_POOL_CAPACITY = 24;
    private const int KEY_POOL_EXTRA_DOORS_BUFFER = 2;
    private const int SINGLE_ZONE_EXIT_ID = 99;
    private const float POST_CAP_SPEED_BONUS_PER_LEVEL = 0.06f;
    private const float AMMO_GROUND_OFFSET_Y = 0.25f;
    private const float KEY_PIECE_GROUND_OFFSET_Y = 0.35f;
    private const float PRIMITIVE_KEY_SCALE = 0.45f;
    private const string PLAYER_TAG = "Player";
    private const string KEY_PIECE_TAG = "KeyPiece";
    private const string EXIT_KEYWORD = "exit";

    #endregion

    #region Singleton

    /// <summary>Instancia global activa del gestor de pools y niveles.</summary>
    public static EnemyAndAmmoPoolManager Instance { get; private set; }

    #endregion

    #region Configuración en Inspector

    [Header("Referencias Principales")]
    [Tooltip("Transform del jugador en la escena.")]
    public Transform playerTransform;

    [Tooltip("Prefab del agente enemigo utilizado para poblar el Object Pool.")]
    public EnemyBlindAI enemyPrefab;

    [Tooltip("Prefab de caja de munición utilizado para poblar el Object Pool.")]
    public GameObject ammoPrefab;

    [Tooltip("Prefab opcional de pieza de llave; si es nulo se genera una esfera primitiva temporal.")]
    public GameObject keyPiecePrefab;

    [Tooltip("Material base opcional para las piezas de llave.")]
    public Material customKeyPieceMaterial;

    [Tooltip("Referencia a la puerta de salida final dedicada (Exit) del mapa.")]
    public ExitDoorController exitDoor;

    [Header("Configuración de Ondas Visuales de Ruido")]
    [Tooltip("Prefab opcional para las ondas de pasos de los enemigos.")]
    public GameObject noiseRipplePrefab;

    [Tooltip("Material opcional para las ondas visuales de pasos.")]
    public Material noiseRippleMaterial;

    [Tooltip("Textura opcional aplicada a las ondas visuales de pasos.")]
    public Texture noiseRippleTexture;

    [Tooltip("Color base de las ondas emitidas durante el estado de patrullaje.")]
    public Color patrolRippleCyanColor = new Color(0f, 0.92f, 1f, 1f);

    [Tooltip("Color de alerta de las ondas emitidas durante el estado de persecución.")]
    public Color chaseRippleAlertColor = new Color(1f, 0.22f, 0.35f, 1f);

    [Tooltip("Capacidad máxima del Object Pool de ondas visuales.")]
    public int maxNoiseRipplesInPool = 20;

    [Tooltip("Duración en segundos de la animación de expansión de cada onda.")]
    public float rippleDuration = 0.55f;

    [Tooltip("Escala horizontal máxima alcanzada por cada onda.")]
    public float rippleMaxScale = 2.2f;

    [Header("Sistema Multi-Zona y Progresión de Niveles")]
    [Tooltip("Lista de nodos de zona (ZoneRoomNode) registrados en la escena.")]
    public List<ZoneRoomNode> mapZones = new List<ZoneRoomNode>();

    [Tooltip("Lista de todas las puertas intermedias y de salida registradas en la escena.")]
    public List<ExitDoorController> allMapDoors = new List<ExitDoorController>();

    [Tooltip("Nivel inicial o actual de la partida.")]
    public int currentLevel = 1;

    [Tooltip("Límite máximo de zonas activas simultáneas por nivel.")]
    public int maxZonesCap = 6;

    [Tooltip("Si está activo, completar la salida avanza al siguiente nivel incrementando la dificultad.")]
    public bool endlessLevelProgression = true;

    [Tooltip("Si está activo y existe un LevelSummaryController en la escena, pausa y muestra el resumen antes del siguiente nivel.")]
    public bool showLevelSummaryBetweenLevels = true;

    [Tooltip("Probabilidad (0 a 1) de que una conexión entre dos zonas se habilite como paso libre sin llave.")]
    [Range(0f, 0.65f)]
    public float freeOpenConnectionChance = 0.3f;

    [Tooltip("Cantidad de piezas de llave requeridas por cada puerta cerrada.")]
    public int totalKeyPiecesRequired = 3;

    [Header("Separación Espacial de Llaves")]
    [Tooltip("Distancia mínima deseada en metros entre dos piezas de llave.")]
    public float minSeparationBetweenKeys = 7.5f;

    [Tooltip("Distancia mínima en metros entre una pieza de llave y la posición inicial del jugador.")]
    public float minKeyDistanceFromPlayer = 3.5f;

    [Header("Paleta de Colores por Puerta")]
    [Tooltip("Colores distintivos asignados a puertas intermedias; el último color corresponde a la puerta Exit.")]
    public Color[] doorKeyPalette = new Color[]
    {
        new Color(0f, 0.92f, 1f, 1f),
        new Color(0.95f, 0.3f, 0.85f, 1f),
        new Color(0.25f, 0.95f, 0.45f, 1f),
        new Color(1f, 0.55f, 0.15f, 1f),
        new Color(0.55f, 0.4f, 1f, 1f),
        new Color(1f, 0.85f, 0.2f, 1f)
    };

    [Header("Oleadas y Escalado de Enemigos")]
    [Tooltip("Límite base de enemigos totales para el nivel 1.")]
    public int baseMaxEnemies = 6;

    [Tooltip("Incremento de enemigos totales añadido por cada nivel superado.")]
    public int extraEnemiesPerLevel = 3;

    [Tooltip("Cantidad máxima de enemigos activos acumulados en el nivel actual.")]
    public int maxTotalEnemies = 12;

    [Tooltip("Cantidad de enemigos generados al iniciar el nivel.")]
    public int initialEnemies = 3;

    [Tooltip("Cantidad de enemigos generados en cada oleada subsecuente.")]
    public int enemiesPerWave = 3;

    [Tooltip("Intervalo en segundos entre oleadas automáticas.")]
    public float timeBetweenWaves = 10f;

    [Tooltip("Habilita la generación periódica de oleadas mediante temporizador.")]
    public bool useWaveTimer = true;

    [Header("Distancias de Aparición (Enemigos y Munición)")]
    [Tooltip("Distancia mínima en metros respecto al jugador para generar enemigos o munición.")]
    public float minSpawnDistanceFromPlayer = 8.5f;

    [Tooltip("Distancia máxima en metros para el muestreo de respaldo.")]
    public float maxSpawnDistanceFromPlayer = 22f;

    [Tooltip("Centros de aparición opcionales de respaldo cuando no existen nodos ZoneRoomNode.")]
    public Transform[] spawnZoneCenters;

    [Header("Object Pool de Munición")]
    [Tooltip("Capacidad máxima de cajas de munición en el Object Pool.")]
    public int maxAmmoPickupsInPool = 8;

    [Tooltip("Cantidad inicial de cajas de munición desplegadas al comenzar el nivel.")]
    public int initialAmmoPickups = 4;

    [Tooltip("Retraso en segundos para reaparecer una caja de munición tras ser recolectada.")]
    public float ammoRespawnDelay = 12f;

    #endregion

    #region Estado Interno y Pools

    private readonly List<EnemyBlindAI> enemyPool = new List<EnemyBlindAI>();
    private readonly List<GameObject> ammoPool = new List<GameObject>();
    private readonly List<GameObject> keyPiecePool = new List<GameObject>();
    private readonly List<NoiseRippleEffect> ripplePool = new List<NoiseRippleEffect>();
    private readonly List<ZoneRoomNode> activeZonesThisLevel = new List<ZoneRoomNode>();

    private readonly LevelGraphGenerator graphGenerator = new LevelGraphGenerator();

    private ExitDoorController dedicatedExitDoor;
    private PlayerPrototypeController cachedPlayerController;
    private MonouScoreManager cachedScoreManager;
    private int totalEnemiesSpawnedSoFar = 0;
    private int totalEnemiesDefeated = 0;
    private float waveTimer = 0f;
    private bool isGameEnded = false;
    private bool isAwaitingLevelSummary = false;
    private float currentEnemySpeedMultiplier = 1f;

    /// <summary>Colección de solo lectura de las cajas de munición del Object Pool.</summary>
    public IReadOnlyList<GameObject> ActiveAmmoPickups => ammoPool;

    /// <summary>Colección de solo lectura de las piezas de llave del Object Pool.</summary>
    public IReadOnlyList<GameObject> ActiveKeyPieces => keyPiecePool;

    /// <summary>Colección de solo lectura de todas las puertas registradas en la escena.</summary>
    public IReadOnlyList<ExitDoorController> AllActiveDoors => allMapDoors;

    /// <summary>Colección de solo lectura de las zonas registradas en el mapa.</summary>
    public IReadOnlyList<ZoneRoomNode> MapZones => mapZones;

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

        EnsureAdvancedAISystemsPresent();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        Time.timeScale = 1f;

        ResolvePlayerReference();
        cachedScoreManager = FindFirstObjectByType<MonouScoreManager>();
        CollectSceneZonesAndDoors();
        LogInitialMapGraph();
        InitializeObjectPools();
        StartLevel(currentLevel);
        GameEvents.RaiseMatchStarted();
    }

    private void Update()
    {
        if (isGameEnded || isAwaitingLevelSummary || !useWaveTimer || totalEnemiesSpawnedSoFar >= maxTotalEnemies)
            return;

        waveTimer += Time.deltaTime;
        if (waveTimer >= timeBetweenWaves)
        {
            TriggerNextWave();
        }
    }

    #endregion

    #region Inicialización de Escena, Sistemas de IA y Pools

    /// <summary>
    /// Garantiza que los componentes tácticos y multiagente existan en escena aunque no se hayan
    /// asignado manualmente en el Inspector.
    /// </summary>
    private void EnsureAdvancedAISystemsPresent()
    {
        if (FindFirstObjectByType<TacticalEnvironmentEvaluator>() == null)
        {
            gameObject.AddComponent<TacticalEnvironmentEvaluator>();
        }

        if (FindFirstObjectByType<HordeTacticalCoordinator>() == null)
        {
            gameObject.AddComponent<HordeTacticalCoordinator>();
        }

        if (FindFirstObjectByType<AIDebugOverlay>() == null)
        {
            gameObject.AddComponent<AIDebugOverlay>();
        }
    }

    private void ResolvePlayerReference()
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
            GameObject playerObj = GameObject.FindGameObjectWithTag(PLAYER_TAG);
            if (playerObj != null) playerTransform = playerObj.transform;
        }
    }

    private void CollectSceneZonesAndDoors()
    {
        mapZones.RemoveAll(z => z == null);
        allMapDoors.RemoveAll(d => d == null);

        if (mapZones.Count == 0)
        {
            mapZones.AddRange(FindObjectsByType<ZoneRoomNode>(FindObjectsSortMode.None));
            mapZones.Sort((a, b) => a.zoneIndex.CompareTo(b.zoneIndex));
        }

        if (allMapDoors.Count == 0)
        {
            allMapDoors.AddRange(FindObjectsByType<ExitDoorController>(FindObjectsSortMode.None));
        }

        foreach (ZoneRoomNode zone in mapZones)
        {
            if (zone == null || zone.connectedDoors == null) continue;
            foreach (ExitDoorController door in zone.connectedDoors)
            {
                if (door != null && !allMapDoors.Contains(door))
                {
                    allMapDoors.Add(door);
                }
            }
        }

        if (exitDoor != null && !allMapDoors.Contains(exitDoor))
        {
            allMapDoors.Add(exitDoor);
        }

        foreach (ExitDoorController door in allMapDoors)
        {
            if (door != null) door.CaptureInitialConfigIfNeeded();
        }

        dedicatedExitDoor = ResolveDedicatedExitDoor();
    }

    private ExitDoorController ResolveDedicatedExitDoor()
    {
        if (exitDoor != null) return exitDoor;

        foreach (ExitDoorController door in allMapDoors)
        {
            if (door != null && door.InitialIsFinalExitDoor && (door.connectedZoneA == null || door.connectedZoneB == null))
            {
                return door;
            }
        }

        foreach (ExitDoorController door in allMapDoors)
        {
            if (door != null && (door.name.ToLowerInvariant().Contains(EXIT_KEYWORD) ||
                                 door.InitialDisplayName.ToLowerInvariant().Contains(EXIT_KEYWORD)))
            {
                return door;
            }
        }

        return null;
    }

    private void LogInitialMapGraph()
    {
        Debug.Log($"[Grafo del Mapa] Zonas: {mapZones.Count} | Puertas: {allMapDoors.Count} | Exit dedicada: {(dedicatedExitDoor != null ? dedicatedExitDoor.name : "Ninguna")}");
        foreach (ExitDoorController door in allMapDoors)
        {
            if (door == null) continue;
            string zA = door.connectedZoneA != null ? door.connectedZoneA.zoneDisplayName : "NULL";
            string zB = door.connectedZoneB != null ? door.connectedZoneB.zoneDisplayName : "NULL";
            bool isDedicated = (door == dedicatedExitDoor);
            Debug.Log($"  [Puerta] '{door.name}' (ID={door.doorID}, Nombre='{door.doorDisplayName}') | A={zA} <-> B={zB} | ExitDedicada={isDedicated}");
        }
    }

    private void InitializeObjectPools()
    {
        int enemyCapacity = baseMaxEnemies + (extraEnemiesPerLevel * EXTRA_ENEMY_POOL_LEVELS);
        if (enemyPrefab != null)
        {
            for (int i = 0; i < enemyCapacity; i++)
            {
                EnemyBlindAI enemy = Instantiate(enemyPrefab, transform);
                enemy.gameObject.SetActive(false);
                enemyPool.Add(enemy);
            }
        }

        if (ammoPrefab != null)
        {
            for (int i = 0; i < maxAmmoPickupsInPool; i++)
            {
                GameObject ammo = Instantiate(ammoPrefab, transform);
                ammo.SetActive(false);
                ammoPool.Add(ammo);
            }
        }

        int keyCapacity = Mathf.Max(MIN_KEY_POOL_CAPACITY, (maxZonesCap + KEY_POOL_EXTRA_DOORS_BUFFER) * totalKeyPiecesRequired);
        for (int i = 0; i < keyCapacity; i++)
        {
            GameObject keyObj = (keyPiecePrefab != null)
                ? Instantiate(keyPiecePrefab, transform)
                : CreatePrimitiveKeyPiece(i + 1);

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

    private GameObject CreatePrimitiveKeyPiece(int index)
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = $"KeyPiece_Pooled_{index}";
        sphere.transform.SetParent(transform);
        sphere.transform.localScale = Vector3.one * PRIMITIVE_KEY_SCALE;
        sphere.tag = KEY_PIECE_TAG;
        return sphere;
    }

    #endregion

    #region Ciclo de Niveles y Progresión

    /// <summary>
    /// Reinicia los pools y la pizarra multiagente, calcula el escalado de dificultad, genera el grafo
    /// del nivel y despliega la oleada inicial de enemigos y cajas de munición.
    /// </summary>
    public void StartLevel(int levelNumber)
    {
        currentLevel = Mathf.Max(1, levelNumber);
        isGameEnded = false;
        isAwaitingLevelSummary = false;
        waveTimer = 0f;
        totalEnemiesSpawnedSoFar = 0;
        totalEnemiesDefeated = 0;
        MatchSessionStats.SetLevel(currentLevel);

        DeactivateAllPooledEntities();
        HordeTacticalCoordinator.Instance?.ResetForNewLevel();
        ConfigureDifficultyForLevel(currentLevel);

        int targetZonesCount = Mathf.Clamp(currentLevel, 1, Mathf.Min(maxZonesCap, Mathf.Max(1, mapZones.Count)));

        if (mapZones.Count > 0)
        {
            LevelGraphGenerator.GenerationConfig config = new LevelGraphGenerator.GenerationConfig
            {
                CurrentLevel = currentLevel,
                TargetZonesCount = targetZonesCount,
                KeysPerDoor = totalKeyPiecesRequired,
                FreeOpenConnectionChance = freeOpenConnectionChance,
                MinSeparationBetweenKeys = minSeparationBetweenKeys,
                MinKeyDistanceFromPlayer = minKeyDistanceFromPlayer,
                DoorKeyPalette = doorKeyPalette,
                CustomKeyPieceMaterial = customKeyPieceMaterial,
                DedicatedExitDoor = dedicatedExitDoor,
                MapZones = mapZones,
                AllMapDoors = allMapDoors,
                RequestInactiveKeyFromPool = GetInactiveKeyFromPool
            };

            LevelGraphGenerator.GenerationResult result = graphGenerator.GenerateLevel(config, PlacePlayerAtSpawn);
            activeZonesThisLevel.Clear();
            activeZonesThisLevel.AddRange(result.ActiveZones);
            exitDoor = result.LevelExitDoor;
        }
        else
        {
            ConfigureSingleZoneFallbackLevel();
        }

        SpawnEnemyGroup(Mathf.Min(initialEnemies, maxTotalEnemies));

        int initialAmmoCount = Mathf.Min(initialAmmoPickups, maxAmmoPickupsInPool);
        for (int i = 0; i < initialAmmoCount; i++)
        {
            SpawnAmmoFromPool();
        }

        GameEvents.RaiseEnemyProgressChanged(totalEnemiesDefeated, maxTotalEnemies);
        GameEvents.RaiseLevelAndZonesChanged(currentLevel, activeZonesThisLevel.Count > 0 ? activeZonesThisLevel.Count : targetZonesCount);
    }

    /// <summary>
    /// Concluye el nivel actual, muestra el resumen de resultados si corresponde o avanza al siguiente nivel.
    /// </summary>
    public void CompleteCurrentLevelOrVictory()
    {
        if (isAwaitingLevelSummary || isGameEnded) return;

        GameEvents.RaiseLevelCompleted(currentLevel);

        if (!endlessLevelProgression)
        {
            TriggerVictory();
            return;
        }

        LevelSummaryController summaryController = FindFirstObjectByType<LevelSummaryController>(FindObjectsInactive.Include);
        if (showLevelSummaryBetweenLevels && summaryController != null)
        {
            isAwaitingLevelSummary = true;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            cachedPlayerController?.SetInputLocked(true);
            TimeManager.Instance?.SetCanPause(false);

            LevelSummaryData summaryData = new LevelSummaryData
            {
                CompletedLevel = currentLevel,
                ActiveZonesCount = Mathf.Max(1, activeZonesThisLevel.Count),
                EnemiesDefeated = totalEnemiesDefeated,
                TotalEnemies = maxTotalEnemies,
                KeysCollected = cachedPlayerController != null ? cachedPlayerController.TotalKeysCollectedThisLevel : 0,
                LevelBonusPoints = cachedScoreManager != null ? cachedScoreManager.GetLevelCompletionBonus(currentLevel) : 0,
                TotalScore = cachedScoreManager != null ? cachedScoreManager.TotalScore : MatchSessionStats.LastTotalScore
            };

            GameEvents.RaiseLevelSummaryRequested(summaryData);
        }
        else
        {
            StartLevel(currentLevel + 1);
        }
    }

    /// <summary>
    /// Reanuda la partida tras el panel de resumen de nivel e inicia el nivel siguiente.
    /// </summary>
    public void ProceedToNextLevel()
    {
        isAwaitingLevelSummary = false;
        Time.timeScale = 1f;

        if (cachedPlayerController != null)
        {
            cachedPlayerController.SetInputLocked(false);
            if (cachedPlayerController.lockCursorOnPC)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        TimeManager.Instance?.SetCanPause(true);
        StartLevel(currentLevel + 1);
    }

    /// <summary>Detiene la simulación y notifica victoria.</summary>
    public void TriggerVictory() => EndGame(true);

    /// <summary>Detiene la simulación y notifica derrota.</summary>
    public void TriggerGameOver() => EndGame(false);

    private void EndGame(bool playerWon)
    {
        if (isGameEnded) return;
        isGameEnded = true;
        isAwaitingLevelSummary = false;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        cachedPlayerController?.SetInputLocked(true);
        TimeManager.Instance?.SetCanPause(false);
        GameEvents.RaiseGameEnded(playerWon);
    }

    private void DeactivateAllPooledEntities()
    {
        foreach (EnemyBlindAI enemy in enemyPool) if (enemy != null) enemy.gameObject.SetActive(false);
        foreach (GameObject ammo in ammoPool) if (ammo != null) ammo.SetActive(false);
        foreach (GameObject key in keyPiecePool) if (key != null) key.SetActive(false);
    }

    private void ConfigureDifficultyForLevel(int level)
    {
        int poolCap = enemyPool.Count > 0 ? enemyPool.Count : DEFAULT_FALLBACK_MAX_ENEMIES;
        maxTotalEnemies = Mathf.Min(poolCap, baseMaxEnemies + (level - 1) * extraEnemiesPerLevel);
        initialEnemies = Mathf.Min(maxTotalEnemies, BASE_INITIAL_WAVE_ENEMIES + (level / WAVE_SCALING_LEVEL_DIVISOR));
        enemiesPerWave = Mathf.Min(maxTotalEnemies, BASE_INITIAL_WAVE_ENEMIES + (level / WAVE_SCALING_LEVEL_DIVISOR));
        currentEnemySpeedMultiplier = (level > maxZonesCap)
            ? 1f + ((level - maxZonesCap) * POST_CAP_SPEED_BONUS_PER_LEVEL)
            : 1f;
    }

    private void PlacePlayerAtSpawn(Vector3 spawnPosition)
    {
        if (cachedPlayerController != null)
        {
            cachedPlayerController.PrepareForNewLevel(spawnPosition, totalKeyPiecesRequired);
        }
        else if (playerTransform != null)
        {
            CharacterController cc = playerTransform.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            playerTransform.position = spawnPosition;
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;
        }
    }

    private void ConfigureSingleZoneFallbackLevel()
    {
        if (playerTransform != null)
        {
            PlacePlayerAtSpawn(playerTransform.position);
        }

        Color exitColor = (doorKeyPalette != null && doorKeyPalette.Length > 0)
            ? doorKeyPalette[doorKeyPalette.Length - 1]
            : Color.yellow;

        if (exitDoor != null)
        {
            exitDoor.ConfigureForLevel(SINGLE_ZONE_EXIT_ID, "Exit", exitColor, totalKeyPiecesRequired, true, false);
        }

        Vector3 playerPos = playerTransform != null ? playerTransform.position : Vector3.zero;
        for (int i = 0; i < totalKeyPiecesRequired; i++)
        {
            GameObject keyObj = GetInactiveKeyFromPool();
            if (keyObj != null && NavMeshSpawnUtility.TryFindWalkablePosition(
                activeZonesThisLevel, spawnZoneCenters, null, playerPos, minSpawnDistanceFromPlayer, maxSpawnDistanceFromPlayer, out Vector3 validPos))
            {
                keyObj.transform.position = validPos + Vector3.up * KEY_PIECE_GROUND_OFFSET_Y;
                KeyPieceItem item = keyObj.GetComponent<KeyPieceItem>();
                if (item != null) item.ConfigurePiece(SINGLE_ZONE_EXIT_ID, "Key Piece", exitColor, customKeyPieceMaterial);
                keyObj.SetActive(true);
            }
        }
    }

    #endregion

    #region Operaciones de Object Pool (Enemigos, Munición, Llaves y Ondas)

    /// <summary>Dispara la siguiente oleada de enemigos respetando el tope máximo del nivel.</summary>
    public void TriggerNextWave(Transform customZoneCenter = null)
    {
        if (isGameEnded || isAwaitingLevelSummary || totalEnemiesSpawnedSoFar >= maxTotalEnemies) return;

        waveTimer = 0f;
        int countToSpawn = Mathf.Min(enemiesPerWave, maxTotalEnemies - totalEnemiesSpawnedSoFar);
        SpawnEnemyGroup(countToSpawn, customZoneCenter);
    }

    /// <summary>Devuelve un enemigo eliminado al Object Pool y notifica el progreso.</summary>
    public void ReturnEnemyToPool(EnemyBlindAI enemy)
    {
        if (enemy == null) return;
        enemy.gameObject.SetActive(false);
        totalEnemiesDefeated++;
        GameEvents.RaiseEnemyDefeated();
        GameEvents.RaiseEnemyProgressChanged(totalEnemiesDefeated, maxTotalEnemies);
    }

    /// <summary>Activa una caja de munición inactiva del Object Pool en una posición caminable válida.</summary>
    public void SpawnAmmoFromPool()
    {
        Vector3 playerPos = playerTransform != null ? playerTransform.position : Vector3.zero;
        foreach (GameObject ammoObj in ammoPool)
        {
            if (ammoObj != null && !ammoObj.activeInHierarchy)
            {
                if (NavMeshSpawnUtility.TryFindWalkablePosition(
                    activeZonesThisLevel, spawnZoneCenters, null, playerPos, minSpawnDistanceFromPlayer, maxSpawnDistanceFromPlayer, out Vector3 validPos))
                {
                    ammoObj.transform.position = validPos + Vector3.up * AMMO_GROUND_OFFSET_Y;
                    ammoObj.SetActive(true);
                }
                return;
            }
        }
    }

    /// <summary>Devuelve una caja de munición al Object Pool y programa su reaparición.</summary>
    public void ReturnAmmoToPool(GameObject ammoObj)
    {
        if (ammoObj == null) return;
        ammoObj.SetActive(false);

        if (ammoRespawnDelay > 0f && !isGameEnded)
        {
            StartCoroutine(RespawnAmmoRoutine());
        }
    }

    /// <summary>Devuelve una pieza de llave recolectada al Object Pool.</summary>
    public void ReturnKeyPieceToPool(GameObject keyObj)
    {
        if (keyObj != null) keyObj.SetActive(false);
    }

    /// <summary>Activa una onda visual de paso desde el Object Pool en la coordenada indicada.</summary>
    public void SpawnFootstepRipple(Vector3 exactFootPosition, bool isChasing)
    {
        foreach (NoiseRippleEffect ripple in ripplePool)
        {
            if (ripple != null && !ripple.gameObject.activeInHierarchy)
            {
                ripple.PlayRipple(exactFootPosition, rippleDuration, rippleMaxScale, isChasing);
                return;
            }
        }
    }

    private void SpawnEnemyGroup(int count, Transform customZoneCenter = null)
    {
        Vector3 playerPos = playerTransform != null ? playerTransform.position : Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            if (totalEnemiesSpawnedSoFar >= maxTotalEnemies) break;

            EnemyBlindAI enemy = GetInactiveEnemyFromPool();
            if (enemy != null && NavMeshSpawnUtility.TryFindWalkablePosition(
                activeZonesThisLevel, spawnZoneCenters, customZoneCenter, playerPos, minSpawnDistanceFromPlayer, maxSpawnDistanceFromPlayer, out Vector3 validPos))
            {
                enemy.ActivateFromPool(validPos, currentEnemySpeedMultiplier);
                totalEnemiesSpawnedSoFar++;
            }
        }
    }

    private EnemyBlindAI GetInactiveEnemyFromPool()
    {
        foreach (EnemyBlindAI enemy in enemyPool)
        {
            if (enemy != null && !enemy.gameObject.activeInHierarchy) return enemy;
        }
        return null;
    }

    private GameObject GetInactiveKeyFromPool()
    {
        foreach (GameObject key in keyPiecePool)
        {
            if (key != null && !key.activeInHierarchy) return key;
        }
        return null;
    }

    private IEnumerator RespawnAmmoRoutine()
    {
        yield return new WaitForSeconds(ammoRespawnDelay);
        SpawnAmmoFromPool();
    }

    #endregion
}
