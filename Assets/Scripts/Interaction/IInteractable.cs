using UnityEngine;

/// <summary>
/// Contrato de interacción para objetos del escenario activables por el jugador.
/// Permite agregar nuevos elementos interactuables cumpliendo el principio Open/Closed.
/// </summary>
public interface IInteractable
{
    /// <summary>Distancia máxima de interacción en metros.</summary>
    float InteractionDistance { get; }

    /// <summary>Indica si el objeto acepta interacción en su estado actual.</summary>
    bool CanInteract { get; }

    /// <summary>
    /// Ejecuta el intento de interacción desde la posición del jugador.
    /// Devuelve true si la interacción se completó con éxito.
    /// </summary>
    bool TryInteract(Vector3 interactorPosition, PlayerPrototypeController player);
}
