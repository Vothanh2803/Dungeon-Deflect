using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Tools > Project D > Advanced > 16. Optimize Player Settings (also run by Setup Everything) (developer 27/10).
// Project settings for a 2D pixel-art mobile game. Only these, every one safe to run again:
//   1. Release logs: Log / Warning without stack traces (Error / Exception keep theirs). FrameRateSettings already
//      turns logging off in release builds; this saves the stack trace work when it is on (development builds).
//   2. Android: no drawing under the notch / camera hole (renderOutsideSafeArea off). The game has no safe-area
//      layout, so the Momentum flask (top-left) and the deck (bottom-right) could sit under a cutout.
//   3. Android: Optimized Frame Pacing on (even frames at 60 / 120), blit type Auto (skips the extra copy when it can),
//      Vulkan pre-transform on (no rotation pass for landscape on Vulkan phones).
//   4. URP: HDR off on every pipeline asset. Nothing needs it (no Bloom; Lens Distortion works without it); an 8-bit
//      colour buffer halves the bandwidth on phones.
// Not touched: company / product name (changing the company moves PlayerPrefs on PC), scripting backend (IL2CPP),
// ARM64, stripping level, texture compression, graphics APIs.
//   5. (08/12) Android IL2CPP: code generation Optimize Size, compiler configuration Release (the build ran out of memory).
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

        // 08/12: the Android IL2CPP build of 21/11 died with "LLVM ERROR: out of memory" in the C++ compiler. Smaller
        // generated C++ (Optimize Size) + the Release compiler configuration (not Master) need much less memory.
        UnityEditor.Build.NamedBuildTarget android = UnityEditor.Build.NamedBuildTarget.Android;
        PlayerSettings.SetIl2CppCodeGeneration(android, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
        if (PlayerSettings.GetIl2CppCompilerConfiguration(android) == Il2CppCompilerConfiguration.Master)
            PlayerSettings.SetIl2CppCompilerConfiguration(android, Il2CppCompilerConfiguration.Release);
        report.AppendLine("Android IL2CPP: code generation Optimize Size (faster, smaller builds), compiler Release.");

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
