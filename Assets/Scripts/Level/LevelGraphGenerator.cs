using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Generador lógico de grafos de zonas, puertas y distribución de llaves sin bloqueos (anti-softlock).
/// Construye un árbol de expansión aleatorio acotado a la cantidad de zonas del nivel actual,
/// asigna una puerta Exit dedicada o fronteriza de forma dinámica y distribuye las piezas de llave
/// garantizando accesibilidad previa y máxima separación espacial.
/// </summary>
public class LevelGraphGenerator
{
    #region Constantes

    private const int FIRST_INTERMEDIATE_DOOR_ID = 10;
    private const int FINAL_EXIT_DOOR_ID = 99;
    private const float GUARANTEED_LOCK_CHANCE_THRESHOLD = 0.99f;
    private const float KEY_PIECE_GROUND_OFFSET_Y = 0.35f;
    private const string DEFAULT_DOOR_NAME = "Puerta";
    private const string EXIT_DOOR_NAME = "Exit";

    #endregion

    #region Estructura de Configuración y Resultado

    /// <summary>
    /// Parámetros necesarios para ejecutar la generación de un nivel multi-zona.
    /// </summary>
    public struct GenerationConfig
    {
        public int CurrentLevel;
        public int TargetZonesCount;
        public int KeysPerDoor;
        public float FreeOpenConnectionChance;
        public float MinSeparationBetweenKeys;
        public float MinKeyDistanceFromPlayer;
        public Color[] DoorKeyPalette;
        public Material CustomKeyPieceMaterial;
        public ExitDoorController DedicatedExitDoor;
        public List<ZoneRoomNode> MapZones;
        public List<ExitDoorController> AllMapDoors;
        public Func<GameObject> RequestInactiveKeyFromPool;
    }

    /// <summary>
    /// Resultado de la generación del nivel con la zona inicial, zonas activas y puerta de salida asignada.
    /// </summary>
    public struct GenerationResult
    {
        public ZoneRoomNode StartZone;
        public ExitDoorController LevelExitDoor;
        public List<ZoneRoomNode> ActiveZones;
    }

    #endregion

    #region Generación Principal de Nivel

