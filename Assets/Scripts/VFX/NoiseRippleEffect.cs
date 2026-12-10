using System.Collections;
using UnityEngine;

/// <summary>
/// Controla el efecto visual de onda expansiva sobre el suelo que representa la propagación
/// sonora de los pasos de un enemigo en la oscuridad. Utiliza MaterialUtility para evitar
/// duplicación de código y se recicla mediante Object Pool.
/// </summary>
public class NoiseRippleEffect : MonoBehaviour
{
    #region Constantes

    private const float FLAT_HEIGHT_SCALE = 0.012f;
    private const float INITIAL_HORIZONTAL_SCALE = 0.25f;
    private const string CUSTOM_RIPPLE_NAME = "FootstepNoiseRipple_CustomPooled";
    private const string DEFAULT_RIPPLE_NAME = "FootstepNoiseRipple_Pooled";

    #endregion

    #region Configuración en Inspector

    [Header("Apariencia Visual")]
    [Tooltip("Material base opcional para el efecto de onda.")]
    public Material customRippleMaterial;

    [Tooltip("Textura opcional aplicada al material de la onda.")]
    public Texture customRippleTexture;

    [Tooltip("Color asignado a la onda durante el estado de patrullaje.")]
    public Color patrolRippleColor = new Color(0f, 0.92f, 1f, 1f);

    [Tooltip("Color asignado a la onda durante el estado de persecución.")]
    public Color chaseRippleColor = new Color(1f, 0.22f, 0.35f, 1f);

    #endregion

    #region Estado Interno

    private Renderer meshRenderer;
    private Material runtimeMaterial;
    private Coroutine rippleCoroutine;

    #endregion

    #region Fábrica de Instancias para Object Pool

    /// <summary>
    /// Instancia un objeto de onda a partir de un prefab personalizado o de una primitiva temporal,
    /// elimina colisionadores y configura su material en tiempo de ejecución.
    /// </summary>
    public static NoiseRippleEffect CreateRippleInstance(
        Transform parent,
        GameObject customPrefab,
        Material inspectorMaterial,
        Texture inspectorTexture,
        Color patrolColor,
        Color chaseColor)
    {
        GameObject rippleObj;
        if (customPrefab != null)
        {
            rippleObj = Instantiate(customPrefab, parent);
            rippleObj.name = CUSTOM_RIPPLE_NAME;
        }
        else
        {
            rippleObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rippleObj.name = DEFAULT_RIPPLE_NAME;
            rippleObj.transform.SetParent(parent);
        }

        // Eliminación de colisionadores para evitar interferencias con física y Raycasts
        Collider[] colliders = rippleObj.GetComponentsInChildren<Collider>();
        foreach (Collider col in colliders)
        {
            Destroy(col);
        }

        NoiseRippleEffect effect = rippleObj.GetComponent<NoiseRippleEffect>();
        if (effect == null)
        {
            effect = rippleObj.AddComponent<NoiseRippleEffect>();
        }

        effect.customRippleMaterial = inspectorMaterial;
        effect.customRippleTexture = inspectorTexture;
        effect.patrolRippleColor = patrolColor;
        effect.chaseRippleColor = chaseColor;
        effect.InitializeMaterial();

        return effect;
    }

    #endregion

    #region Configuración y Animación

    /// <summary>
    /// Crea la instancia de material en tiempo de ejecución y aplica textura y color base.
    /// </summary>
    public void InitializeMaterial()
    {
        meshRenderer = GetComponentInChildren<Renderer>();
        if (meshRenderer == null) return;

        runtimeMaterial = MaterialUtility.CreateRuntimeMaterial(customRippleMaterial);
        MaterialUtility.ApplyTexture(runtimeMaterial, customRippleTexture);
        MaterialUtility.ApplyColor(runtimeMaterial, patrolRippleColor);

        meshRenderer.material = runtimeMaterial;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
    }

    /// <summary>
    /// Activa la onda en la posición especificada y ejecuta la corrutina de expansión y desvanecimiento.
    /// </summary>
    public void PlayRipple(Vector3 groundFootPosition, float duration, float maxHorizontalScale, bool isChasing)
    {
        transform.position = groundFootPosition;
        transform.localScale = new Vector3(INITIAL_HORIZONTAL_SCALE, FLAT_HEIGHT_SCALE, INITIAL_HORIZONTAL_SCALE);
        gameObject.SetActive(true);

        if (rippleCoroutine != null) StopCoroutine(rippleCoroutine);
        rippleCoroutine = StartCoroutine(ExpandAndFadeRoutine(duration, maxHorizontalScale, isChasing));
    }

    private IEnumerator ExpandAndFadeRoutine(float duration, float maxScale, bool isChasing)
    {
        Color startColor = isChasing ? chaseRippleColor : patrolRippleColor;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float progress = elapsed / duration;

            float currentScale = Mathf.Lerp(INITIAL_HORIZONTAL_SCALE, maxScale, progress);
            transform.localScale = new Vector3(currentScale, FLAT_HEIGHT_SCALE, currentScale);

            Color fadedColor = Color.Lerp(startColor, Color.black, progress);
            MaterialUtility.ApplyColor(runtimeMaterial, fadedColor);

            yield return null;
        }

        gameObject.SetActive(false);
    }

    #endregion
}
