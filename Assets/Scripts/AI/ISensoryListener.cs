using UnityEngine;

/// <summary>
/// Categorías de estímulos ambientales que pueden ser percibidos por agentes de inteligencia artificial.
/// Permite priorizar o filtrar reacciones según la fuente del estímulo.
/// </summary>
public enum StimulusType
{
    Footstep,
    CameraFlash,
    Gunshot,
    DoorInteract
}

/// <summary>
/// Estructura inmutable que encapsula los datos de un estímulo emitido en el entorno.
/// </summary>
public readonly struct SensoryStimulus
{
    /// <summary>Posición en coordenadas de mundo donde se originó el estímulo.</summary>
    public Vector3 OriginPosition { get; }

    /// <summary>Tipo de estímulo emitido.</summary>
    public StimulusType Type { get; }

    /// <summary>Radio efectivo de propagación del estímulo en metros.</summary>
    public float Radius { get; }

    public SensoryStimulus(Vector3 originPosition, StimulusType type, float radius)
    {
        OriginPosition = originPosition;
        Type = type;
        Radius = radius;
    }
}

/// <summary>
/// Contrato de percepción sensorial para agentes de IA (Principio de Inversión de Dependencias).
/// Desacopla la emisión de estímulos del jugador respecto a la implementación concreta de cada enemigo.
/// </summary>
public interface ISensoryListener
{
    /// <summary>Procesa un estímulo sensorial recibido dentro del rango de detección del agente.</summary>
    void OnStimulusDetected(SensoryStimulus stimulus);
}
