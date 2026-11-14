using System.Collections;
using UnityEngine;

/// <summary>
/// Efecto visual de onda en el piso que simula el rastro auditivo de los pasos de un enemigo en la oscuridad.
/// Permite personalizar su Material, Textura y Color (por defecto Azul Cyan) desde el Inspector,
/// y se posiciona exactamente al ras de los pies del enemigo en vez del centro de su cuerpo.
/// </summary>
public class NoiseRippleEffect : MonoBehaviour
{
    // --- Constantes de grosor y escala inicial para evitar "magic numbers" ---
    private const float FLAT_HEIGHT_SCALE = 0.012f;
    private const float INITIAL_HORIZONTAL_SCALE = 0.25f;

    [Header("Apariencia Personalizable en el Inspector")]
    [Tooltip("Material opcional para la onda (si se deja vacío, crea un material Unlit automáticamente).")]
    public Material customRippleMaterial;
    [Tooltip("Textura opcional para el aro de la onda.")]
    public Texture customRippleTexture;
    [Tooltip("Color de las ondas cuando el enemigo camina en Patrulla (Azul Cyan por defecto).")]
    public Color patrolRippleColor = new Color(0f, 0.92f, 1f, 1f);
    [Tooltip("Color de las ondas cuando el enemigo corre en Persecución.")]
    public Color chaseRippleColor = new Color(1f, 0.22f, 0.35f, 1f);

    private Renderer meshRenderer;
    private Material runtimeMaterial;
    private Coroutine rippleCoroutine;

    /// <summary>
    /// Crea o clona una instancia para el Object Pool usando un Prefab personalizado (si se asignó en el Inspector)
    /// o generando un disco plano por defecto, y le aplica el Material/Textura/Color configurados.
    /// </summary>
    public static NoiseRippleEffect CreateRippleInstance(
        Transform parent,
        GameObject customPrefab,
        Material inspectorMaterial,
        Texture inspectorTexture,
        Color patrolCyanColor,
        Color chaseAlertColor)
    {
        GameObject rippleObj;

        if (customPrefab != null)
        {
            rippleObj = Instantiate(customPrefab, parent);
            rippleObj.name = "FootstepNoiseRipple_CustomPooled";
        }
        else
        {
            rippleObj = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rippleObj.name = "FootstepNoiseRipple_Pooled";
            rippleObj.transform.SetParent(parent);
        }

        // Quitamos cualquier Collider para que nunca estorbe al jugador ni a los Raycasts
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
        effect.patrolRippleColor = patrolCyanColor;
        effect.chaseRippleColor = chaseAlertColor;
        effect.ConfigurarMaterial();

        return effect;
    }

    /// <summary>
    /// Inicializa el Material (usando el asignado en el Inspector o creando uno Unlit) y le aplica la textura y color.
    /// </summary>
    public void ConfigurarMaterial()
    {
        meshRenderer = GetComponentInChildren<Renderer>();
        if (meshRenderer == null) return;

        if (customRippleMaterial != null)
        {
            runtimeMaterial = new Material(customRippleMaterial);
        }
        else
        {
            Shader unlitShader = Shader.Find("Unlit/Color");
            if (unlitShader == null)
            {
                unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (unlitShader == null)
            {
                unlitShader = Shader.Find("Standard");
            }
            runtimeMaterial = new Material(unlitShader);
        }

        if (customRippleTexture != null)
        {
            runtimeMaterial.mainTexture = customRippleTexture;
            if (runtimeMaterial.HasProperty("_BaseMap"))
            {
                runtimeMaterial.SetTexture("_BaseMap", customRippleTexture);
            }
        }

        AplicarColorAlMaterial(patrolRippleColor);
        meshRenderer.material = runtimeMaterial;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
    }

    /// <summary>
    /// Activa la onda desde el Object Pool en la coordenada exacta de los pies del enemigo.
    /// </summary>
    public void PlayRipple(Vector3 groundFootPosition, float duration, float maxHorizontalScale, bool isChasing)
    {
        transform.position = groundFootPosition;
        transform.localScale = new Vector3(INITIAL_HORIZONTAL_SCALE, FLAT_HEIGHT_SCALE, INITIAL_HORIZONTAL_SCALE);
        gameObject.SetActive(true);

        if (rippleCoroutine != null)
        {
            StopCoroutine(rippleCoroutine);
        }
        rippleCoroutine = StartCoroutine(RutinaExpansion(duration, maxHorizontalScale, isChasing));
    }

    IEnumerator RutinaExpansion(float duration, float maxScale, bool isChasing)
    {
        Color startColor = isChasing ? chaseRippleColor : patrolRippleColor;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duration;

            float currentScale = Mathf.Lerp(INITIAL_HORIZONTAL_SCALE, maxScale, t);
            transform.localScale = new Vector3(currentScale, FLAT_HEIGHT_SCALE, currentScale);

            Color fadedColor = Color.Lerp(startColor, Color.black, t);
            AplicarColorAlMaterial(fadedColor);

            yield return null;
        }

        gameObject.SetActive(false);
    }

    void AplicarColorAlMaterial(Color c)
    {
        if (runtimeMaterial == null) return;

        runtimeMaterial.color = c;
        if (runtimeMaterial.HasProperty("_BaseColor"))
        {
            runtimeMaterial.SetColor("_BaseColor", c);
        }
        if (runtimeMaterial.HasProperty("_Color"))
        {
            runtimeMaterial.SetColor("_Color", c);
        }
    }
}