    /// <summary>
    /// Ejecuta la restauración de puertas, selección de subgrafo conectado, configuración de puertas
    /// intermedias/Exit y distribución balanceada de llaves en las zonas accesibles.
    /// </summary>
    public GenerationResult GenerateLevel(GenerationConfig config, Action<Vector3> onPlacePlayer)
    {
        List<ZoneRoomNode> activeZones = new List<ZoneRoomNode>();
        List<Vector3> usedKeyPositions = new List<Vector3>();
        HashSet<ExitDoorController> usedTreeDoors = new HashSet<ExitDoorController>();

        // 1. Restaurar configuración original del Inspector y sellar todas las puertas
        foreach (ExitDoorController door in config.AllMapDoors)
        {
            if (door != null) door.SealForInactiveLevel();
        }

        // 2. Seleccionar zona de inicio aleatoria y posicionar al jugador
        ZoneRoomNode startZone = config.MapZones[UnityEngine.Random.Range(0, config.MapZones.Count)];
        activeZones.Add(startZone);
        Vector3 playerSpawnPos = startZone.GetPlayerSpawnPosition();
        onPlacePlayer?.Invoke(playerSpawnPos);

        // 3. Expandir árbol de zonas conectadas hasta alcanzar targetZonesCount
        int nextDoorID = FIRST_INTERMEDIATE_DOOR_ID;
        int colorIndex = 0;
        int lockedIntermediateDoorsCount = 0;

        while (activeZones.Count < config.TargetZonesCount)
        {
            List<(ZoneRoomNode fromZone, ZoneRoomNode toZone, ExitDoorController door)> candidateEdges =
                FindExpansionEdges(activeZones, config.MapZones, config.AllMapDoors, config.DedicatedExitDoor);

            if (candidateEdges.Count == 0)
            {
                Debug.LogWarning($"[LevelGraph] Expansión detenida en {activeZones.Count}/{config.TargetZonesCount} zonas por falta de puertas conectadas.");
                break;
            }

            var chosenEdge = candidateEdges[UnityEngine.Random.Range(0, candidateEdges.Count)];
            ZoneRoomNode newZone = chosenEdge.toZone;
            ExitDoorController connectingDoor = chosenEdge.door;
            usedTreeDoors.Add(connectingDoor);

            bool isLastStep = (activeZones.Count + 1 == config.TargetZonesCount);
            bool makeFreePassage = (UnityEngine.Random.value < config.FreeOpenConnectionChance);
            if (isLastStep && lockedIntermediateDoorsCount == 0 && config.FreeOpenConnectionChance < GUARANTEED_LOCK_CHANCE_THRESHOLD)
            {
                makeFreePassage = false;
            }

            int doorID = nextDoorID++;
            string doorTitle = ResolveIntermediateDoorTitle(connectingDoor, newZone);
            Color doorColor = GetIntermediateDoorColor(config.DoorKeyPalette, colorIndex++);

            connectingDoor.ConfigureForLevel(doorID, doorTitle, doorColor, config.KeysPerDoor, false, makeFreePassage);

            Debug.Log($"  [Nivel {config.CurrentLevel} Conexión] {chosenEdge.fromZone.zoneDisplayName} --('{connectingDoor.name}')--> {newZone.zoneDisplayName} ({(makeFreePassage ? "Paso Libre" : "Con Llave")})");

            if (!makeFreePassage)
            {
                lockedIntermediateDoorsCount++;
                DistributeKeyPiecesAcrossZones(
                    doorID,
                    $"Key Piece ({newZone.zoneDisplayName})",
                    doorColor,
                    activeZones,
                    playerSpawnPos,
                    usedKeyPositions,
                    config);
            }

            activeZones.Add(newZone);
        }

        // 4. Seleccionar la puerta de salida final (dedicada si su zona está activa, o fronteriza dinámica)
        ExitDoorController levelExitDoor = SelectLevelExitDoor(
            activeZones,
            config.MapZones,
            config.AllMapDoors,
            config.DedicatedExitDoor,
            usedTreeDoors,
            out bool convertedDynamically);

        if (levelExitDoor != null)
        {
            Color exitGoldColor = GetExitDoorColor(config.DoorKeyPalette);
            levelExitDoor.ConfigureForLevel(FINAL_EXIT_DOOR_ID, EXIT_DOOR_NAME, exitGoldColor, config.KeysPerDoor, true, false);

            DistributeKeyPiecesAcrossZones(
                FINAL_EXIT_DOOR_ID,
                "Key Piece (Exit)",
                exitGoldColor,
                activeZones,
                playerSpawnPos,
                usedKeyPositions,
                config);
        }
        else
        {
            Debug.LogError($"[Nivel {config.CurrentLevel}] No se encontró una puerta disponible para asignar como Exit.");
        }

        LogLevelSummary(config.CurrentLevel, activeZones, startZone, levelExitDoor, convertedDynamically, usedTreeDoors.Count);

        return new GenerationResult
        {
            StartZone = startZone,
            LevelExitDoor = levelExitDoor,
            ActiveZones = activeZones
        };
    }

    #endregion

    #region Resolución de Grafo y Puerta Exit

    /// <summary>
    /// Obtiene todas las aristas (puertas intermedias) que conectan una zona ya activa con una zona no visitada.
    /// </summary>
    private List<(ZoneRoomNode fromZone, ZoneRoomNode toZone, ExitDoorController door)> FindExpansionEdges(
        List<ZoneRoomNode> activeZones,
        List<ZoneRoomNode> mapZones,
        List<ExitDoorController> allMapDoors,
        ExitDoorController dedicatedExitDoor)
    {
        List<(ZoneRoomNode, ZoneRoomNode, ExitDoorController)> edges =
            new List<(ZoneRoomNode, ZoneRoomNode, ExitDoorController)>();

        foreach (ExitDoorController door in allMapDoors)
        {
            if (door == null || door == dedicatedExitDoor) continue;
            if (door.connectedZoneA == null || door.connectedZoneB == null) continue;
            if (!mapZones.Contains(door.connectedZoneA) || !mapZones.Contains(door.connectedZoneB)) continue;

            bool aVisited = activeZones.Contains(door.connectedZoneA);
            bool bVisited = activeZones.Contains(door.connectedZoneB);

            if (aVisited && !bVisited)
            {
                edges.Add((door.connectedZoneA, door.connectedZoneB, door));
            }
            else if (bVisited && !aVisited)
            {
                edges.Add((door.connectedZoneB, door.connectedZoneA, door));
            }
        }

        return edges;
    }

