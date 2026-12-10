using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Reproduce retroalimentación sonora de interfaz (hover y clic) para botones interactivos
/// utilizando el catálogo centralizado de AudioNames y SoundList.
/// </summary>
public class LG_UIAudioFeedback : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
{
    #region Configuración en Inspector

    [Tooltip("Nombre del sonido en SoundList al pasar el cursor sobre el botón.")]
    [SerializeField] private string hoverSoundName = AudioNames.UI_HOVER;

    [Tooltip("Nombre del sonido en SoundList al hacer clic en el botón.")]
    [SerializeField] private string clickSoundName = AudioNames.UI_CLICK;

    #endregion

    #region Estado Interno

    private Selectable selectableComponent;

    #endregion

    #region Ciclo de Vida Unity

    private void Awake()
    {
        selectableComponent = GetComponent<Selectable>();
    }

    #endregion

    #region Eventos de Puntero

    /// <inheritdoc />
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!IsInteractable()) return;
        SoundList.Instance?.PlaySound(hoverSoundName);
    }

    /// <inheritdoc />
    public void OnPointerClick(PointerEventData eventData)
    {
        if (!IsInteractable()) return;
        SoundList.Instance?.PlaySound(clickSoundName);
    }

    private bool IsInteractable()
    {
        return selectableComponent == null || selectableComponent.interactable;
    }

    #endregion
}
