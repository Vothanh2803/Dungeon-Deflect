using System.IO;
using System.Text;
using UnityEngine;

// Records what the Tools > Project D menus did (their report + every warning / error logged meanwhile)
// to Logs/ProjectD_Build.log, so the result can be read outside Unity.
public static class BuildLog
{
    private static StringBuilder text;

    public static void Begin(string title)
    {
        text = new StringBuilder();
        text.AppendLine($"{title} - {System.DateTime.Now:yyyy-MM-dd HH:mm:ss} - Unity {Application.unityVersion}");
        Application.logMessageReceived -= Capture;
        Application.logMessageReceived += Capture;
    }

    public static void Add(string line)
    {
        text?.AppendLine(line);
    }

    public static void End()
    {
        Application.logMessageReceived -= Capture;
        if (text == null) return;

        string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "ProjectD_Build.log");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, text.ToString());
        text = null;
    }

    private static void Capture(string message, string stackTrace, LogType type)
    {
        if (text == null) return;
        text.AppendLine($"[{type}] {message}");
        if (type == LogType.Exception || type == LogType.Error) text.AppendLine(stackTrace);
    }
}
