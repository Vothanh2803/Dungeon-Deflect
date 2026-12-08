using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

// Tools > Project D > 1. Import Art
// Reads Assets/GameAssets/_Manifests/art_manifest.json (written by the art pipeline) and:
//   1. sets the import settings of every listed PNG (Point, no compression, PPU, pivot, 9-slice border)
//      and slices strips by cell size, KEEPING the sprite IDs of frames that already existed (clips stay linked);
//   2. builds the animation clips (new clips are created, enemy clips are rebuilt IN PLACE so the
//      Animator states / AttackData keep their references, at the same speed the developer gave them);
//   3. adds the missing Animator states (state name = clip name);
//   4. updates AttackDataSO.hitTime of the enemy attacks from the hit frame.
// Safe to run again: everything is matched by path / name.
// Tools > Project D > 1b. Import New Art Only: same steps for art_manifest_new.json (only the art added last, 10/10:
// the 4 new Buff cards), so the clips / sprites already in the project are not touched.
public static class ArtImportTool
{
    public const string ManifestPath = "Assets/GameAssets/_Manifests/art_manifest.json";
    public const string NewManifestPath = "Assets/GameAssets/_Manifests/art_manifest_new.json";

    // ---------- Manifest (JsonUtility friendly) ----------

    [Serializable]
    public class ArtManifest
    {
        public TextureEntry[] textures = new TextureEntry[0];
        public ClipEntry[] clips = new ClipEntry[0];
    }

    [Serializable]
    public class TextureEntry
    {
        public string path;
        public float ppu = 100f;
        public int cellW;        // 0 = single sprite
        public int cellH;
        public int frames = 1;
        public int cols;         // 27/10: frames per row (grid sheet, row by row from the top); 0 = one row
        public float pivotX = 0.5f;
        public float pivotY = 0.5f;
        public int[] border = new int[0];   // l, b, r, t (single sprites only)
    }

    [Serializable]
    public class FrameRef
    {
        public int s;   // index in ClipEntry.sheets
        public int i;   // frame index in that sheet
    }

    [Serializable]
    public class EventEntry
    {
        public int frame;
        public string function;
    }

    [Serializable]
    public class FxTrack
    {
        public string path;    // child name: FX_Back / FX_Front
        public string sheet;
        public int count;
        public int startFrame; // body frame where the FX starts
    }

    [Serializable]
    public class ClipEntry
    {
        public string clip;
        public string folder;
        public string controller;
        public string[] sheets = new string[0];
        public FrameRef[] frames = new FrameRef[0];
        public float fps = 12f;
        public bool loop;
        public bool keepSpeed;         // rebuild an existing clip at its current frame duration (enemy clips)
        public string speedFrom;       // new clip: use the frame duration of this existing clip (e.g. Goblin Hurt <- Recover)
        public int hitFrame = -1;      // enemy attacks: AttackDataSO.hitTime = hitFrame * frame duration
        public EventEntry[] events = new EventEntry[0];
        public FxTrack[] fx = new FxTrack[0];
    }

    // ---------- Menu ----------

    [MenuItem("Tools/Project D/Advanced/1. Import Art (sprites + clips)", priority = 101)]
    public static void ImportArtMenu()
    {
        BuildLog.Begin("1. Import Art");
        bool isOk = false;
        string report = "";
        try
        {
            isOk = Import(out report);
        }
        finally
        {
            BuildLog.Add(report);
            BuildLog.End();
        }
        EditorUtility.DisplayDialog(isOk ? "Project D - Import Art" : "Project D - Import Art FAILED", report, "OK");
    }

    [MenuItem("Tools/Project D/Advanced/1b. Import New Art Only", priority = 101)]
    public static void ImportNewArtMenu()
    {
        BuildLog.Begin("1b. Import New Art Only");
        bool isOk = false;
        string report = "";
        try
        {
            isOk = Import(NewManifestPath, out report);
        }
        finally
        {
            BuildLog.Add(report);
            BuildLog.End();
        }
        EditorUtility.DisplayDialog(isOk ? "Project D - Import New Art" : "Project D - Import New Art FAILED", report, "OK");
    }

