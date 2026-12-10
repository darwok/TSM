using System.Collections;
using UnityEngine;

/// <summary>
/// Controlador de audio ambiental y música de fondo por escena.
/// Selecciona aleatoriamente entre múltiples variantes de música (BGM) y alterna
/// pistas ambientales para evitar repetición durante sesiones prolongadas.
/// </summary>
public class SceneAudioController : MonoBehaviour
{
    #region Constantes

    private const float FALLBACK_CLIP_DURATION = 10f;
    private const float RANDOM_AMBIENT_MIN_PITCH = 0.92f;
    private const float RANDOM_AMBIENT_MAX_PITCH = 1.08f;

    #endregion

    #region Configuración en Inspector

    [Header("Música Inicial de Escena (BGM)")]
    [Tooltip("Lista de pistas candidatas en SoundList para elegir una al azar al cargar la escena (ej. GameMusic1, GameMusic2).")]
    [SerializeField] private string[] startingBGMOptions;

    [Tooltip("Nombre único de música de respaldo cuando startingBGMOptions está vacío.")]
    [SerializeField] private string startingBGMName;

    [Tooltip("Duración en segundos del fade-in inicial de la música.")]
    [SerializeField] private float fadeTime = 2.0f;

    [Header("Ambientes Alternados con Pausas")]
    [Tooltip("Habilita la reproducción cíclica alternada de pistas ambientales (ej. LabAmbience1, LabAmbience2).")]
    [SerializeField] private bool useLoopingAmbients = false;

    [Tooltip("Pistas ambientales que se alternarán aleatoriamente entre pausas.")]
    [SerializeField] private string[] loopingAmbientSounds;

    [Tooltip("Tiempo mínimo de espera en segundos entre pistas ambientales.")]
    [SerializeField] private float minAmbientPause = 12f;

    [Tooltip("Tiempo máximo de espera en segundos entre pistas ambientales.")]
    [SerializeField] private float maxAmbientPause = 25f;

    [Header("Sonidos Aleatorios Intermitentes (Opcional)")]
    [Tooltip("Habilita la reproducción esporádica de sonidos ambientales puntuales.")]
    [SerializeField] private bool useRandomAmbientSounds = false;

    [Tooltip("Lista de efectos ambientales puntuales.")]
    [SerializeField] private string[] randomAmbientSounds;

    [Tooltip("Espera mínima en segundos entre sonidos aleatorios.")]
    [SerializeField] private float minRandomWait = 35f;

    [Tooltip("Espera máxima en segundos entre sonidos aleatorios.")]
    [SerializeField] private float maxRandomWait = 60f;

    #endregion

    #region Estado Interno

    private string activeBGMName = string.Empty;

    #endregion

    #region Ciclo de Vida Unity

    private void Start()
    {
        if (SoundList.Instance == null) return;

        SoundList.Instance.StopAllSounds();
        StartRandomSceneMusic();

        if (useLoopingAmbients && loopingAmbientSounds != null && loopingAmbientSounds.Length > 0)
        {
            StartCoroutine(AlternatingAmbientRoutine());
        }

        if (useRandomAmbientSounds && randomAmbientSounds != null && randomAmbientSounds.Length > 0)
        {
            StartCoroutine(RandomSoundRoutine());
        }
    }

    #endregion

    #region API Pública

    /// <summary>
    /// Selecciona e inicia aleatoriamente una pista de música de fondo configurada para la escena.
    /// </summary>
    public void StartRandomSceneMusic()
    {
        if (SoundList.Instance == null) return;

        if (!string.IsNullOrEmpty(activeBGMName))
        {
            SoundList.Instance.StopSound(activeBGMName);
            activeBGMName = string.Empty;
        }

        if (startingBGMOptions != null && startingBGMOptions.Length > 0)
        {
            activeBGMName = SoundList.Instance.PlayRandomSoundFadeIn(fadeTime, startingBGMOptions);
        }
        else if (!string.IsNullOrEmpty(startingBGMName))
        {
            activeBGMName = startingBGMName;
            SoundList.Instance.SoundFadeIn(startingBGMName, fadeTime);
        }
    }

    #endregion

    #region Corrutinas Ambientales

    /// <summary>
    /// Alterna aleatoriamente las pistas de ambiente evitando repetir dos veces seguidas la misma cuando hay más de una.
    /// </summary>
    private IEnumerator AlternatingAmbientRoutine()
    {
        int lastIndex = -1;

        while (true)
        {
            int nextIndex = PickNextIndex(loopingAmbientSounds.Length, lastIndex);
            lastIndex = nextIndex;

            string ambientName = loopingAmbientSounds[nextIndex];
            if (!string.IsNullOrEmpty(ambientName) && SoundList.Instance != null)
            {
                SoundList.Instance.PlaySound(ambientName);
                float clipLength = SoundList.Instance.GetClipDuration(ambientName);
                if (clipLength <= 0f) clipLength = FALLBACK_CLIP_DURATION;

                yield return new WaitForSeconds(clipLength);
            }

            float pauseTime = Random.Range(minAmbientPause, maxAmbientPause);
            yield return new WaitForSeconds(pauseTime);
        }
    }

    private IEnumerator RandomSoundRoutine()
    {
        while (true)
        {
            float waitTime = Random.Range(minRandomWait, maxRandomWait);
            yield return new WaitForSeconds(waitTime);

            if (SoundList.Instance == null) continue;

            int randomIndex = Random.Range(0, randomAmbientSounds.Length);
            string soundToPlay = randomAmbientSounds[randomIndex];
            if (!string.IsNullOrEmpty(soundToPlay))
            {
                SoundList.Instance.PlaySoundRandomPitch(soundToPlay, RANDOM_AMBIENT_MIN_PITCH, RANDOM_AMBIENT_MAX_PITCH);
            }
        }
    }

    private static int PickNextIndex(int length, int previousIndex)
    {
        if (length <= 1) return 0;

        int candidate = Random.Range(0, length);
        if (candidate == previousIndex)
        {
            candidate = (candidate + 1) % length;
        }
        return candidate;
    }

    #endregion
}
