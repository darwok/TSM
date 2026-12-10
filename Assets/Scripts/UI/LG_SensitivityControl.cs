using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controlador del slider de sensibilidad de cámara en el menú de pausa.
/// Persiste el multiplicador en PlayerPrefs y lo expone mediante CurrentMultiplier
/// para ser consumido directamente por PlayerPrototypeController.
/// </summary>
public class LG_SensitivityControl : MonoBehaviour
{
    #region Constantes

    private const float MIN_MULTIPLIER = 0.1f;
    private const float MAX_MULTIPLIER = 3.0f;
    private const float DEFAULT_MULTIPLIER = 1.0f;
    private const string PREF_MOUSE_SENS = "Pref_MouseSens";

    #endregion

    #region Estado Global

    /// <summary>Multiplicador de sensibilidad de cámara activo en tiempo real.</summary>
    public static float CurrentMultiplier { get; private set; } = DEFAULT_MULTIPLIER;

    #endregion

    #region Configuración en Inspector

    [Header("Control de Interfaz")]
    [Tooltip("Slider encargado de modificar el multiplicador de sensibilidad del mouse.")]
    [SerializeField] private Slider sensitivitySlider;

    #endregion

    #region Ciclo de Vida Unity

    private void Awake()
    {
        CurrentMultiplier = Mathf.Clamp(PlayerPrefs.GetFloat(PREF_MOUSE_SENS, DEFAULT_MULTIPLIER), MIN_MULTIPLIER, MAX_MULTIPLIER);
    }

    private void Start()
    {
        if (sensitivitySlider == null) return;

        sensitivitySlider.minValue = MIN_MULTIPLIER;
        sensitivitySlider.maxValue = MAX_MULTIPLIER;
        sensitivitySlider.SetValueWithoutNotify(CurrentMultiplier);
        sensitivitySlider.onValueChanged.AddListener(SetSensitivityMultiplier);
    }

    private void OnDestroy()
    {
        if (sensitivitySlider != null)
        {
            sensitivitySlider.onValueChanged.RemoveListener(SetSensitivityMultiplier);
        }
    }

    #endregion

    #region API Pública

    /// <summary>Actualiza el multiplicador de sensibilidad y lo guarda en PlayerPrefs.</summary>
    public void SetSensitivityMultiplier(float newValue)
    {
        CurrentMultiplier = Mathf.Clamp(newValue, MIN_MULTIPLIER, MAX_MULTIPLIER);
        PlayerPrefs.SetFloat(PREF_MOUSE_SENS, CurrentMultiplier);
        PlayerPrefs.Save();
    }

    #endregion
}
