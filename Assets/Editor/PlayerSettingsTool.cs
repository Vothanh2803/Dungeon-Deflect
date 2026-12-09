using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class PlayerSettingsTool
{
    [MenuItem("Tools/Project D/Advanced/16. Optimize Player Settings", priority = 116)]
    public static void OptimizeMenu()
    {
        string report = Optimize();
        Debug.Log("[Player Settings] " + report);
        EditorUtility.DisplayDialog("Project D - Player Settings", report, "OK");
    }

    public static string Optimize()
    {
        StringBuilder report = new StringBuilder();

        PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        PlayerSettings.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
        PlayerSettings.SetStackTraceLogType(LogType.Error, StackTraceLogType.ScriptOnly);
        PlayerSettings.SetStackTraceLogType(LogType.Exception, StackTraceLogType.ScriptOnly);
        PlayerSettings.SetStackTraceLogType(LogType.Assert, StackTraceLogType.ScriptOnly);
        report.AppendLine("Stack traces: Log / Warning none, Error / Exception / Assert script only.");

        PlayerSettings.Android.renderOutsideSafeArea = false;
        PlayerSettings.Android.optimizedFramePacing = true;
        PlayerSettings.Android.blitType = AndroidBlitType.Auto;
        PlayerSettings.vulkanEnablePreTransform = true;
        report.AppendLine("Android: no drawing under the notch, Optimized Frame Pacing on, blit Auto, Vulkan pre-transform on.");

        report.AppendLine("Android IL2CPP: not touched (kept as set in Player Settings).");

        int hdrOff = 0;
        for (int i = -1; i < QualitySettings.names.Length; i++)
        {
            RenderPipelineAsset pipeline = i < 0 ? GraphicsSettings.defaultRenderPipeline : QualitySettings.GetRenderPipelineAssetAt(i);
            if (!(pipeline is UniversalRenderPipelineAsset urp) || !urp.supportsHDR) continue;
            urp.supportsHDR = false;
            EditorUtility.SetDirty(urp);
            hdrOff++;
        }
        report.AppendLine(hdrOff > 0 ? $"URP: HDR off ({hdrOff} asset)." : "URP: HDR already off.");

        AssetDatabase.SaveAssets();
        return report.ToString();
    }
}
