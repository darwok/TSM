using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Gestor principal para la Entrega 4 (Beta):
/// 1) Soporta progresión de niveles escalando de 1 Zona hasta un máximo de 6 Zonas (y escalando enemigos en niveles 6+).
/// 2) Ejecuta un algoritmo de árbol de expansión (DAG) anti-softlock: elige una zona inicial al azar, abre conexiones libres
///    y reparte las 3 piezas de llave de cada puerta cerrada exclusivamente dentro de las zonas que ya son accesibles antes de esa puerta.
/// 3) Expone en el Inspector todos los Prefabs, Materiales, Texturas y Colores (incluyendo ondas Azul Cyan al nivel de los pies).
/// </summary>
public class EnemyAndAmmoPoolManager : MonoBehaviour
{
    private const int MAX_NAVMESH_SEARCH_ATTEMPTS = 40;
    private const float NAVMESH_SAMPLE_RADIUS = 5f;
    private const float AMMO_GROUND_OFFSET_Y = 0.25f;
    private const float KEY_PIECE_GROUND_OFFSET_Y = 0.35f;
    private const float MIN_SEPARATION_BETWEEN_KEYS = 3.2f;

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
    [Tooltip("Puerta de salida final por defecto (si no usas múltiples zonas).")]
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
    [Tooltip("Lista de hasta 6 zonas (ZoneRoomNode) de tu mapa en la escena.")]
    public List<ZoneRoomNode> mapZones = new List<ZoneRoomNode>();
    [Tooltip("Lista de todas las puertas (intermedias y de salida) que conectan tus zonas.")]
    public List<ExitDoorController> allMapDoors = new List<ExitDoorController>();
    [Tooltip("Nivel actual (Nivel 1 = 1 zona, Nivel 2 = 2 zonas ... Nivel 6+ = 6 zonas).")]
    public int currentLevel = 1;
    [Tooltip("Máximo de zonas a las que puede llegar el nivel (por defecto 6).")]
    public int maxZonesCap = 6;
    [Tooltip("Si está activo, al abrir la puerta de salida final pasas al siguiente nivel con más zonas y dificultad.")]
    public bool endlessLevelProgression = true;
    [Tooltip("Probabilidad (0 a 1) de que dos zonas conectadas estén abiertas libremente sin pedir llave (ej. Zona 1 y Zona 3 abiertas).")]
    [Range(0f, 0.65f)]
    public float freeOpenConnectionChance = 0.3f;
    [Tooltip("Piezas de llave necesarias por cada puerta cerrada.")]
    public int totalKeyPiecesRequired = 3;

    [Header("Colores Distintivos por Puerta / Llave")]
    public Color[] doorKeyPalette = new Color[]
    {
        new Color(0f, 0.92f, 1f, 1f),   // Cyan
        new Color(0.95f, 0.3f, 0.85f, 1f), // Magenta
        new Color(0.25f, 0.95f, 0.45f, 1f), // Verde Esmeralda
        new Color(1f, 0.55f, 0.15f, 1f), // Ámbar / Naranja
        new Color(0.55f, 0.4f, 1f, 1f),  // Violeta
        new Color(1f, 0.85f, 0.2f, 1f)   // Dorado (Salida Final)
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

        if (playerTransform == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null) playerTransform = playerObj.transform;
        }

        RecopilarZonasYPuertasDeLaEscena();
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

    /// <summary>
    /// Si no arrastraste manualmente las zonas o puertas al Inspector, las busca una sola vez al arrancar la escena.
    /// </summary>
    void RecopilarZonasYPuertasDeLaEscena()
    {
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

        if (exitDoor == null && allMapDoors.Count > 0)
        {
            exitDoor = allMapDoors[allMapDoors.Count - 1];
        }
    }

    /// <summary>
    /// Pre-instancia la reserva de enemigos, munición, llaves y ondas de pasos usando los Prefabs del Inspector.
    /// </summary>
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

        // Reserva de hasta 24 piezas de llave (suficiente para hasta 6 puertas x 3 piezas)
        int maxKeysCapacity = Mathf.Max(18, (maxZonesCap + 1) * totalKeyPiecesRequired);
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

    /// <summary>
    /// Configura y arranca el nivel actual:
    /// Nivel 1 = 1 zona activa, Nivel 2 = 2 zonas ... Nivel 6+ = 6 zonas activas + incremento de dificultad.
    /// </summary>
    public void IniciarNivel(int levelNumber)
    {
        currentLevel = Mathf.Max(1, levelNumber);
        isGameEnded = false;
        waveTimer = 0f;
        totalEnemiesSpawnedSoFar = 0;
        totalEnemiesDefeated = 0;

        // Apagar todos los objetos activos de los pools antes de armar el nuevo nivel
        foreach (EnemyBlindAI e in enemyPool) if (e != null) e.gameObject.SetActive(false);
        foreach (GameObject a in ammoPool) if (a != null) a.SetActive(false);
        foreach (GameObject k in keyPiecePool) if (k != null) k.SetActive(false);

        // Escalar dificultad: más enemigos por nivel y +5% velocidad por cada nivel después del 6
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
            // Modo de respaldo si el usuario aún no coloca objetos ZoneRoomNode en la escena
            ConfigurarNivelSimpleEnUnaZona();
        }

