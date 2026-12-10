using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Utilidad especializada en muestreo de posiciones navegables sobre el NavMesh.
/// Aplica muestreo de máxima separación (best-candidate) para evitar agrupamiento de llaves
/// y restringe la aparición de entidades exclusivamente a las zonas activas del nivel.
/// </summary>
public static class NavMeshSpawnUtility
{
    #region Constantes de Muestreo

    private const int MAX_SEARCH_ATTEMPTS = 60;
    private const float NAVMESH_SAMPLE_RADIUS = 5f;
    private const float MIN_ZONE_RADIUS = 2f;
    private const float ZONE_RADIUS_TOLERANCE_MULTIPLIER = 1.15f;
    private const float SINGLE_ZONE_MIN_DIST_FACTOR = 0.7f;

    #endregion

    #region Búsqueda de Posiciones en Zonas

    /// <summary>
    /// Busca una posición válida en el NavMesh dentro del radio de la zona especificada,
    /// maximizando la distancia mínima respecto a las posiciones ya ocupadas por otras llaves.
    /// </summary>
    public static bool TryFindKeyPositionInZone(
        ZoneRoomNode zone,
        Vector3 playerPosition,
        List<Vector3> occupiedPositions,
        float minSeparationBetweenKeys,
        float minDistanceFromPlayer,
        out Vector3 result)
    {
        result = Vector3.zero;
        if (zone == null) return false;

        bool hasBestCandidate = false;
        Vector3 bestCandidate = Vector3.zero;
        float bestMinDistToKeys = -1f;

        // 1. Evaluación de puntos de aparición predefinidos en la zona
        if (zone.customSpawnPoints != null && zone.customSpawnPoints.Length > 0)
        {
            foreach (Transform spawnPoint in zone.customSpawnPoints)
            {
                if (spawnPoint == null) continue;

                if (NavMesh.SamplePosition(spawnPoint.position, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
                {
                    if (Vector3.Distance(hit.position, playerPosition) < minDistanceFromPlayer && occupiedPositions.Count > 0)
                        continue;

                    float minDist = GetMinimumDistanceToPoints(hit.position, occupiedPositions);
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

        // 2. Muestreo aleatorio uniforme en el área circular de la zona buscando máxima separación
        float sampleRadius = Mathf.Max(MIN_ZONE_RADIUS, zone.zoneRadius);
        for (int attempt = 0; attempt < MAX_SEARCH_ATTEMPTS; attempt++)
        {
            Vector2 direction = Random.insideUnitCircle.normalized;
            if (direction == Vector2.zero) direction = Vector2.right;

            float distance = Mathf.Sqrt(Random.value) * sampleRadius;
            Vector3 candidate = zone.transform.position + new Vector3(direction.x * distance, 0f, direction.y * distance);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
            {
                Vector3 horizontalHit = new Vector3(hit.position.x, zone.transform.position.y, hit.position.z);
                if (Vector3.Distance(horizontalHit, zone.transform.position) > sampleRadius * ZONE_RADIUS_TOLERANCE_MULTIPLIER)
                    continue;

                if (Vector3.Distance(hit.position, playerPosition) < minDistanceFromPlayer)
                    continue;

                float minDist = GetMinimumDistanceToPoints(hit.position, occupiedPositions);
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

        // 3. Respaldo en el centro navegable de la misma zona
        if (NavMesh.SamplePosition(zone.transform.position, out NavMeshHit fallbackHit, sampleRadius, NavMesh.AllAreas))
        {
            result = fallbackHit.position;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Encuentra una posición navegable válida para enemigos o suministros dentro de las zonas activas
    /// del nivel o alrededor de un centro de referencia específico.
    /// </summary>
    public static bool TryFindWalkablePosition(
        IReadOnlyList<ZoneRoomNode> activeZones,
        Transform[] fallbackCenters,
        Transform preferredCenter,
        Vector3 playerPosition,
        float minDistanceFromPlayer,
        float maxDistanceFromPlayer,
        out Vector3 result)
    {
        // Prioridad 1: muestreo acotado exclusivamente a las zonas activas del nivel actual
        if (preferredCenter == null && activeZones != null && activeZones.Count > 0)
        {
            for (int attempt = 0; attempt < MAX_SEARCH_ATTEMPTS; attempt++)
            {
                ZoneRoomNode randomZone = activeZones[Random.Range(0, activeZones.Count)];
                if (randomZone == null) continue;

                float radius = Mathf.Max(MIN_ZONE_RADIUS, randomZone.zoneRadius);
                Vector2 randomCircle = Random.insideUnitCircle * radius;
                Vector3 candidate = randomZone.transform.position + new Vector3(randomCircle.x, 0f, randomCircle.y);

                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
                {
                    float effectiveMinDist = (activeZones.Count == 1)
                        ? Mathf.Min(minDistanceFromPlayer, radius * SINGLE_ZONE_MIN_DIST_FACTOR)
                        : minDistanceFromPlayer;

                    if (Vector3.Distance(hit.position, playerPosition) >= effectiveMinDist)
                    {
                        result = hit.position;
                        return true;
                    }
                }
            }
        }

        // Prioridad 2: muestreo por anillo alrededor de un centro preferido o de respaldo
        for (int attempt = 0; attempt < MAX_SEARCH_ATTEMPTS; attempt++)
        {
            Vector3 searchCenter = playerPosition;
            if (preferredCenter != null)
            {
                searchCenter = preferredCenter.position;
            }
            else if (fallbackCenters != null && fallbackCenters.Length > 0)
            {
                Transform randomCenter = fallbackCenters[Random.Range(0, fallbackCenters.Length)];
                if (randomCenter != null) searchCenter = randomCenter.position;
            }

            Vector2 direction = Random.insideUnitCircle.normalized;
            if (direction == Vector2.zero) direction = Vector2.right;

            float randomDistance = Random.Range(minDistanceFromPlayer, maxDistanceFromPlayer);
            Vector3 candidatePoint = searchCenter + new Vector3(direction.x * randomDistance, 0f, direction.y * randomDistance);

            if (NavMesh.SamplePosition(candidatePoint, out NavMeshHit hit, NAVMESH_SAMPLE_RADIUS, NavMesh.AllAreas))
            {
                if (Vector3.Distance(hit.position, playerPosition) >= minDistanceFromPlayer)
                {
                    result = hit.position;
                    return true;
                }
            }
        }

        result = Vector3.zero;
        return false;
    }

    #endregion

    #region Funciones Auxiliares

    /// <summary>
    /// Calcula la distancia mínima entre una posición candidata y una lista de posiciones ya ocupadas.
    /// </summary>
    private static float GetMinimumDistanceToPoints(Vector3 position, List<Vector3> occupiedPositions)
    {
        if (occupiedPositions == null || occupiedPositions.Count == 0) return float.MaxValue;

        float minDistance = float.MaxValue;
        foreach (Vector3 occupied in occupiedPositions)
        {
            float distance = Vector3.Distance(position, occupied);
            if (distance < minDistance) minDistance = distance;
        }
        return minDistance;
    }

    #endregion
}