    /// <summary>
    /// Selecciona la puerta Exit del nivel priorizando la puerta Exit dedicada si su zona está activa;
    /// en caso contrario convierte dinámicamente una puerta fronteriza de la zona más alejada.
    /// </summary>
    private ExitDoorController SelectLevelExitDoor(
        List<ZoneRoomNode> activeZones,
        List<ZoneRoomNode> mapZones,
        List<ExitDoorController> allMapDoors,
        ExitDoorController dedicatedExitDoor,
        HashSet<ExitDoorController> usedTreeDoors,
        out bool convertedDynamically)
    {
        convertedDynamically = false;

        // Prioridad 1: puerta Exit dedicada cuando su zona contenedora participa en el nivel
        if (dedicatedExitDoor != null)
        {
            ZoneRoomNode dedicatedZone = GetOwningZone(dedicatedExitDoor, mapZones);
            if (dedicatedZone != null && activeZones.Contains(dedicatedZone))
            {
                return dedicatedExitDoor;
            }
        }

        // Prioridad 2: puerta fronteriza entre zona activa e inactiva (desde la última zona agregada hacia el inicio)
        for (int zIdx = activeZones.Count - 1; zIdx >= 0; zIdx--)
        {
            ZoneRoomNode targetZone = activeZones[zIdx];
            List<ExitDoorController> borderDoors = new List<ExitDoorController>();

            foreach (ExitDoorController door in allMapDoors)
            {
                if (door == null || door == dedicatedExitDoor || usedTreeDoors.Contains(door)) continue;

                bool touchesByFields = (door.connectedZoneA == targetZone || door.connectedZoneB == targetZone);
                bool touchesByList = (targetZone.connectedDoors != null && targetZone.connectedDoors.Contains(door));
                if (!touchesByFields && !touchesByList) continue;

                ZoneRoomNode otherZone = (door.connectedZoneA == targetZone)
                    ? door.connectedZoneB
                    : (door.connectedZoneB == targetZone ? door.connectedZoneA : null);

                if ((otherZone == null || !activeZones.Contains(otherZone)) && !borderDoors.Contains(door))
                {
                    borderDoors.Add(door);
                }
            }

            if (borderDoors.Count > 0)
            {
                convertedDynamically = true;
                return borderDoors[UnityEngine.Random.Range(0, borderDoors.Count)];
            }
        }

        // Prioridad 3: cualquier puerta no utilizada que toque alguna zona activa (sin usar Exit dedicada inactiva)
        List<ExitDoorController> unusedTouchingActive = new List<ExitDoorController>();
        foreach (ExitDoorController door in allMapDoors)
        {
            if (door == null || door == dedicatedExitDoor || usedTreeDoors.Contains(door)) continue;

            if (DoorTouchesAnyActiveZone(door, activeZones))
            {
                unusedTouchingActive.Add(door);
            }
        }

        if (unusedTouchingActive.Count > 0)
        {
            convertedDynamically = true;
            return unusedTouchingActive[UnityEngine.Random.Range(0, unusedTouchingActive.Count)];
        }

        return null;
    }

    /// <summary>
    /// Determina la zona propietaria de una puerta a partir de sus referencias o cercanía geométrica.
    /// </summary>
    public static ZoneRoomNode GetOwningZone(ExitDoorController door, List<ZoneRoomNode> mapZones)
    {
        if (door == null || mapZones == null || mapZones.Count == 0) return null;

        if (door.connectedZoneA != null && mapZones.Contains(door.connectedZoneA)) return door.connectedZoneA;
        if (door.connectedZoneB != null && mapZones.Contains(door.connectedZoneB)) return door.connectedZoneB;

        foreach (ZoneRoomNode zone in mapZones)
        {
            if (zone != null && zone.connectedDoors != null && zone.connectedDoors.Contains(door))
            {
                return zone;
            }
        }

        ZoneRoomNode nearest = null;
        float bestSqrDist = float.MaxValue;
        foreach (ZoneRoomNode zone in mapZones)
        {
            if (zone == null) continue;
            float sqrDist = Vector3.SqrMagnitude(zone.transform.position - door.transform.position);
            if (sqrDist < bestSqrDist)
            {
                bestSqrDist = sqrDist;
                nearest = zone;
            }
        }
        return nearest;
    }

    #endregion

    #region Distribución de Llaves y Utilidades

