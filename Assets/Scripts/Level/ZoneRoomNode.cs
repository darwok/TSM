using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Nodo lógico que representa una zona o habitación del mapa dentro del grafo de niveles.
/// Define el radio aproximado de aparición sobre el NavMesh, el punto de inicio del jugador
/// y la lista de puertas conectadas a esta zona.
/// </summary>
public class ZoneRoomNode : MonoBehaviour
{
    #region Constantes

    private const float DEFAULT_PLAYER_SPAWN_HEIGHT_OFFSET = 1.05f;
    private static readonly Color GIZMO_ZONE_COLOR = new Color(0f, 0.9f, 1f, 0.35f);

    #endregion

    #region Configuración en Inspector

    [Header("Identificación de la Zona")]
    [Tooltip("Índice numérico identificador de la zona dentro del mapa.")]
    public int zoneIndex = 0;

    [Tooltip("Nombre descriptivo de la zona mostrado en indicadores y registros.")]
    public string zoneDisplayName = "Zona 1";

    [Header("Dimensiones y Puntos de Aparición")]
    [Tooltip("Radio aproximado en metros para muestreo de llaves, suministros y enemigos sobre el NavMesh.")]
    public float zoneRadius = 9f;

    [Tooltip("Punto de aparición del jugador cuando esta zona es seleccionada como inicio de nivel.")]
    public Transform playerSpawnPoint;

    [Tooltip("Puntos opcionales predefinidos para aparición de piezas de llave dentro de la zona.")]
    public Transform[] customSpawnPoints;

    [Header("Conexiones")]
    [Tooltip("Puertas asociadas a los accesos o salidas de esta zona.")]
    public List<ExitDoorController> connectedDoors = new List<ExitDoorController>();

    #endregion

    #region Consultas y Visualización

    /// <summary>
    /// Devuelve la coordenada de aparición del jugador en esta zona, o el centro elevado si no hay punto asignado.
    /// </summary>
    public Vector3 GetPlayerSpawnPosition()
    {
        if (playerSpawnPoint != null)
        {
            return playerSpawnPoint.position;
        }
        return transform.position + Vector3.up * DEFAULT_PLAYER_SPAWN_HEIGHT_OFFSET;
    }

    /// <summary>
    /// Dibuja en el editor el radio aproximado de cobertura de la zona al seleccionarla.
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = GIZMO_ZONE_COLOR;
        Gizmos.DrawWireSphere(transform.position, zoneRadius);
    }

    #endregion
}
