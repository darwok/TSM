using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Componente utilitario que adjunta automáticamente LG_UIAudioFeedback
/// a todos los botones hijos del Canvas al inicializar la escena.
/// </summary>
public class LG_CanvasAudioAssigner : MonoBehaviour
{
    private void Awake()
    {
        Button[] buttons = GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button.GetComponent<LG_UIAudioFeedback>() == null)
            {
                button.gameObject.AddComponent<LG_UIAudioFeedback>();
            }
        }
    }
}
