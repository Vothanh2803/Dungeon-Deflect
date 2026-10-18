#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEngine;

// Editor only: copies every warning / error / exception of a Play session to Logs/ProjectD_Play.log
// (overwritten each time Play starts), so the log can be read outside Unity.
public static class PlayLogFile
{
    private const string FileName = "ProjectD_Play.log";
    private static readonly object FileLock = new object();
    private static string path;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Begin()
    {
        // Domain Reload is off: remove the handler of the previous session first.
        Application.logMessageReceivedThreaded -= HandleLog;
        Application.logMessageReceivedThreaded += HandleLog;

        path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", FileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, $"Play started {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
    }

    private static void HandleLog(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Log || path == null) return;

        StringBuilder line = new StringBuilder();
        // DateTime, not Time.*: this callback can run on other threads.
        line.Append($"[{System.DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)} {type}] {message}\n");
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) line.Append(stackTrace).Append('\n');

        lock (FileLock) File.AppendAllText(path, line.ToString());
    }
}
#endif
