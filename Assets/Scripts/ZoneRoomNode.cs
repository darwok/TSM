using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Representa una Zona o Habitación del mapa (del 1 al 6) y un ítem de pieza de llave asociado a una puerta específica.
/// Permite diseñar tu propio blocking orgánico en el Editor (o usar el generador automático de prueba)
/// asegurando que las llaves de cada puerta se repartan en zonas accesibles sin provocar bloqueos (softlocks).
/// </summary>
public class ZoneRoomNode : MonoBehaviour
{
    [Header("Identificación de la Zona")]
    [Tooltip("Índice único de la zona (0 a 5 para las 6 zonas del mapa).")]
    public int zoneIndex = 0;
    [Tooltip("Nombre descriptivo de la zona para mostrar en los popups (ej. Zona 1 - Vestíbulo).")]
    public string zoneDisplayName = "Zona 1";

    [Header("Dimensiones y Puntos de Aparición")]
    [Tooltip("Radio aproximado de esta zona para spawnear llaves, munición y enemigos sobre el NavMesh.")]
    public float zoneRadius = 9f;
    [Tooltip("Punto donde aparece el jugador si el algoritmo elige esta zona como zona inicial.")]
    public Transform playerSpawnPoint;
    [Tooltip("Puntos opcionales dentro de esta zona donde pueden aparecer piezas de llave o munición.")]
    public Transform[] customSpawnPoints;

    [Header("Conexiones hacia Otras Zonas")]
    [Tooltip("Puertas o pasillos que conectan esta zona con sus zonas vecinas.")]
    public List<ExitDoorController> connectedDoors = new List<ExitDoorController>();

    /// <summary>
    /// Devuelve el punto de aparición del jugador en esta zona (o el centro de la zona si no se asignó uno).
    /// </summary>
    public Vector3 GetPlayerSpawnPosition()
    {
        if (playerSpawnPoint != null)
        {
            return playerSpawnPoint.position;
        }
        return transform.position + Vector3.up * 1.05f;
    }

    /// <summary>
    /// Dibuja en la ventana Scene el radio de la zona para facilitar el blocking del nivel.
    /// </summary>
    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0f, 0.9f, 1f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, zoneRadius);
    }
}

/// <summary>
/// Componente que identifica a qué puerta/zona pertenece cada pieza de llave en el piso.
/// Se asigna automáticamente a las piezas instanciadas desde el Pool.
/// </summary>
public class KeyPieceItem : MonoBehaviour
{
    [Header("Datos de la Pieza de Llave")]
    [Tooltip("ID de la puerta o zona que desbloquea esta pieza de llave.")]
    public int targetDoorID = 0;
    [Tooltip("Nombre de la puerta/zona que muestra el popup en pantalla (ej. Key Piece - Zona 4).")]
    public string keyDisplayName = "Key Piece";
    [Tooltip("Color identificador de esta llave (coincide con el contorno de la puerta que abre).")]
    public Color keyColor = new Color(1f, 0.85f, 0.2f, 1f);

    /// <summary>
    /// Configura los datos y el color visual de la pieza de llave al salir del Object Pool.
    /// </summary>
    public void ConfigurarPieza(int doorID, string displayName, Color color, Material customBaseMaterial = null)
    {
        targetDoorID = doorID;
        keyDisplayName = displayName;
        keyColor = color;
        gameObject.tag = "KeyPiece";

        Renderer rend = GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            if (customBaseMaterial != null)
            {
                rend.material = new Material(customBaseMaterial);
            }
            rend.material.color = color;
            if (rend.material.HasProperty("_BaseColor"))
            {
                rend.material.SetColor("_BaseColor", color);
            }
        }
    }
}