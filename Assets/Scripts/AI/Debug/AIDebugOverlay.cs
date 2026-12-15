using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Panel de telemetría en vivo para observar las técnicas de IA durante pruebas y grabación del video demostrativo.
/// Se activa o desactiva presionando F1 sin interferir con el Canvas principal del juego.
/// </summary>
public class AIDebugOverlay : MonoBehaviour
{
    #region Configuración en Inspector

    [Header("Control de Depuración")]
    [Tooltip("Muestra u oculta el panel de telemetría de IA (alternable con F1 en ejecución).")]
    public bool showDebugOverlay = false;

    [Tooltip("Ancho del panel de depuración en píxeles.")]
    public float panelWidth = 650f;

    #endregion

    #region Estado Interno

    private readonly StringBuilder builder = new StringBuilder(1024);
    private GUIStyle boxStyle;
    private GUIStyle textStyle;

    #endregion

    #region Ciclo de Vida Unity

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
        {
            showDebugOverlay = !showDebugOverlay;
        }
    }

    private void OnGUI()
    {
        if (!showDebugOverlay || Time.timeScale <= 0f) return;

        EnsureStyles();
        BuildTelemetryText();

        float lineCount = 6f;
        if (HordeTacticalCoordinator.Instance != null)
        {
            lineCount += HordeTacticalCoordinator.Instance.ActiveAgents.Count * 2f;
        }

        float height = Mathf.Clamp(lineCount * 19f + 26f, 130f, Screen.height - 40f);
        Rect rect = new Rect(16f, 195f, Mathf.Min(panelWidth, Screen.width - 32f), height);

        GUI.Box(rect, GUIContent.none, boxStyle);
        GUI.Label(new Rect(rect.x + 12f, rect.y + 10f, rect.width - 24f, rect.height - 20f), builder.ToString(), textStyle);
    }

    #endregion

    #region Construcción de Telemetría

    private void BuildTelemetryText()
    {
        builder.Clear();
        builder.AppendLine("[F1] TELEMETRÍA IA AVANZADA — PROTOCOLO UMBRAL");

        HordeTacticalCoordinator coord = HordeTacticalCoordinator.Instance;
        TacticalEnvironmentEvaluator tactical = TacticalEnvironmentEvaluator.Instance;

        if (coord != null)
        {
            int dangerCount = tactical != null ? tactical.ActiveDangerZones.Count : 0;
            builder.AppendFormat(
                "Escuadrón: {0} | Agentes: {1} | Certeza Compartida: {2:F2} | Zonas de Riesgo: {3}\n",
                coord.CurrentSquadMode,
                coord.ActiveAgents.Count,
                coord.SharedThreatCertainty,
                dangerCount);
            builder.AppendLine("--------------------------------------------------------------------------");

            IReadOnlyList<EnemyBlindAI> agents = coord.ActiveAgents;
            for (int i = 0; i < agents.Count; i++)
            {
                EnemyBlindAI agent = agents[i];
                if (agent == null || !agent.gameObject.activeInHierarchy) continue;

                EnemyBlackboard bb = agent.Blackboard;
                builder.AppendFormat(
                    "#{0} [{1}] Acción: {2} | Difusa(C:{3:F2} U:{4:F2} R:{5:F1}m Ocl:{6:F2}) | Riesgo:{7:F2}\n",
                    i + 1,
                    bb.assignedRole,
                    bb.activeAction,
                    bb.fuzzyCertainty,
                    bb.fuzzyUrgency,
                    bb.fuzzySearchRadius,
                    bb.lastStimulusOcclusion,
                    bb.localRiskLevel);

                builder.AppendFormat(
                    "    Utility -> Pat:{0:F2}  Inv:{1:F2}  Flk:{2:F2}  Chs:{3:F2}  Rep:{4:F2}\n",
                    bb.patrolUtility,
                    bb.investigateUtility,
                    bb.flankUtility,
                    bb.chaseUtility,
                    bb.cautiousRepositionUtility);
            }
        }
        else
        {
            builder.AppendLine("HordeTacticalCoordinator no activo en escena.");
        }
    }

    private void EnsureStyles()
    {
        if (boxStyle == null)
        {
            Texture2D bg = new Texture2D(1, 1);
            bg.SetPixel(0, 0, new Color(0.05f, 0.07f, 0.10f, 0.84f));
            bg.Apply();

            boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.normal.background = bg;
        }

        if (textStyle == null)
        {
            textStyle = new GUIStyle(GUI.skin.label);
            textStyle.fontSize = 13;
            textStyle.normal.textColor = new Color(0.85f, 0.96f, 1f, 1f);
            textStyle.wordWrap = false;
        }
    }

    #endregion
}
