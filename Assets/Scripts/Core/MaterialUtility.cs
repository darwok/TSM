using UnityEngine;

/// <summary>
/// Utilidad estática para la creación y actualización segura de materiales en tiempo de ejecución.
/// Centraliza la compatibilidad entre Built-in Render Pipeline y Universal Render Pipeline (URP)
/// evitando duplicación de código en puertas, llaves y efectos visuales.
/// </summary>
public static class MaterialUtility
{
    #region Constantes de Shaders y Propiedades

    private const string SHADER_UNLIT_COLOR = "Unlit/Color";
    private const string SHADER_URP_UNLIT = "Universal Render Pipeline/Unlit";
    private const string SHADER_STANDARD = "Standard";
    private const string PROP_BASE_COLOR = "_BaseColor";
    private const string PROP_COLOR = "_Color";
    private const string PROP_BASE_MAP = "_BaseMap";

    #endregion

    #region Creación y Configuración de Materiales

    /// <summary>
    /// Crea una instancia de material a partir de un material base opcional o utilizando un shader Unlit de respaldo.
    /// </summary>
    public static Material CreateRuntimeMaterial(Material baseMaterial = null)
    {
        if (baseMaterial != null)
        {
            return new Material(baseMaterial);
        }

        Shader fallbackShader = Shader.Find(SHADER_UNLIT_COLOR)
            ?? Shader.Find(SHADER_URP_UNLIT)
            ?? Shader.Find(SHADER_STANDARD);

        return new Material(fallbackShader);
    }

    /// <summary>
    /// Aplica un color al material contemplando tanto propiedades estándar (_Color) como URP (_BaseColor).
    /// </summary>
    public static void ApplyColor(Material material, Color color)
    {
        if (material == null) return;

        material.color = color;
        if (material.HasProperty(PROP_BASE_COLOR))
        {
            material.SetColor(PROP_BASE_COLOR, color);
        }
        if (material.HasProperty(PROP_COLOR))
        {
            material.SetColor(PROP_COLOR, color);
        }
    }

    /// <summary>
    /// Asigna una textura principal al material contemplando compatibilidad estándar y URP (_BaseMap).
    /// </summary>
    public static void ApplyTexture(Material material, Texture texture)
    {
        if (material == null || texture == null) return;

        material.mainTexture = texture;
        if (material.HasProperty(PROP_BASE_MAP))
        {
            material.SetTexture(PROP_BASE_MAP, texture);
        }
    }

    #endregion
}
