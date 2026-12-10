using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Gestor global persistente de audio basado en el patrón Singleton.
/// Administra la reproducción 2D, 3D posicional, selección aleatoria entre variantes
/// y transiciones suaves (fade-in y fade-out) mediante corrutinas en tiempo no escalado,
/// sin dependencias externas de plugins de tweening.
/// </summary>
public class SoundList : MonoBehaviour
{
    #region Constantes

    private const float DEFAULT_MIN_PITCH = 0.75f;
    private const float DEFAULT_MAX_PITCH = 1.25f;
    private const float MIN_VALID_PITCH = 0.1f;
    private const float DEFAULT_SPATIAL_MIN_DISTANCE = 2f;
    private const float DEFAULT_SPATIAL_MAX_DISTANCE = 20f;

    #endregion

    #region Singleton

    /// <summary>Instancia global activa del gestor de sonidos.</summary>
    public static SoundList Instance { get; private set; }

    #endregion

    #region Configuración en Inspector

    [Header("Catálogo de Clips")]
    [Tooltip("Lista de clips configurados con su nombre clave, volumen, tono y grupo de AudioMixer.")]
    [SerializeField] private Sound[] soundList;

    #endregion

    #region Estado Interno

    private readonly Dictionary<string, Sound> soundDictionary = new Dictionary<string, Sound>();
    private readonly Dictionary<string, Coroutine> activeFadeCoroutines = new Dictionary<string, Coroutine>();

    #endregion

    #region Ciclo de Vida Unity

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            InitializeSounds();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    #endregion

    #region Inicialización

    private void InitializeSounds()
    {
        soundDictionary.Clear();
        if (soundList == null) return;

        foreach (Sound sound in soundList)
        {
            if (sound == null || string.IsNullOrEmpty(sound.audioName)) continue;

            AudioSource source = gameObject.AddComponent<AudioSource>();
            sound.SetAudioSource(source);
            soundDictionary[sound.audioName] = sound;
        }
    }

    #endregion

    #region Reproducción 2D y Variación Aleatoria

    /// <summary>
    /// Reproduce un sonido registrado por su nombre clave.
    /// Utiliza Play() para pistas en bucle y PlayOneShot() para efectos superponibles.
    /// </summary>
    public void PlaySound(string audioName)
    {
        if (string.IsNullOrEmpty(audioName)) return;
        if (!soundDictionary.TryGetValue(audioName, out Sound sound) || sound.clip == null) return;

        sound.source.pitch = sound.pitch;
        sound.source.volume = sound.volume;

        if (sound.loop)
        {
            if (!sound.source.isPlaying)
            {
                sound.source.Play();
            }
        }
        else
        {
            sound.source.PlayOneShot(sound.clip, sound.volume);
        }
    }

    /// <summary>
    /// Reproduce un efecto de sonido con una variación aleatoria de tono (pitch) dentro del rango indicado.
    /// </summary>
    public void PlaySoundRandomPitch(string audioName, float minPitch = DEFAULT_MIN_PITCH, float maxPitch = DEFAULT_MAX_PITCH)
    {
        if (string.IsNullOrEmpty(audioName)) return;
        if (!soundDictionary.TryGetValue(audioName, out Sound sound) || sound.clip == null) return;

        sound.source.pitch = Random.Range(minPitch, maxPitch);
        sound.source.PlayOneShot(sound.clip, sound.volume);
    }

    /// <summary>
    /// Selecciona aleatoriamente un nombre de sonido válido del arreglo y lo reproduce.
    /// </summary>
    public string PlayRandomSound(params string[] candidateNames)
    {
        string chosen = PickValidRandomName(candidateNames);
        if (!string.IsNullOrEmpty(chosen))
        {
            PlaySound(chosen);
        }
        return chosen;
    }

