using UnityEditor;
using UnityEngine;

// Tools > Project D > 7. Set Dark Knight Chain Out Times: fills AttackDataSO.chainOutTime of the 9 Dark Knight attacks
// with the time of their first RECOVERY frame, read from the clip's sprite keys (so it follows any retiming of the
// clip). Frame numbers = claude/dark_knight_anims.py (phase 'recover'). Run again after changing a clip's timing.
public static class EnemyChainTool
{
    private const string AttackFolder = "Assets/ScriptableObject/Enemy/DarkKnight/AttackData";

    // Attack -> first recovery frame (the frame after the follow-through).
    private static readonly (string attack, int frame)[] RecoveryFrames =
    {
        ("L1_DarkKnight", 14), ("L2_DarkKnight", 14), ("L3_DarkKnight", 12), ("L4_DarkKnight", 15), ("L5_DarkKnight", 14),
        ("H1_DarkKnight", 25), ("H2_DarkKnight", 26), ("H3_DarkKnight", 30), ("H4_DarkKnight", 27),
    };

    [MenuItem("Tools/Project D/Advanced/7. Set Dark Knight Chain Out Times", priority = 107)]
    public static void SetChainOutTimes()
    {
        string report = "";
        foreach ((string name, int frame) in RecoveryFrames)
        {
            AttackDataSO attack = AssetDatabase.LoadAssetAtPath<AttackDataSO>($"{AttackFolder}/{name}.asset");
            if (attack == null || attack.AnimClip == null)
            {
                report += $"{name}: asset or clip missing\n";
                continue;
            }

            float time = GetSpriteKeyTime(attack.AnimClip, frame);
            if (time < 0f)
            {
                report += $"{name}: clip has no sprite key {frame}\n";
                continue;
            }

            SerializedObject data = new SerializedObject(attack);
            data.FindProperty("chainOutTime").floatValue = time;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(attack);
            report += $"{name}: hit {attack.HitTime:0.###} s -> chain out {time:0.###} s (F{frame})\n";
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Chain Out] " + report);
        EditorUtility.DisplayDialog("Project D - Chain Out Times", report, "OK");
    }

    // Time of the index-th key of the clip's sprite curve (-1 if missing).
    private static float GetSpriteKeyTime(AnimationClip clip, int index)
    {
        foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
        {
            if (binding.type != typeof(SpriteRenderer) || binding.propertyName != "m_Sprite") continue;
            ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
            return index >= 0 && index < keys.Length ? keys[index].time : -1f;
        }
        return -1f;
    }
}