    public static bool Import(out string report) => Import(ManifestPath, out report);

    public static bool Import(string manifestPath, out string report)
    {
        List<string> log = new List<string>();
        report = "";

        AssetDatabase.Refresh();
        TextAsset manifestAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(manifestPath);
        if (manifestAsset == null)
        {
            report = $"Missing {manifestPath}.";
            return false;
        }

        ArtManifest manifest = JsonUtility.FromJson<ArtManifest>(manifestAsset.text);
        int textureCount = 0;
        int warnings = 0;

        try
        {
            AssetDatabase.StartAssetEditing();
            // Import settings only (no slicing yet): batched for speed.
            foreach (TextureEntry entry in manifest.textures)
            {
                if (ConfigureImporter(entry, log)) textureCount++;
                else warnings++;
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        // Slicing needs the importer settings applied first.
        for (int i = 0; i < manifest.textures.Length; i++)
        {
            TextureEntry entry = manifest.textures[i];
            EditorUtility.DisplayProgressBar("Project D - slicing sprites", entry.path, (float)i / manifest.textures.Length);
            if (entry.cellW > 0 && !SliceStrip(entry, log)) warnings++;
        }
        EditorUtility.ClearProgressBar();
        AssetDatabase.SaveAssets();

        int clipCount = 0;
        for (int i = 0; i < manifest.clips.Length; i++)
        {
            ClipEntry entry = manifest.clips[i];
            EditorUtility.DisplayProgressBar("Project D - animation clips", entry.clip, (float)i / manifest.clips.Length);
            try
            {
                if (BuildClip(entry, log)) clipCount++;
                else warnings++;
            }
            catch (Exception exception)
            {
                warnings++;
                log.Add($"ERROR clip {entry.clip}: {exception.Message}");
                Debug.LogException(exception);
            }
        }
        EditorUtility.ClearProgressBar();
        AssetDatabase.SaveAssets();

        foreach (string line in log) Debug.Log($"[Import Art] {line}");
        report = $"Textures: {textureCount}\nClips: {clipCount}\nWarnings: {warnings}\n\nDetails in the Console ([Import Art]).";
        return warnings == 0 || clipCount > 0;
    }

    // ---------- Textures ----------

    private static bool ConfigureImporter(TextureEntry entry, List<string> log)
    {
        TextureImporter importer = AssetImporter.GetAtPath(entry.path) as TextureImporter;
        if (importer == null)
        {
            log.Add($"WARNING missing texture {entry.path}");
            return false;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = entry.cellW > 0 ? SpriteImportMode.Multiple : SpriteImportMode.Single;
        importer.spritePixelsPerUnit = entry.ppu;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.maxTextureSize = 8192;
        importer.wrapMode = TextureWrapMode.Clamp;

        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        // 08/12: sliced sheets keep their mesh type (PerformanceSetupTool turns them Tight for the sprite atlases: less
        // overdraw, and the atlas packs only the drawn pixels). Single sprites (UI, 9-slice, backgrounds) stay Full Rect.
        if (entry.cellW <= 0) settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteExtrude = 0;
        settings.spriteGenerateFallbackPhysicsShape = false;
        if (entry.cellW <= 0)
        {
            bool isCenter = Mathf.Approximately(entry.pivotX, 0.5f) && Mathf.Approximately(entry.pivotY, 0.5f);
            settings.spriteAlignment = (int)(isCenter ? SpriteAlignment.Center : SpriteAlignment.Custom);
            settings.spritePivot = new Vector2(entry.pivotX, entry.pivotY);
        }
        importer.SetTextureSettings(settings);

        if (entry.cellW <= 0 && entry.border != null && entry.border.Length == 4)
            importer.spriteBorder = new Vector4(entry.border[0], entry.border[1], entry.border[2], entry.border[3]);

        importer.SaveAndReimport();
        return true;
    }

    // Grid by cell size: one row, or (cols > 0, 27/10) rows of `cols` frames from the top left, row by row - long combo
    // clips: a 60-frame strip is 9600 px wide, over the 8192 max texture size (Unity scales it down = blurry art).
    // Existing sprites keep their spriteID (and so their fileID in the clips).
    private static bool SliceStrip(TextureEntry entry, List<string> log)
    {
        TextureImporter importer = AssetImporter.GetAtPath(entry.path) as TextureImporter;
        if (importer == null) return false;

        SpriteDataProviderFactories factories = new SpriteDataProviderFactories();
        factories.Init();
        ISpriteEditorDataProvider provider = factories.GetSpriteEditorDataProviderFromObject(importer);
        if (provider == null)
        {
            log.Add($"WARNING no sprite data provider for {entry.path}");
            return false;
        }
        provider.InitSpriteEditorDataProvider();

        string baseName = Path.GetFileNameWithoutExtension(entry.path);
        Dictionary<string, SpriteRect> existing = new Dictionary<string, SpriteRect>();
        foreach (SpriteRect rect in provider.GetSpriteRects())
            if (!existing.ContainsKey(rect.name)) existing[rect.name] = rect;

        // Name -> fileID table: a name that was used before keeps its old ID (no duplicate entries).
        ISpriteNameFileIdDataProvider nameFileIdProvider = provider.GetDataProvider<ISpriteNameFileIdDataProvider>();
        List<SpriteNameFileIdPair> pairs = nameFileIdProvider != null
            ? nameFileIdProvider.GetNameFileIdPairs().ToList()
            : new List<SpriteNameFileIdPair>();

        Vector2 pivot = new Vector2(entry.pivotX, entry.pivotY);
        bool isCenter = Mathf.Approximately(pivot.x, 0.5f) && Mathf.Approximately(pivot.y, 0.5f);
        List<SpriteRect> rects = new List<SpriteRect>();
        int newCount = 0;

        int cols = entry.cols > 0 ? entry.cols : entry.frames;
        int rows = Mathf.Max(1, (entry.frames + cols - 1) / cols);
        for (int i = 0; i < entry.frames; i++)
        {
            string spriteName = $"{baseName}_{i}";
            if (!existing.TryGetValue(spriteName, out SpriteRect rect))
            {
                SpriteNameFileIdPair known = pairs.FirstOrDefault(pair => pair.name == spriteName);
                GUID id = known != null ? known.GetFileGUID() : GUID.Generate();
                rect = new SpriteRect { name = spriteName, spriteID = id };
                if (known == null) pairs.Add(new SpriteNameFileIdPair(spriteName, id));
                newCount++;
            }
            int col = i % cols, row = i / cols;                       // texture y goes up: the top row is the last one
            rect.rect = new Rect(col * entry.cellW, (rows - 1 - row) * entry.cellH, entry.cellW, entry.cellH);
            rect.alignment = isCenter ? SpriteAlignment.Center : SpriteAlignment.Custom;
            rect.pivot = pivot;
            rect.border = Vector4.zero;
            rects.Add(rect);
        }

        provider.SetSpriteRects(rects.ToArray());
        if (nameFileIdProvider != null && newCount > 0) nameFileIdProvider.SetNameFileIdPairs(pairs);

        provider.Apply();
        importer.SaveAndReimport();

        int removed = existing.Keys.Count(name => rects.All(rect => rect.name != name));
        log.Add($"sliced {baseName}: {entry.frames} frames ({newCount} new{(removed > 0 ? $", {removed} old frames dropped" : "")})");
        return true;
    }

    // ---------- Clips ----------

    private static bool BuildClip(ClipEntry entry, List<string> log)
    {
        // Body frames
        List<Sprite[]> sheets = new List<Sprite[]>();
        foreach (string sheet in entry.sheets) sheets.Add(LoadStripSprites(sheet));

        List<Sprite> body = new List<Sprite>();
        foreach (FrameRef frame in entry.frames)
        {
            Sprite[] sheet = frame.s >= 0 && frame.s < sheets.Count ? sheets[frame.s] : null;
            if (sheet == null || frame.i < 0 || frame.i >= sheet.Length)
            {
                log.Add($"WARNING {entry.clip}: frame {frame.s}:{frame.i} not found");
                return false;
            }
            body.Add(sheet[frame.i]);
        }
        if (body.Count == 0)
        {
            log.Add($"WARNING {entry.clip}: no frames");
            return false;
        }

        string clipPath = $"{entry.folder}/{entry.clip}.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        bool isNew = clip == null;
        EditorCurveBinding bodyBinding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");

        float frameDuration = 1f / Mathf.Max(1f, entry.fps);
        if (!isNew)
        {
            // Keep the binding the clip already uses (path / type) and, for enemy clips, its speed.
            foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
            {
                if (binding.propertyName != "m_Sprite" || binding.path != "") continue;
                bodyBinding = binding;
                ObjectReferenceKeyframe[] oldKeys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                if (entry.keepSpeed && oldKeys != null && oldKeys.Length > 1)
                    frameDuration = oldKeys[oldKeys.Length - 1].time / (oldKeys.Length - 1);

                if (entry.keepSpeed && SameSprites(oldKeys, body))
                {
                    UpdateHitTime(clip, entry, frameDuration, log);
                    log.Add($"{entry.clip}: unchanged");
                    return true;
                }
            }
        }
        else
        {
            if (!string.IsNullOrEmpty(entry.speedFrom)) frameDuration = GetFrameDuration(entry.speedFrom, frameDuration);
            if (!AssetDatabase.IsValidFolder(entry.folder)) CreateFolders(entry.folder);
            clip = new AnimationClip { name = entry.clip, frameRate = 60f };
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = entry.loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
        }

        // N keys + one extra key so the last frame lasts a full frame too.
        AnimationUtility.SetObjectReferenceCurve(clip, bodyBinding, BuildKeys(body, frameDuration, 0, true));

        // FX layers (child SpriteRenderers): start at startFrame, end with an empty key (FX disappears).
        foreach (FxTrack track in entry.fx)
        {
            Sprite[] fxSprites = LoadStripSprites(track.sheet);
            if (fxSprites.Length == 0)
            {
                log.Add($"WARNING {entry.clip}: FX sheet missing {track.sheet}");
                continue;
            }
            List<Sprite> fx = fxSprites.Take(track.count > 0 ? track.count : fxSprites.Length).ToList();
            EditorCurveBinding fxBinding = EditorCurveBinding.PPtrCurve(track.path, typeof(SpriteRenderer), "m_Sprite");
            AnimationUtility.SetObjectReferenceCurve(clip, fxBinding, BuildKeys(fx, frameDuration, track.startFrame, false));
        }

        if (entry.events != null && entry.events.Length > 0)
        {
            AnimationEvent[] events = entry.events
                .Select(e => new AnimationEvent { time = e.frame * frameDuration, functionName = e.function })
                .ToArray();
            AnimationUtility.SetAnimationEvents(clip, events);
        }

        if (isNew) AssetDatabase.CreateAsset(clip, clipPath);
        else EditorUtility.SetDirty(clip);

        UpdateHitTime(clip, entry, frameDuration, log);
        if (!string.IsNullOrEmpty(entry.controller)) EnsureState(entry.controller, clip, log);

        log.Add($"{(isNew ? "created" : "rebuilt")} {entry.clip}: {body.Count} frames x {frameDuration:0.000}s = {clip.length:0.00}s");
        return true;
    }

    // Average frame duration of an existing sprite clip (its last key time / (keys - 1)).
    private static float GetFrameDuration(string clipPath, float fallback)
    {
        AnimationClip source = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
        if (source == null) return fallback;
        foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(source))
        {
            if (binding.propertyName != "m_Sprite") continue;
            ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(source, binding);
            if (keys != null && keys.Length > 1) return keys[keys.Length - 1].time / (keys.Length - 1);
        }
        return fallback;
    }

    private static ObjectReferenceKeyframe[] BuildKeys(List<Sprite> sprites, float frameDuration, int startFrame, bool holdLast)
    {
        List<ObjectReferenceKeyframe> keys = new List<ObjectReferenceKeyframe>();
        if (startFrame > 0) keys.Add(new ObjectReferenceKeyframe { time = 0f, value = null });
        for (int i = 0; i < sprites.Count; i++)
            keys.Add(new ObjectReferenceKeyframe { time = (startFrame + i) * frameDuration, value = sprites[i] });

        float endTime = (startFrame + sprites.Count) * frameDuration;
        keys.Add(new ObjectReferenceKeyframe { time = endTime, value = holdLast ? sprites[sprites.Count - 1] : null });
        return keys.ToArray();
    }

    private static bool SameSprites(ObjectReferenceKeyframe[] keys, List<Sprite> body)
    {
        if (keys == null) return false;
        // Old clips: N keys. Clips made by this tool: N keys + the hold key.
        int count = keys.Length == body.Count + 1 ? body.Count : keys.Length;
        if (count != body.Count) return false;
        for (int i = 0; i < count; i++)
            if (keys[i].value != body[i]) return false;
        return true;
    }

    // Sprites of a strip ordered by frame. Sliced strips / grids (<file>_<i>): by i; else by x position.
    // Single sprites -> one entry.
    public static Sprite[] LoadStripSprites(string path)
    {
        Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
        string baseName = Path.GetFileNameWithoutExtension(path);
        if (sprites.Length > 1 && sprites.All(sprite => FrameIndex(sprite.name, baseName) >= 0))
            return sprites.OrderBy(sprite => FrameIndex(sprite.name, baseName)).ToArray();
        return sprites.OrderBy(sprite => sprite.rect.y > 0 ? 1 : 0).ThenBy(sprite => sprite.rect.x).ToArray();
    }

    // "<baseName>_<i>" -> i, else -1.
    private static int FrameIndex(string spriteName, string baseName)
    {
        if (!spriteName.StartsWith(baseName + "_")) return -1;
        return int.TryParse(spriteName.Substring(baseName.Length + 1), out int index) ? index : -1;
    }

    private static void UpdateHitTime(AnimationClip clip, ClipEntry entry, float frameDuration, List<string> log)
    {
        if (entry.hitFrame < 0) return;

        float hitTime = (float)Math.Round(entry.hitFrame * frameDuration, 4);
        foreach (string guid in AssetDatabase.FindAssets("t:AttackDataSO"))
        {
            AttackDataSO attack = AssetDatabase.LoadAssetAtPath<AttackDataSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (attack == null || attack.AnimClip != clip) continue;

            SerializedObject serialized = new SerializedObject(attack);
            SerializedProperty property = serialized.FindProperty("hitTime");
            if (property == null || Mathf.Approximately(property.floatValue, hitTime)) continue;

            log.Add($"{attack.name}.hitTime {property.floatValue:0.000} -> {hitTime:0.000}");
            property.floatValue = hitTime;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    private static void EnsureState(string controllerPath, AnimationClip clip, List<string> log)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            log.Add($"WARNING missing controller {controllerPath}");
            return;
        }

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState child in machine.states)
        {
            if (child.state.name != clip.name) continue;
            if (child.state.motion != clip)
            {
                child.state.motion = clip;
                EditorUtility.SetDirty(controller);
            }
            return;
        }

        Vector3 position = new Vector3(600f, 40f + machine.states.Length * 45f, 0f);
        AnimatorState state = machine.AddState(clip.name, position);
        state.motion = clip;
        state.writeDefaultValues = true;
        EditorUtility.SetDirty(controller);
        log.Add($"added state {clip.name} to {Path.GetFileName(controllerPath)}");
    }

    public static void CreateFolders(string folder)
    {
        string[] parts = folder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
