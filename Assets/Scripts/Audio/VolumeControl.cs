using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

/// <summary>
/// Controlador unificado de volúmenes del AudioMixer (Master, Music, SFX y Ambience).
/// Carga y persiste las preferencias del jugador mediante PlayerPrefs aplicando conversión
/// lineal a logarítmica en decibelios. Sustituye de forma consolidada a VolumeControl2.
/// </summary>
public class VolumeControl : MonoBehaviour
{
    #region Constantes

    private const float MIN_LINEAR_VOLUME = 0.0001f;
    private const float MAX_LINEAR_VOLUME = 1f;
    private const float DEFAULT_LINEAR_VOLUME = 0.75f;
    private const float DECIBEL_MULTIPLIER = 20f;

    private const string PREF_MASTER_VOL = "Pref_MasterVol";
    private const string PREF_MUSIC_VOL = "Pref_MusicVol";
    private const string PREF_SFX_VOL = "Pref_SFXVol";
    private const string PREF_AMBIENT_VOL = "Pref_AmbientVol";

    #endregion

    #region Configuración en Inspector

    [Header("Audio Mixer")]
    [Tooltip("Referencia al AudioMixer principal del proyecto (GameMixer).")]
    [SerializeField] private AudioMixer audioMixer;

    [Header("Parámetros Expuestos en el Mixer")]
    [Tooltip("Nombre exacto del parámetro expuesto para volumen general.")]
    [SerializeField] private string masterParam = "VolumeMaster";

    [Tooltip("Nombre exacto del parámetro expuesto para música de fondo.")]
    [SerializeField] private string musicParam = "VolumeMusic";

    [Tooltip("Nombre exacto del parámetro expuesto para efectos de sonido.")]
    [SerializeField] private string sfxParam = "VolumeSFX";

    [Tooltip("Nombre exacto del parámetro expuesto para sonido ambiental.")]
    [SerializeField] private string ambientParam = "VolumeAmbience";

    [Header("Sliders de Interfaz")]
    [Tooltip("Slider de volumen maestro.")]
    [SerializeField] private Slider masterSlider;

    [Tooltip("Slider de volumen de música.")]
    [SerializeField] private Slider musicSlider;

    [Tooltip("Slider de volumen de efectos de sonido (SFX).")]
    [SerializeField] private Slider sfxSlider;

    [Tooltip("Slider de volumen de ambiente.")]
    [SerializeField] private Slider ambientSlider;

    #endregion

    #region Ciclo de Vida Unity

    private void Start()
    {
        InitializeSlider(masterSlider, masterParam, PREF_MASTER_VOL, DEFAULT_LINEAR_VOLUME);
        InitializeSlider(musicSlider, musicParam, PREF_MUSIC_VOL, DEFAULT_LINEAR_VOLUME);
        InitializeSlider(sfxSlider, sfxParam, PREF_SFX_VOL, DEFAULT_LINEAR_VOLUME);
        InitializeSlider(ambientSlider, ambientParam, PREF_AMBIENT_VOL, DEFAULT_LINEAR_VOLUME);

        if (masterSlider != null) masterSlider.onValueChanged.AddListener(SetMasterVolume);
        if (musicSlider != null) musicSlider.onValueChanged.AddListener(SetMusicVolume);
        if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(SetSFXVolume);
        if (ambientSlider != null) ambientSlider.onValueChanged.AddListener(SetAmbientVolume);
    }

    private void OnDestroy()
    {
        if (masterSlider != null) masterSlider.onValueChanged.RemoveListener(SetMasterVolume);
        if (musicSlider != null) musicSlider.onValueChanged.RemoveListener(SetMusicVolume);
        if (sfxSlider != null) sfxSlider.onValueChanged.RemoveListener(SetSFXVolume);
        if (ambientSlider != null) ambientSlider.onValueChanged.RemoveListener(SetAmbientVolume);
    }

    #endregion

    #region API Pública de Volúmenes

    /// <summary>Actualiza y guarda el volumen maestro.</summary>
    public void SetMasterVolume(float value)
    {
        ApplyVolume(masterParam, value);
        SavePreference(PREF_MASTER_VOL, value);
    }

    /// <summary>Actualiza y guarda el volumen de música de fondo.</summary>
    public void SetMusicVolume(float value)
    {
        ApplyVolume(musicParam, value);
        SavePreference(PREF_MUSIC_VOL, value);
    }

    /// <summary>Actualiza y guarda el volumen de efectos de sonido.</summary>
    public void SetSFXVolume(float value)
    {
        ApplyVolume(sfxParam, value);
        SavePreference(PREF_SFX_VOL, value);
    }

    /// <summary>Actualiza y guarda el volumen de sonido ambiental.</summary>
    public void SetAmbientVolume(float value)
    {
        ApplyVolume(ambientParam, value);
        SavePreference(PREF_AMBIENT_VOL, value);
    }

    #endregion

    #region Utilidades Internas

    private void InitializeSlider(Slider slider, string paramName, string prefKey, float defaultValue)
    {
        float savedLinear = Mathf.Clamp(PlayerPrefs.GetFloat(prefKey, defaultValue), MIN_LINEAR_VOLUME, MAX_LINEAR_VOLUME);

        if (slider != null)
        {
            slider.minValue = MIN_LINEAR_VOLUME;
            slider.maxValue = MAX_LINEAR_VOLUME;
            slider.SetValueWithoutNotify(savedLinear);
        }

        ApplyVolume(paramName, savedLinear);
    }

    private void ApplyVolume(string parameter, float linearValue)
    {
        if (audioMixer == null || string.IsNullOrEmpty(parameter)) return;

        float clamped = Mathf.Clamp(linearValue, MIN_LINEAR_VOLUME, MAX_LINEAR_VOLUME);
        float decibels = Mathf.Log10(clamped) * DECIBEL_MULTIPLIER;
        audioMixer.SetFloat(parameter, decibels);
    }

    private static void SavePreference(string key, float value)
    {
        PlayerPrefs.SetFloat(key, value);
        PlayerPrefs.Save();
    }

    #endregion
}
