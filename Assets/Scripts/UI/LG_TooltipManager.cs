using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Gestor reutilizable de avisos emergentes (tooltips) en Canvas mediante TextMeshPro.
/// Permite mostrar mensajes persistentes o temporales con auto-ocultamiento.
/// </summary>
public class LG_TooltipManager : MonoBehaviour
{
    #region Singleton

    /// <summary>Instancia activa del gestor de tooltips en la escena.</summary>
    public static LG_TooltipManager Instance { get; private set; }

    #endregion

    #region Configuración en Inspector

    [Tooltip("Componente TextMeshProUGUI destinado a mostrar mensajes emergentes.")]
    [SerializeField] private TextMeshProUGUI tooltipText;

    #endregion

    #region Estado Interno

    private Coroutine hideCoroutine;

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
        HideTooltip();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    #endregion

    #region API Pública

    /// <summary>Muestra un mensaje persistente hasta que se invoque HideTooltip.</summary>
    public void ShowTooltip(string message)
    {
        if (tooltipText == null) return;

        StopPendingHide();
        tooltipText.text = message;
        tooltipText.gameObject.SetActive(true);
    }

    /// <summary>Muestra un mensaje durante el tiempo especificado en segundos y luego lo oculta.</summary>
    public void ShowTooltipTemporary(string message, float durationSeconds)
    {
        if (tooltipText == null) return;

        ShowTooltip(message);
        hideCoroutine = StartCoroutine(HideAfterDelayRoutine(durationSeconds));
    }

    /// <summary>Oculta inmediatamente el mensaje emergente activo.</summary>
    public void HideTooltip()
    {
        StopPendingHide();
        if (tooltipText != null)
        {
            tooltipText.text = string.Empty;
            tooltipText.gameObject.SetActive(false);
        }
    }

    #endregion

    #region Corrutinas Internas

    private void StopPendingHide()
    {
        if (hideCoroutine != null)
        {
            StopCoroutine(hideCoroutine);
            hideCoroutine = null;
        }
    }

    private IEnumerator HideAfterDelayRoutine(float delay)
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0f, delay));
        HideTooltip();
    }

    #endregion
}
