using System;
using UnityEngine;

/// <summary>
/// Instantánea de grados de pertenencia difusos para inspección y depuración en vivo.
/// </summary>
[Serializable]
public struct FuzzyDebugSnapshot
{
    public float distNear;
    public float distMedium;
    public float distFar;

    public float intensityWeak;
    public float intensityModerate;
    public float intensityStrong;

    public float ageFresh;
    public float ageFading;
    public float ageOld;
}

/// <summary>
/// Resultado continuo defuzzificado generado por el motor de Lógica Difusa.
/// </summary>
public readonly struct FuzzyPerceptionOutput
{
    public float Certainty { get; }
    public float Urgency { get; }
    public float SearchRadius { get; }
    public float SpeedFactor { get; }
    public FuzzyDebugSnapshot Snapshot { get; }

    public FuzzyPerceptionOutput(
        float certainty,
        float urgency,
        float searchRadius,
        float speedFactor,
        FuzzyDebugSnapshot snapshot)
    {
        Certainty = certainty;
        Urgency = urgency;
        SearchRadius = searchRadius;
        SpeedFactor = speedFactor;
        Snapshot = snapshot;
    }
}

/// <summary>
/// Parámetros configurables del sistema de Lógica Difusa para percepción acústica y lumínica bajo incertidumbre.
/// </summary>
[Serializable]
public class FuzzyPerceptionConfig
{
    [Tooltip("Distancia máxima de referencia (m) para normalizar la cercanía del estímulo.")]
    public float referenceMaxDistance = 24f;

    [Tooltip("Tiempo en segundos tras el cual un rastro sensorial se considera antiguo.")]
    public float memoryDecayDuration = 12f;

    [Tooltip("Atenuación aplicada a la intensidad del estímulo por cada muro interpuesto.")]
    [Range(0f, 0.6f)]
    public float occlusionAttenuationPerWall = 0.28f;

    [Tooltip("Radio mínimo de incertidumbre (m) cuando la certeza difusa es máxima.")]
    public float minUncertaintyRadius = 0.45f;

    [Tooltip("Radio máximo de incertidumbre (m) cuando la certeza difusa es baja.")]
    public float maxUncertaintyRadius = 6.0f;

    [Tooltip("Factor mínimo de velocidad bajo baja urgencia.")]
    public float minSpeedFactor = 0.85f;

    [Tooltip("Factor máximo de velocidad bajo urgencia alta.")]
    public float maxSpeedFactor = 1.22f;
}

/// <summary>
/// Motor de inferencia de Lógica Difusa (estilo Mamdani con defuzzificación por centroide ponderado).
/// Transforma variables imprecisas del entorno (distancia, intensidad atenuada por oclusión y antigüedad)
/// en salidas continuas de certeza, urgencia, radio de incertidumbre y factor de velocidad.
/// </summary>
public static class FuzzyPerceptionSystem
{
    #region Constantes

    private const float EYE_HEIGHT_OFFSET = 1.1f;
    private const int MAX_OCCLUSION_HITS = 6;
    private const float ALLY_ALERT_INTENSITY_FACTOR = 0.78f;

    // Centros (singletons) de defuzzificación para certeza y urgencia
    private const float OUT_VERY_LOW = 0.08f;
    private const float OUT_LOW = 0.28f;
    private const float OUT_MEDIUM = 0.56f;
    private const float OUT_HIGH = 0.92f;

    private static readonly RaycastHit[] occlusionHitBuffer = new RaycastHit[MAX_OCCLUSION_HITS];

    #endregion

    #region Evaluación Principal