    /// <summary>
    /// Reparte las piezas de llave de una puerta mediante barajado sin repetición (round-robin)
    /// sobre las zonas accesibles y muestreo de máxima separación espacial.
    /// </summary>
    private void DistributeKeyPiecesAcrossZones(
        int doorID,
        string keyLabel,
        Color keyColor,
        List<ZoneRoomNode> accessibleZones,
        Vector3 playerSpawnPos,
        List<Vector3> usedPositions,
        GenerationConfig config)
    {
        if (accessibleZones == null || accessibleZones.Count == 0 || config.RequestInactiveKeyFromPool == null)
            return;

        List<ZoneRoomNode> shuffledZones = CreateShuffledCopy(accessibleZones);

        for (int i = 0; i < config.KeysPerDoor; i++)
        {
            GameObject keyObj = config.RequestInactiveKeyFromPool();
            if (keyObj == null)
            {
                Debug.LogWarning($"[LevelGraph] Reserva de llaves agotada al generar '{keyLabel}'.");
                break;
            }

            ZoneRoomNode chosenZone = shuffledZones[i % shuffledZones.Count];
            if (NavMeshSpawnUtility.TryFindKeyPositionInZone(
                chosenZone,
                playerSpawnPos,
                usedPositions,
                config.MinSeparationBetweenKeys,
                config.MinKeyDistanceFromPlayer,
                out Vector3 spawnPos))
            {
                usedPositions.Add(spawnPos);
                keyObj.transform.position = spawnPos + Vector3.up * KEY_PIECE_GROUND_OFFSET_Y;

                KeyPieceItem item = keyObj.GetComponent<KeyPieceItem>();
                if (item != null)
                {
                    item.ConfigurePiece(doorID, keyLabel, keyColor, config.CustomKeyPieceMaterial);
                }

                keyObj.SetActive(true);
                Debug.Log($"  -> Llave '{keyLabel}' #{i + 1} en [{chosenZone.zoneDisplayName}] pos={spawnPos}");
            }
            else
            {
                Debug.LogWarning($"[LevelGraph] Sin posición NavMesh válida en '{chosenZone.zoneDisplayName}' para '{keyLabel}'.");
            }
        }
    }

    private static List<ZoneRoomNode> CreateShuffledCopy(List<ZoneRoomNode> source)
    {
        List<ZoneRoomNode> copy = new List<ZoneRoomNode>(source);
        for (int i = copy.Count - 1; i > 0; i--)
        {
            int swapIndex = UnityEngine.Random.Range(0, i + 1);
            ZoneRoomNode temp = copy[i];
            copy[i] = copy[swapIndex];
            copy[swapIndex] = temp;
        }
        return copy;
    }

    private static bool DoorTouchesAnyActiveZone(ExitDoorController door, List<ZoneRoomNode> activeZones)
    {
        if ((door.connectedZoneA != null && activeZones.Contains(door.connectedZoneA)) ||
            (door.connectedZoneB != null && activeZones.Contains(door.connectedZoneB)))
        {
            return true;
        }

        foreach (ZoneRoomNode zone in activeZones)
        {
            if (zone.connectedDoors != null && zone.connectedDoors.Contains(door))
            {
                return true;
            }
        }
        return false;
    }

    private static string ResolveIntermediateDoorTitle(ExitDoorController door, ZoneRoomNode targetZone)
    {
        if (!string.IsNullOrEmpty(door.InitialDisplayName) &&
            door.InitialDisplayName != DEFAULT_DOOR_NAME &&
            door.InitialDisplayName != EXIT_DOOR_NAME)
        {
            return door.InitialDisplayName;
        }
        return $"Puerta {targetZone.zoneDisplayName}";
    }

    private static Color GetIntermediateDoorColor(Color[] palette, int index)
    {
        if (palette == null || palette.Length == 0) return Color.cyan;
        int usableLength = Mathf.Max(1, palette.Length - 1);
        return palette[index % usableLength];
    }

    private static Color GetExitDoorColor(Color[] palette)
    {
        if (palette == null || palette.Length == 0) return Color.yellow;
        return palette[palette.Length - 1];
    }

    private static void LogLevelSummary(
        int level,
        List<ZoneRoomNode> activeZones,
        ZoneRoomNode startZone,
        ExitDoorController exitDoor,
        bool convertedDynamically,
        int activeIntermediateCount)
    {
        List<string> zoneNames = new List<string>();
        foreach (ZoneRoomNode z in activeZones) zoneNames.Add(z.zoneDisplayName);

        string exitLabel = exitDoor != null
            ? $"{exitDoor.name} [Estado: {exitDoor.currentState}] ({(convertedDynamically ? "Exit dinámica" : "Exit dedicada")})"
            : "NINGUNA";

        Debug.Log(
            $"[Nivel {level}] Zonas activas ({activeZones.Count}): {string.Join(", ", zoneNames)} | " +
            $"Inicio: {startZone.zoneDisplayName} | Puerta Exit: {exitLabel} | Puertas intermedias: {activeIntermediateCount}");
    }

    #endregion
}
