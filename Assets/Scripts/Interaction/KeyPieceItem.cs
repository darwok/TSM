using UnityEngine;

/// <summary>
/// Componente que identifica una pieza de llave coleccionable y su vínculo con una puerta específica.
/// Se inicializa dinámicamente al activarse desde el Object Pool.
/// </summary>
public class KeyPieceItem : MonoBehaviour
{
    #region Constantes

    private const string KEY_PIECE_TAG = "KeyPiece";

    #endregion

    #region Datos de la Pieza de Llave

    [Header("Identificación de la Pieza")]
    [Tooltip("Identificador numérico de la puerta que desbloquea esta pieza de llave.")]
    public int targetDoorID = 0;

    [Tooltip("Etiqueta descriptiva mostrada en el indicador de proximidad en pantalla.")]
    public string keyDisplayName = "Key Piece";

    [Tooltip("Color visual asociado a la pieza y al contorno de su puerta correspondiente.")]
    public Color keyColor = new Color(1f, 0.85f, 0.2f, 1f);

    #endregion

    #region Configuración

    /// <summary>
    /// Asigna los metadatos de identificación y actualiza el material visual de la pieza al salir del pool.
    /// </summary>
    public void ConfigurePiece(int doorID, string displayName, Color color, Material baseMaterial = null)
    {
        targetDoorID = doorID;
        keyDisplayName = displayName;
        keyColor = color;
        gameObject.tag = KEY_PIECE_TAG;

        Renderer itemRenderer = GetComponentInChildren<Renderer>();
        if (itemRenderer != null)
        {
            if (baseMaterial != null)
            {
                itemRenderer.material = MaterialUtility.CreateRuntimeMaterial(baseMaterial);
            }
            MaterialUtility.ApplyColor(itemRenderer.material, color);
        }
    }

    #endregion
}