    /// <summary>
    /// Evalúa el estado actual de la memoria sensorial del agente y calcula sus salidas difusas continuas.
    /// </summary>
    public static FuzzyPerceptionOutput Evaluate(
        float distanceToStimulus,
        StimulusType stimulusType,
        float wallOcclusion,
        float stimulusAgeSeconds,
        bool isAlertFromAlly,
        FuzzyPerceptionConfig config)
    {
        float maxDist = Mathf.Max(1f, config.referenceMaxDistance);
        float decayDuration = Mathf.Max(1f, config.memoryDecayDuration);

        // 1. Normalización de entradas [0..1]
        float normDist = Mathf.Clamp01(distanceToStimulus / maxDist);
        float rawIntensity = GetBaseStimulusIntensity(stimulusType);
        if (isAlertFromAlly) rawIntensity *= ALLY_ALERT_INTENSITY_FACTOR;
        float normIntensity = Mathf.Clamp01(rawIntensity * (1f - Mathf.Clamp01(wallOcclusion)));
        float normAge = Mathf.Clamp01(stimulusAgeSeconds / decayDuration);

        // 2. Fuzzificación mediante funciones de pertenencia triangulares y trapezoidales
        float distNear = Trapezoidal(normDist, 0f, 0f, 0.20f, 0.45f);
        float distMedium = Triangular(normDist, 0.22f, 0.50f, 0.78f);
        float distFar = Trapezoidal(normDist, 0.55f, 0.80f, 1f, 1f);

        float intWeak = Trapezoidal(normIntensity, 0f, 0f, 0.25f, 0.48f);
        float intModerate = Triangular(normIntensity, 0.30f, 0.58f, 0.82f);
        float intStrong = Trapezoidal(normIntensity, 0.62f, 0.85f, 1f, 1f);

        float ageFresh = Trapezoidal(normAge, 0f, 0f, 0.22f, 0.50f);
        float ageFading = Triangular(normAge, 0.28f, 0.58f, 0.85f);
        float ageOld = Trapezoidal(normAge, 0.65f, 0.88f, 1f, 1f);

        // 3. Base de reglas difusas (operador AND = Min, operador OR = Max)
        // R1: Cerca Y Fuerte Y Reciente -> Certeza Alta, Urgencia Alta
        float r1 = Min3(distNear, intStrong, ageFresh);
        // R2: Cerca Y Moderado Y Reciente -> Certeza Alta, Urgencia Media
        float r2 = Min3(distNear, intModerate, ageFresh);
        // R3: Media Y Fuerte Y Reciente -> Certeza Alta, Urgencia Alta
        float r3 = Min3(distMedium, intStrong, ageFresh);
        // R4: Media Y Moderado Y Reciente -> Certeza Media, Urgencia Media
        float r4 = Min3(distMedium, intModerate, ageFresh);
        // R5: Cerca Y Débil Y Reciente -> Certeza Media, Urgencia Media
        float r5 = Min3(distNear, intWeak, ageFresh);
        // R6: Lejos Y Fuerte Y Reciente -> Certeza Media, Urgencia Media
        float r6 = Min3(distFar, intStrong, ageFresh);
        // R7: Desvaneciéndose Y (Cerca O Media) -> Certeza Baja, Urgencia Baja
        float r7 = Mathf.Min(ageFading, Mathf.Max(distNear, distMedium));
        // R8: Lejos Y (Débil O Moderado) -> Certeza Muy Baja, Urgencia Baja
        float r8 = Mathf.Min(distFar, Mathf.Max(intWeak, intModerate));
        // R9: Antiguo -> Certeza Muy Baja, Urgencia Muy Baja
        float r9 = ageOld;

        // Agregación por consecuente
        float certHigh = Mathf.Max(r1, Mathf.Max(r2 * 0.9f, r3 * 0.85f));
        float certMed = Mathf.Max(r4, Mathf.Max(r5, r6));
        float certLow = r7;
        float certVeryLow = Mathf.Max(r8, r9);

        float urgHigh = Mathf.Max(r1, r3);
        float urgMed = Mathf.Max(r2, Mathf.Max(r4, Mathf.Max(r5, r6)));
        float urgLow = Mathf.Max(r7, r8);
        float urgVeryLow = r9;

        // 4. Defuzzificación por centroide ponderado
        float certainty = DefuzzifyCentroid(certVeryLow, certLow, certMed, certHigh);
        float urgency = DefuzzifyCentroid(urgVeryLow, urgLow, urgMed, urgHigh);

        // Si el rastro ya expiró por completo, llevar certeza a 0 limpio
        if (stimulusAgeSeconds >= decayDuration)
        {
            certainty = 0f;
            urgency = 0f;
        }

        float searchRadius = Mathf.Lerp(config.maxUncertaintyRadius, config.minUncertaintyRadius, certainty);
        float speedFactor = Mathf.Lerp(config.minSpeedFactor, config.maxSpeedFactor, urgency);

        FuzzyDebugSnapshot snapshot = new FuzzyDebugSnapshot
        {
            distNear = distNear,
            distMedium = distMedium,
            distFar = distFar,
            intensityWeak = intWeak,
            intensityModerate = intModerate,
            intensityStrong = intStrong,
            ageFresh = ageFresh,
            ageFading = ageFading,
            ageOld = ageOld
        };

        return new FuzzyPerceptionOutput(certainty, urgency, searchRadius, speedFactor, snapshot);
    }

