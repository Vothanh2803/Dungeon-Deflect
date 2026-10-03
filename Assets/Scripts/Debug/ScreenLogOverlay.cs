using System.Collections.Generic;
using UnityEngine;

// DEBUG ONLY - mirrors Debug.Log / LogWarning / LogError onto the game screen (bottom-left),
// so you don't need to watch the Console while playtesting. The Console still receives everything.
public class ScreenLogOverlay : MonoBehaviour
{
    [SerializeField] private int maxLines = 12;
    [SerializeField] private int fontSize = 18;
    [SerializeField] private float panelWidth = 900f;
    [SerializeField] private Vector2 screenOffset = new Vector2(10f, 10f);
    [Tooltip("Lines older than this fade out and are removed. 0 = keep forever.")]
    [SerializeField] private float lineLifetime = 8f;
    [SerializeField] private bool showStackTraceForErrors = false;

    private struct Line
    {
        public string Text;
        public LogType Type;
        public float Time;
    }

    private readonly List<Line> lines = new List<Line>();
    private GUIStyle style;

    private void OnEnable()
    {
        Application.logMessageReceived += HandleLog;
    }

    private void OnDisable()
    {
        // Domain Reload is off: always unsubscribe from static events.
        Application.logMessageReceived -= HandleLog;
    }

    private void HandleLog(string message, string stackTrace, LogType type)
    {
        string text = message;
        if (showStackTraceForErrors && (type == LogType.Error || type == LogType.Exception))
        {
            text += "\n" + stackTrace;
        }

        lines.Add(new Line { Text = text, Type = type, Time = Time.time });
        if (lines.Count > maxLines) lines.RemoveAt(0);
    }

    private static string ColorFor(LogType type)
    {
        switch (type)
        {
            case LogType.Warning: return "yellow";
            case LogType.Error:
            case LogType.Exception:
            case LogType.Assert: return "red";
            default: return "white";
        }
    }

    private void OnGUI()
    {
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, richText = true, wordWrap = true };
        }

        if (lineLifetime > 0f)
        {
            lines.RemoveAll(line => Time.time - line.Time > lineLifetime);
        }
        if (lines.Count == 0) return;

        float lineHeight = style.lineHeight + 4f;
        float height = lineHeight * (lines.Count + 1);
        Rect area = new Rect(screenOffset.x, Screen.height - height - screenOffset.y, panelWidth, height);

        GUI.color = new Color(0f, 0f, 0f, 0.5f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUILayout.BeginArea(area);
        foreach (Line line in lines)
        {
            float age = Time.time - line.Time;
            float alpha = lineLifetime > 0f ? Mathf.Clamp01((lineLifetime - age) / 2f) : 1f;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUILayout.Label($"<color={ColorFor(line.Type)}>[{line.Time:F2}] {line.Text}</color>", style);
        }
        GUI.color = Color.white;
        GUILayout.EndArea();
    }
}