        // Spawnear oleada inicial y cajas de munición
        SpawnearGrupoDeEnemigos(Mathf.Min(initialEnemies, maxTotalEnemies));

        int firstAmmoCount = Mathf.Min(initialAmmoPickups, maxAmmoPickupsInPool);
        for (int i = 0; i < firstAmmoCount; i++)
        {
            SpawnearMunicionDesdePool();
        }

        OnEnemyProgressChanged?.Invoke(totalEnemiesDefeated, maxTotalEnemies);
        OnLevelAndZonesChanged?.Invoke(currentLevel, targetZonesCount);
    }

    /// <summary>
    /// ALGORITMO ANTI-SOFTLOCK (Árbol de Expansión Aleatorio):
    /// 1. Elige una zona inicial al azar y coloca ahí al jugador.
    /// 2. Va agregando zonas vecinas hasta llegar a targetZonesCount (1 a 6 zonas).
    /// 3. Decide si la puerta que conecta una nueva zona está abierta libremente (ej. Zona 1 y Zona 3 abiertas)
    ///    o si requiere 3 piezas de llave.
    /// 4. Si requiere llave, reparte sus 3 piezas aleatoriamente EXCLUSIVAMENTE en las zonas que ya eran accesibles
    ///    antes de abrir esa puerta (pudiendo mezclar llaves de distintas puertas en las zonas previas sin bloquear jamás el progreso).
    /// </summary>
    void GenerarGrafoDeZonasYLlavesSinBloqueos(int targetZonesCount)
    {
        activeZonesThisLevel.Clear();
        List<Vector3> usedKeyPositions = new List<Vector3>();

        // 1. Elegir zona de inicio completamente al azar
        ZoneRoomNode startZone = mapZones[UnityEngine.Random.Range(0, mapZones.Count)];
        activeZonesThisLevel.Add(startZone);

        if (playerTransform != null)
        {
            PlayerPrototypeController playerCtrl = playerTransform.GetComponent<PlayerPrototypeController>();
            if (playerCtrl != null)
            {
                playerCtrl.PrepararJugadorParaNuevoNivel(startZone.GetPlayerSpawnPosition(), totalKeyPiecesRequired);
            }
            else
            {
                playerTransform.position = startZone.GetPlayerSpawnPosition();
            }
        }

        // Cerrar por defecto todas las puertas del mapa antes de abrir el subgrafo del nivel
        foreach (ExitDoorController d in allMapDoors)
        {
            if (d != null) d.RestaurarPuertaCerrada();
        }

        int colorIndex = 0;

        // 2. Expandir el conjunto de zonas alcanzables paso a paso
        while (activeZonesThisLevel.Count < targetZonesCount)
        {
            List<(ZoneRoomNode fromZone, ZoneRoomNode toZone, ExitDoorController door)> candidateEdges =
                new List<(ZoneRoomNode, ZoneRoomNode, ExitDoorController)>();

            foreach (ExitDoorController door in allMapDoors)
            {
                if (door == null || door.connectedZoneA == null || door.connectedZoneB == null) continue;

                bool aIn = activeZonesThisLevel.Contains(door.connectedZoneA);
                bool bIn = activeZonesThisLevel.Contains(door.connectedZoneB);

                if (aIn && !bIn)
                {
                    candidateEdges.Add((door.connectedZoneA, door.connectedZoneB, door));
                }
                else if (bIn && !aIn)
                {
                    candidateEdges.Add((door.connectedZoneB, door.connectedZoneA, door));
                }
            }

            if (candidateEdges.Count == 0)
            {
                // Si el usuario no conectó puertas explícitas en el Inspector, agregamos otra zona de la lista
                foreach (ZoneRoomNode z in mapZones)
                {
                    if (!activeZonesThisLevel.Contains(z))
                    {
                        activeZonesThisLevel.Add(z);
                        break;
                    }
                }
                continue;
            }

            var chosenEdge = candidateEdges[UnityEngine.Random.Range(0, candidateEdges.Count)];
            ZoneRoomNode newZone = chosenEdge.toZone;
            ExitDoorController connectingDoor = chosenEdge.door;

            bool makeFreePassage = (UnityEngine.Random.value < freeOpenConnectionChance);
            int doorID = (connectingDoor.doorID != 0) ? connectingDoor.doorID : (newZone.zoneIndex + 10);
            string doorTitle = $"Puerta {newZone.zoneDisplayName}";
            Color doorColor = doorKeyPalette[colorIndex % (doorKeyPalette.Length - 1)];
            colorIndex++;

            connectingDoor.ConfigurarPuertaParaNivel(
                doorID,
                doorTitle,
                doorColor,
                totalKeyPiecesRequired,
                false,
                makeFreePassage);

            // Si la puerta NO es de paso libre, repartimos sus 3 piezas de llave en cualquiera de las zonas YA accesibles
            if (!makeFreePassage)
            {
                RepartirPiezasDeLlaveEnZonasAccesibles(
                    doorID,
                    $"Key Piece ({newZone.zoneDisplayName})",
                    doorColor,
                    activeZonesThisLevel,
                    usedKeyPositions);
            }

            activeZonesThisLevel.Add(newZone);
        }

        // 3. Configurar la Puerta de Salida Final ("Exit") y repartir sus 3 llaves en el conjunto de zonas activas
        ExitDoorController finalDoor = BuscarPuertaDeSalidaParaZonasActivas();
        if (finalDoor != null)
        {
            exitDoor = finalDoor;
            int exitID = 99;
            Color finalGoldColor = doorKeyPalette[doorKeyPalette.Length - 1];

            finalDoor.ConfigurarPuertaParaNivel(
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
    }

    ExitDoorController BuscarPuertaDeSalidaParaZonasActivas()
    {
        foreach (ExitDoorController door in allMapDoors)
        {
            if (door != null && door.isFinalExitDoor)
            {
                return door;
            }
        }
        return exitDoor;
    }

    /// <summary>
    /// Coloca las 3 piezas de una puerta dentro de cualquiera de las zonas que el jugador ya puede visitar,
    /// asegurando que nunca aparezcan en una zona bloqueada.
    /// </summary>
    void RepartirPiezasDeLlaveEnZonasAccesibles(
        int doorID,
        string keyLabel,
        Color keyColor,
        List<ZoneRoomNode> accessibleZones,
        List<Vector3> usedPositions)
    {
        for (int i = 0; i < totalKeyPiecesRequired; i++)
        {
            GameObject keyObj = ObtenerLlaveInactivaDelPool();
            if (keyObj == null) break;

            ZoneRoomNode chosenZone = accessibleZones[UnityEngine.Random.Range(0, accessibleZones.Count)];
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
            }
        }
    }

    void ConfigurarNivelSimpleEnUnaZona()
    {
        if (playerTransform != null)
        {
            PlayerPrototypeController playerCtrl = playerTransform.GetComponent<PlayerPrototypeController>();
            if (playerCtrl != null)
            {
                playerCtrl.PrepararJugadorParaNuevoNivel(playerTransform.position, totalKeyPiecesRequired);
            }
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

    /// <summary>
    /// Cuando el jugador abre la puerta de Salida Final ("Exit"), avanza al siguiente nivel (subiendo zonas hasta 6)
    /// o declara la Victoria final si endlessLevelProgression está desmarcado.
    /// </summary>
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

    /// <summary>
    /// Coloca la onda visual exactamente en la coordenada de los pies calculada por EnemyBlindAI.
    /// </summary>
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

        // Si la zona tiene puntos personalizados asignados en el Inspector, probamos primero con ellos
        if (zone.customSpawnPoints != null && zone.customSpawnPoints.Length > 0)
        {
            for (int i = 0; i < zone.customSpawnPoints.Length; i++)
            {
                Transform pt = zone.customSpawnPoints[UnityEngine.Random.Range(0, zone.customSpawnPoints.Length)];
                if (pt != null && NavMesh.SamplePosition(pt.position, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
                {
                    if (EstaSeparadoDeOtrasLlaves(hit.position, usedPositions))
                    {
                        result = hit.position;
                        return true;
                    }
                }
            }
        }

        for (int attempt = 0; attempt < MAX_NAVMESH_SEARCH_ATTEMPTS; attempt++)
        {
            Vector2 rndCircle = UnityEngine.Random.insideUnitCircle * zone.zoneRadius;
            Vector3 candidate = zone.transform.position + new Vector3(rndCircle.x, 0f, rndCircle.y);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
            {
                if (Vector3.Distance(hit.position, playerPos) >= 3f && EstaSeparadoDeOtrasLlaves(hit.position, usedPositions))
                {
                    result = hit.position;
                    return true;
                }
            }
        }

        return EncontrarPuntoCaminableValido(out result, zone.transform);
    }

    bool EstaSeparadoDeOtrasLlaves(Vector3 pos, List<Vector3> usedPositions)
    {
        foreach (Vector3 used in usedPositions)
        {
            if (Vector3.Distance(pos, used) < MIN_SEPARATION_BETWEEN_KEYS) return false;
        }
        return true;
    }

    bool EncontrarPuntoCaminableValido(out Vector3 result, Transform preferredCenter)
    {
        Vector3 playerPos = playerTransform != null ? playerTransform.position : Vector3.zero;

        for (int attempt = 0; attempt < MAX_NAVMESH_SEARCH_ATTEMPTS; attempt++)
        {
            Vector3 searchCenter = playerPos;

            if (preferredCenter != null)
            {
                searchCenter = preferredCenter.position;
            }
            else if (activeZonesThisLevel.Count > 0)
            {
                ZoneRoomNode randomActiveZone = activeZonesThisLevel[UnityEngine.Random.Range(0, activeZonesThisLevel.Count)];
                if (randomActiveZone != null) searchCenter = randomActiveZone.transform.position;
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