    #endregion

    #region Oclusión Acústica y Funciones Auxiliares

    /// <summary>
    /// Calcula la atenuación acústica entre el emisor y el enemigo mediante RaycastNonAlloc (cero basura GC).
    /// Ignora colisionadores de jugador, enemigos y triggers para medir únicamente muros u obstáculos sólidos.
    /// </summary>
    public static float CalculateWallOcclusion(
        Vector3 listenerPosition,
        Vector3 stimulusPosition,
        LayerMask obstacleMask,
        float attenuationPerWall)
    {
        Vector3 origin = listenerPosition + Vector3.up * EYE_HEIGHT_OFFSET;
        Vector3 target = stimulusPosition + Vector3.up * EYE_HEIGHT_OFFSET;
        Vector3 delta = target - origin;
        float distance = delta.magnitude;

        if (distance <= 0.25f) return 0f;

        int hitCount = Physics.RaycastNonAlloc(
            origin,
            delta / distance,
            occlusionHitBuffer,
            distance,
            obstacleMask,
            QueryTriggerInteraction.Ignore);

        int blockingWalls = 0;
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = occlusionHitBuffer[i].collider;
            if (col == null) continue;
            if (col.CompareTag("Player") || col.GetComponent<EnemyBlindAI>() != null) continue;
            blockingWalls++;
        }

        return Mathf.Clamp01(blockingWalls * attenuationPerWall);
    }

    /// <summary>
    /// Devuelve la intensidad base normalizada [0..1] de cada categoría de estímulo en Protocolo Umbral.
    /// </summary>
    public static float GetBaseStimulusIntensity(StimulusType type)
    {
        switch (type)
        {
            case StimulusType.Gunshot:
                return 1.0f;
            case StimulusType.CameraFlash:
                return 0.78f;
            case StimulusType.DoorInteract:
                return 0.62f;
            case StimulusType.Footstep:
            default:
                return 0.38f;
        }
    }

    private static float DefuzzifyCentroid(float wVeryLow, float wLow, float wMed, float wHigh)
    {
        float weightSum = wVeryLow + wLow + wMed + wHigh;
        if (weightSum <= 0.0001f) return 0f;

        float numerator =
            (wVeryLow * OUT_VERY_LOW) +
            (wLow * OUT_LOW) +
            (wMed * OUT_MEDIUM) +
            (wHigh * OUT_HIGH);

        return Mathf.Clamp01(numerator / weightSum);
    }

    private static float Triangular(float x, float a, float b, float c)
    {
        if (x <= a || x >= c) return 0f;
        if (Mathf.Approximately(x, b)) return 1f;
        return x < b
            ? (x - a) / Mathf.Max(0.0001f, b - a)
            : (c - x) / Mathf.Max(0.0001f, c - b);
    }

    private static float Trapezoidal(float x, float a, float b, float c, float d)
    {
        if (x >= b && x <= c) return 1f;
        if (x <= a || x >= d) return 0f;
        return x < b
            ? (x - a) / Mathf.Max(0.0001f, b - a)
            : (d - x) / Mathf.Max(0.0001f, d - c);
    }

    private static float Min3(float a, float b, float c)
    {
        return Mathf.Min(a, Mathf.Min(b, c));
    }

    #endregion
}
