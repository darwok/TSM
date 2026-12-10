using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controlador del panel de resumen entre niveles dentro del Canvas principal.
/// Muestra un desglose conciso de los resultados del nivel completado, reproduce el sonido
/// LevelSummary y permite al jugador continuar al siguiente nivel sin perder el estado de la partida.
/// </summary>
public class LevelSummaryController : MonoBehaviour
{
    #region Constantes

    private const float DEFAULT_FADE_DURATION = 0.25f;

    #endregion

    #region Configuración en Inspector

    [Header("Panel de Resumen")]
    [Tooltip("CanvasGroup del panel de resumen de nivel (puede estar oculto al inicio).")]
    [SerializeField] private CanvasGroup summaryPanelGroup;

    [Tooltip("Duración en segundos de la transición visual de aparición y cierre.")]
    [SerializeField] private float fadeDuration = DEFAULT_FADE_DURATION;

    [Header("Textos de Desglose (TextMeshPro)")]
    [Tooltip("Título principal del panel (ej. Nivel 1 Completado).")]
    [SerializeField] private TextMeshProUGUI titleText;

    [Tooltip("Texto con el resumen conciso de zonas, enemigos, llaves y bono.")]
    [SerializeField] private TextMeshProUGUI breakdownText;

    [Tooltip("Texto destacado para la puntuación total acumulada.")]
    [SerializeField] private TextMeshProUGUI totalScoreText;

    [Header("Botón de Continuación")]
    [Tooltip("Botón que cierra el resumen y carga el siguiente nivel.")]
    [SerializeField] private Button nextLevelButton;

    #endregion

    #region Estado Interno

    private Coroutine fadeCoroutine;

    #endregion

    #region Ciclo de Vida Unity

    private void Awake()
    {
        HideImmediate();

        if (nextLevelButton != null)
        {
            nextLevelButton.onClick.AddListener(HandleNextLevelClicked);
        }
    }

    private void OnEnable()
    {
        GameEvents.OnLevelSummaryRequested += HandleLevelSummaryRequested;
    }

    private void OnDisable()
    {
        GameEvents.OnLevelSummaryRequested -= HandleLevelSummaryRequested;
    }

    private void OnDestroy()
    {
        if (nextLevelButton != null)
        {
            nextLevelButton.onClick.RemoveListener(HandleNextLevelClicked);
        }
    }

    #endregion

    #region Gestión del Resumen

    private void HandleLevelSummaryRequested(LevelSummaryData data)
    {
        if (titleText != null)
        {
            titleText.text = $"NIVEL {data.CompletedLevel} COMPLETADO";
        }

        if (breakdownText != null)
        {
            breakdownText.text =
                $"Zonas activas: {data.ActiveZonesCount}\n" +
                $"Enemigos eliminados: {data.EnemiesDefeated} / {data.TotalEnemies}\n" +
                $"Llaves recolectadas: {data.KeysCollected}\n" +
                $"Bono de nivel: +{data.LevelBonusPoints} pts";
        }

        if (totalScoreText != null)
        {
            totalScoreText.text = $"PUNTAJE TOTAL: {data.TotalScore}";
        }

        SoundList.Instance?.PlaySound(AudioNames.LEVEL_SUMMARY);
        ShowPanel();
    }

    /// <summary>
    /// Oculta el panel de resumen y solicita al gestor de niveles iniciar el siguiente nivel.
    /// Puede conectarse también desde el evento OnClick del botón en el Inspector.
    /// </summary>
    public void HandleNextLevelClicked()
    {
        HideImmediate();
        EnemyAndAmmoPoolManager.Instance?.ProceedToNextLevel();
    }

    #endregion

    #region Animación del Panel

    private void ShowPanel()
    {
        if (summaryPanelGroup == null) return;

        summaryPanelGroup.gameObject.SetActive(true);
        summaryPanelGroup.interactable = true;
        summaryPanelGroup.blocksRaycasts = true;

        if (fadeCoroutine != null) StopCoroutine(fadeCoroutine);
        fadeCoroutine = StartCoroutine(FadeCanvasGroup(summaryPanelGroup, summaryPanelGroup.alpha, 1f, fadeDuration));
    }

    private void HideImmediate()
    {
        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
            fadeCoroutine = null;
        }

        if (summaryPanelGroup == null) return;

        summaryPanelGroup.alpha = 0f;
        summaryPanelGroup.interactable = false;
        summaryPanelGroup.blocksRaycasts = false;
        summaryPanelGroup.gameObject.SetActive(false);
    }

    private static IEnumerator FadeCanvasGroup(CanvasGroup group, float from, float to, float duration)
    {
        if (duration <= 0f)
        {
            group.alpha = to;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }
        group.alpha = to;
    }

    #endregion
}
