using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

/// <summary>
/// Inicializador de escenas de menú y pantallas finales (MainMenu, Victory y GameOver).
/// Restaura la escala de tiempo, libera el cursor, garantiza la existencia de un EventSystem
/// compatible con el New Input System y muestra opcionalmente el puntaje y nivel final de MatchSessionStats.
/// </summary>
public class LG_EndScreenManager : MonoBehaviour
{
    #region Configuración en Inspector

    [Header("Resumen Final Opcional (Victory / GameOver)")]
    [Tooltip("Texto TextMeshPro opcional para mostrar la puntuación final alcanzada.")]
    [SerializeField] private TextMeshProUGUI finalScoreText;

    [Tooltip("Texto TextMeshPro opcional para mostrar el nivel alcanzado y enemigos eliminados.")]
    [SerializeField] private TextMeshProUGUI finalStatsText;

    #endregion

    #region Ciclo de Vida Unity

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        EnsureInputSystemEventSystem();
        PopulateOptionalEndStats();
    }

    #endregion

    #region Inicialización de Interfaz

    private static void EnsureInputSystemEventSystem()
    {
        EventSystem eventSystem = FindFirstObjectByType<EventSystem>();
        if (eventSystem == null)
        {
            GameObject eventObj = new GameObject("EventSystem");
            eventSystem = eventObj.AddComponent<EventSystem>();
            eventObj.AddComponent<InputSystemUIInputModule>();
            return;
        }

        if (eventSystem.GetComponent<InputSystemUIInputModule>() == null)
        {
            eventSystem.gameObject.AddComponent<InputSystemUIInputModule>();
        }
    }

    private void PopulateOptionalEndStats()
    {
        if (finalScoreText != null)
        {
            finalScoreText.text = $"Puntaje Final: {MatchSessionStats.LastTotalScore}";
        }

        if (finalStatsText != null)
        {
            finalStatsText.text = $"Nivel alcanzado: {MatchSessionStats.LastLevelReached}  |  Enemigos eliminados: {MatchSessionStats.TotalEnemiesDefeated}";
        }
    }

    #endregion
}