    /// <summary>
    /// Selecciona aleatoriamente una pista del arreglo y la inicia con transición gradual (fade-in).
    /// </summary>
    public string PlayRandomSoundFadeIn(float fadeTime, params string[] candidateNames)
    {
        string chosen = PickValidRandomName(candidateNames);
        if (!string.IsNullOrEmpty(chosen))
        {
            SoundFadeIn(chosen, fadeTime);
        }
        return chosen;
    }

    #endregion

    #region Reproducción 3D Posicional

    /// <summary>
    /// Reproduce un sonido en una coordenada específica del mundo con atenuación espacial 3D
    /// y tono opcional (si pitchOverride es menor o igual a 0, usa el pitch base configurado).
    /// </summary>
    public void PlaySoundAtPosition(
        string audioName,
        Vector3 position,
        float spatialBlend = 1.0f,
        float pitchOverride = -1f,
        float minDistance = DEFAULT_SPATIAL_MIN_DISTANCE,
        float maxDistance = DEFAULT_SPATIAL_MAX_DISTANCE)
    {
        if (string.IsNullOrEmpty(audioName)) return;
        if (!soundDictionary.TryGetValue(audioName, out Sound sound) || sound.clip == null) return;

        float effectivePitch = pitchOverride > 0f ? pitchOverride : sound.pitch;
        effectivePitch = Mathf.Max(MIN_VALID_PITCH, effectivePitch);

        GameObject tempObject = new GameObject($"SFX_{audioName}");
        tempObject.transform.position = position;

        AudioSource tempSource = tempObject.AddComponent<AudioSource>();
        tempSource.clip = sound.clip;
        tempSource.volume = sound.volume;
        tempSource.pitch = effectivePitch;
        tempSource.outputAudioMixerGroup = sound.mixer;
        tempSource.spatialBlend = Mathf.Clamp01(spatialBlend);
        tempSource.minDistance = minDistance;
        tempSource.maxDistance = maxDistance;
        tempSource.rolloffMode = AudioRolloffMode.Linear;

        tempSource.Play();
        Destroy(tempObject, sound.clip.length / effectivePitch);
    }

    #endregion

    #region Control de Detención y Transiciones (Fade)

    /// <summary>Detiene inmediatamente un sonido específico y cancela cualquier transición pendiente.</summary>
    public void StopSound(string audioName)
    {
        if (string.IsNullOrEmpty(audioName)) return;

        CancelFadeCoroutine(audioName);
        if (soundDictionary.TryGetValue(audioName, out Sound sound) && sound.source != null)
        {
            sound.source.Stop();
        }
    }

    /// <summary>Detiene todos los sonidos activos y cancela todas las transiciones en curso.</summary>
    public void StopAllSounds()
    {
        foreach (Coroutine routine in activeFadeCoroutines.Values)
        {
            if (routine != null) StopCoroutine(routine);
        }
        activeFadeCoroutines.Clear();

        foreach (Sound sound in soundDictionary.Values)
        {
            if (sound.source != null)
            {
                sound.source.Stop();
            }
        }
    }

    /// <summary>Inicia un sonido con incremento progresivo de volumen usando tiempo no escalado.</summary>
    public void SoundFadeIn(string audioName, float fadeTime, float delay = 0f)
    {
        if (string.IsNullOrEmpty(audioName)) return;
        if (!soundDictionary.TryGetValue(audioName, out Sound sound) || sound.clip == null) return;

        CancelFadeCoroutine(audioName);
        activeFadeCoroutines[audioName] = StartCoroutine(FadeInRoutine(audioName, sound, fadeTime, delay));
    }

    /// <summary>Atenúa progresivamente un sonido activo hasta detenerlo usando tiempo no escalado.</summary>
    public void SoundFadeOut(string audioName, float fadeTime)
    {
        if (string.IsNullOrEmpty(audioName)) return;
        if (!soundDictionary.TryGetValue(audioName, out Sound sound) || sound.source == null) return;

        CancelFadeCoroutine(audioName);
        activeFadeCoroutines[audioName] = StartCoroutine(FadeOutRoutine(audioName, sound, fadeTime));
    }

