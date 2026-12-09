using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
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

    // ---------- Web build for itch.io ----------

    private const string WebTemplateName = "ItchFull";
    private const string WebTemplateFolder = "Assets/WebGLTemplates/" + WebTemplateName;

    [MenuItem("Tools/Project D/Advanced/26. Web Player Settings (itch.io)", priority = 126)]
    public static void WebMenu()
    {
        string report = ApplyWeb();
        Debug.Log("[Web Player Settings] " + report);
        EditorUtility.DisplayDialog("Project D - Web (itch.io)", report, "OK");
    }

    // Web settings that work on itch.io: Gzip + decompression fallback (works whatever headers the host sends), a page
    // template whose canvas fills the itch frame (and its fullscreen), small IL2CPP code. Android settings untouched.
    public static string ApplyWeb()
    {
        StringBuilder report = new StringBuilder();

        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.nameFilesAsHashes = false;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.showDiagnostics = false;
        PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
        PlayerSettings.WebGL.threadsSupport = false;
        PlayerSettings.WebGL.powerPreference = WebGLPowerPreference.HighPerformance;
        PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
        PlayerSettings.WebGL.initialMemorySize = 64;
        PlayerSettings.WebGL.maximumMemorySize = 2048;
        report.AppendLine("Publishing: Gzip + Decompression Fallback, data caching on, explicit exceptions only, Wasm, no threads, memory 64 MB start (grows to 2 GB).");

        PlayerSettings.defaultWebScreenWidth = 960;
        PlayerSettings.defaultWebScreenHeight = 540;
        PlayerSettings.runInBackground = false;
        report.AppendLine("Canvas 960 x 540 (16:9, like the 1920 x 1080 UI). Pauses when the tab is hidden.");

        PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, Il2CppCodeGeneration.OptimizeSize);
        PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL, Il2CppCompilerConfiguration.Release);
        PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Low);
        PlayerSettings.stripEngineCode = true;
        report.AppendLine("IL2CPP: Optimize Size, Release; managed stripping Low (safe with DOTween); engine code stripped.");

        string template = MakeWebTemplate(report);
        PlayerSettings.WebGL.template = template;
        report.AppendLine("Template: " + template);

        AssetDatabase.SaveAssets();
        report.AppendLine();
        report.AppendLine("Build: File > Build Profiles > Web > Build. Zip the CONTENTS of the build folder (index.html at the top).");
        report.AppendLine("itch.io: Kind of project HTML, tick 'This file will be played in the browser', viewport 960 x 540, "
                          + "tick 'Mobile friendly' (Landscape) and 'Fullscreen button'.");
        return report.ToString();
    }

    // ".../WebGLTemplates/Minimal/index.html" of the installed Web module (its folder name changed between Unity
    // versions, so it is searched: first in the module folder Unity reports, then under the Editor's PlaybackEngines).
    private static string FindMinimalTemplate()
    {
        List<string> roots = new List<string> { SafeEngineFolder() };
        string engines = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines");
        if (Directory.Exists(engines))   // only the Web module folders (Android's SDK / NDK are huge)
            foreach (string folder in Directory.GetDirectories(engines))
                if (Path.GetFileName(folder).IndexOf("Web", System.StringComparison.OrdinalIgnoreCase) >= 0) roots.Add(folder);
        foreach (string root in roots)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            string usual = Path.Combine(root, "BuildTools/WebGLTemplates/Minimal/index.html");
            if (File.Exists(usual)) return usual;
        }
        foreach (string root in roots)   // not at the usual place: search (slower, the module holds Emscripten)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            foreach (string html in Directory.GetFiles(root, "index.html", SearchOption.AllDirectories))
            {
                DirectoryInfo folder = Directory.GetParent(html);
                if (folder != null && folder.Name == "Minimal" && folder.Parent != null && folder.Parent.Name.EndsWith("Templates"))
                    return html;
            }
        }
        return null;
    }

    private static string SafeEngineFolder()
    {
        try { return BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.WebGL, BuildOptions.None); }
        catch (System.Exception) { return null; }
    }

    // Copies Unity's own Minimal template into Assets/WebGLTemplates/ItchFull and makes its canvas fill the page
    // (black around it): inside itch's frame and in itch's fullscreen the game uses the whole space.
    private static string MakeWebTemplate(StringBuilder report)
    {
        string sourceHtml = FindMinimalTemplate();
        if (sourceHtml == null)
        {
            report.AppendLine("Unity's Minimal web template not found (searched the Web module folder): kept APPLICATION:Minimal.");
            return "APPLICATION:Minimal";
        }
        string source = Path.GetDirectoryName(sourceHtml);

        string html = File.ReadAllText(sourceHtml);
        string patched = Regex.Replace(html, @"width:\s*\{\{\{\s*WIDTH\s*\}\}\}px;\s*height:\s*\{\{\{\s*HEIGHT\s*\}\}\}px;?",
                                       "width: 100%; height: 100%; display: block;");
        if (patched == html)
        {
            report.AppendLine("Unity's Minimal template has an unexpected layout: kept it as it is.");
            return "APPLICATION:Minimal";
        }
        const string Css = "<style>html, body { margin: 0; padding: 0; width: 100%; height: 100%; overflow: hidden; background: #000; }</style>";
        patched = patched.Replace("</head>", Css + "\n  </head>");

        Directory.CreateDirectory(WebTemplateFolder);
        foreach (string file in Directory.GetFiles(source))
            if (Path.GetFileName(file) != "index.html") File.Copy(file, Path.Combine(WebTemplateFolder, Path.GetFileName(file)), true);
        File.WriteAllText(Path.Combine(WebTemplateFolder, "index.html"), patched);
        AssetDatabase.Refresh();
        report.AppendLine("Made " + WebTemplateFolder + " from Unity's Minimal template (canvas fills the page).");
        return "PROJECT:" + WebTemplateName;
    }
}