    /// <summary>Devuelve la duración en segundos del AudioClip registrado bajo el nombre indicado.</summary>
    public float GetClipDuration(string audioName)
    {
        if (string.IsNullOrEmpty(audioName)) return 0f;
        if (soundDictionary.TryGetValue(audioName, out Sound sound) && sound.clip != null)
        {
            return sound.clip.length;
        }
        return 0f;
    }

    #endregion

    #region Corrutinas y Utilidades Internas

    private void CancelFadeCoroutine(string audioName)
    {
        if (activeFadeCoroutines.TryGetValue(audioName, out Coroutine existing))
        {
            if (existing != null) StopCoroutine(existing);
            activeFadeCoroutines.Remove(audioName);
        }
    }

    private IEnumerator FadeInRoutine(string audioName, Sound sound, float fadeTime, float delay)
    {
        if (delay > 0f)
        {
            yield return new WaitForSecondsRealtime(delay);
        }

        sound.source.pitch = sound.pitch;
        sound.source.volume = 0f;
        sound.source.Play();

        if (fadeTime <= 0f)
        {
            sound.source.volume = sound.volume;
            activeFadeCoroutines.Remove(audioName);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < fadeTime)
        {
            elapsed += Time.unscaledDeltaTime;
            sound.source.volume = Mathf.Lerp(0f, sound.volume, Mathf.Clamp01(elapsed / fadeTime));
            yield return null;
        }

        sound.source.volume = sound.volume;
        activeFadeCoroutines.Remove(audioName);
    }

    private IEnumerator FadeOutRoutine(string audioName, Sound sound, float fadeTime)
    {
        float startVolume = sound.source.volume;

        if (fadeTime <= 0f)
        {
            sound.source.volume = 0f;
            sound.source.Stop();
            activeFadeCoroutines.Remove(audioName);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < fadeTime)
        {
            elapsed += Time.unscaledDeltaTime;
            sound.source.volume = Mathf.Lerp(startVolume, 0f, Mathf.Clamp01(elapsed / fadeTime));
            yield return null;
        }

        sound.source.volume = 0f;
        sound.source.Stop();
        activeFadeCoroutines.Remove(audioName);
    }

    private string PickValidRandomName(string[] candidateNames)
    {
        if (candidateNames == null || candidateNames.Length == 0) return string.Empty;

        List<string> valid = new List<string>(candidateNames.Length);
        foreach (string name in candidateNames)
        {
            if (!string.IsNullOrEmpty(name) && soundDictionary.ContainsKey(name))
            {
                valid.Add(name);
            }
        }

        if (valid.Count == 0) return string.Empty;
        return valid[Random.Range(0, valid.Count)];
    }

    #endregion
}

/// <summary>
/// Definición serializable de una pista o efecto de sonido en el catálogo de SoundList.
/// </summary>
[System.Serializable]
public class Sound
{
    [Tooltip("Identificador único utilizado desde el código para invocar este sonido.")]
    public string audioName;

    [Tooltip("Recurso AudioClip asociado.")]
    public AudioClip clip;

    [Tooltip("Volumen base de reproducción (0 a 1).")]
    [Range(0f, 1f)]
    public float volume = 1f;

    [Tooltip("Tono base de reproducción.")]
    [Range(0.1f, 3f)]
    public float pitch = 1f;

    [Tooltip("Indica si el clip debe reproducirse en bucle continuo.")]
    public bool loop = false;

    [Tooltip("Grupo de salida en el AudioMixer (SFX, Ambience o BackgroundMusic).")]
    public AudioMixerGroup mixer;

    [HideInInspector]
    public AudioSource source;

    /// <summary>Configura el AudioSource interno con los parámetros serializados.</summary>
    public void SetAudioSource(AudioSource audioSource)
    {
        source = audioSource;
        source.clip = clip;
        source.volume = volume;
        source.pitch = pitch;
        source.outputAudioMixerGroup = mixer;
        source.loop = loop;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
    }
}
