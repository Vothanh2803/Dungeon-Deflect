using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Tools > Project D > Advanced > 17. Rebalance Enemy Damage (also run by Setup Everything) (developer 27/10).
// Without a single deflect the player (100 HP) falls in: normal enemies 3 Enemy turns (every combo 34-49), mini boss
// 2-3 (34-66), boss 2 (50-99). One Enemy turn = one combo.
//   Bone Knight 35-42 · Duelist 35-45 · Gate Warden 34-66 · Cursed Knight 58-92 (its 18-hit Combo05 x0.35).
// A value is written only while the asset still has the old number (a value tuned by hand is kept and reported).
public static class EnemyBalanceTool
{
    private const string Root = "Assets/ScriptableObject/Enemy";

    // Combo clips (one AttackData per combo, damage per hit in comboHits).
    private static readonly (string enemy, string id, int[] oldHits, int[] newHits)[] ComboClips =
    {
        ("BoneKnight", "C1", new[] { 4, 4, 5, 10 }, new[] { 7, 7, 8, 18 }),    // 40
        ("BoneKnight", "C2", new[] { 4, 4, 6, 5 }, new[] { 8, 8, 10, 9 }),     // 35
        ("BoneKnight", "C3", new[] { 5, 4, 5, 10 }, new[] { 8, 7, 8, 19 }),    // 42
        ("BoneKnight", "C4", new[] { 22 }, new[] { 38 }),
        ("Duelist", "C1", new[] { 4, 4, 4, 5 }, new[] { 8, 8, 9, 10 }),        // 35
        ("Duelist", "C2", new[] { 5, 5, 4, 13 }, new[] { 8, 8, 7, 22 }),       // 45
        ("Duelist", "C3", new[] { 4, 4, 4, 14 }, new[] { 7, 7, 7, 24 }),       // 45
        ("Duelist", "C4", new[] { 24 }, new[] { 42 }),
    };

    // Attacks shared by step combos (damage per hit; Warden L5 hits 3 times).
    private static readonly (string enemy, string id, float oldDamage, float newDamage)[] Attacks =
    {
        // Warden combos: 34 · 42 · 64 · 59 · 66 · 35 · 65
        ("Warden", "L1", 8, 17), ("Warden", "L2", 8, 17), ("Warden", "L3", 9, 16), ("Warden", "L4", 9, 16),
        ("Warden", "L5", 4, 6), ("Warden", "L6", 9, 16), ("Warden", "H1", 18, 26), ("Warden", "H2", 20, 30),
        ("Warden", "H3", 22, 32),
        // Cursed Knight combos: 78 · 58 · 66 · 78 · 92 (Combo05 x0.35)
        ("DarkKnight", "L1", 10, 12), ("DarkKnight", "L2", 10, 12), ("DarkKnight", "L3", 5, 6), ("DarkKnight", "L4", 5, 6),
        ("DarkKnight", "L5", 15, 18), ("DarkKnight", "H1", 20, 24), ("DarkKnight", "H2", 25, 30), ("DarkKnight", "H3", 15, 22),
        ("DarkKnight", "H4", 25, 30),
    };

    private static readonly (string enemy, string id, float oldScale, float newScale)[] ComboScales =
    {
        ("DarkKnight", "Combo05", 1f, 0.35f),   // 18 hits: 274 -> 92, still one combo short of a kill
    };

    [MenuItem("Tools/Project D/Advanced/17. Rebalance Enemy Damage", priority = 117)]
    public static void Menu()
    {
        string report = Apply();
        Debug.Log("[Enemy Damage] " + report);
        EditorUtility.DisplayDialog("Project D - Enemy Damage", report, "OK");
    }

    public static string Apply()
    {
        StringBuilder report = new StringBuilder();
        int changed = 0, done = 0;

        foreach (var clip in ComboClips)
        {
            string path = $"{Root}/{clip.enemy}/AttackData/{clip.id}_{clip.enemy}.asset";
            AttackDataSO data = AssetDatabase.LoadAssetAtPath<AttackDataSO>(path);
            if (data == null) continue;
            SerializedObject so = new SerializedObject(data);
            SerializedProperty hits = so.FindProperty("comboHits");
            int[] now = new int[hits.arraySize];
            for (int i = 0; i < now.Length; i++) now[i] = Mathf.RoundToInt(hits.GetArrayElementAtIndex(i).FindPropertyRelative("damage").floatValue);
            if (now.SequenceEqual(clip.newHits)) { done++; continue; }
            if (!now.SequenceEqual(clip.oldHits)) { report.AppendLine($"{clip.enemy} {clip.id}: tuned by hand ({string.Join("+", now)}), kept."); continue; }
            for (int i = 0; i < now.Length; i++) hits.GetArrayElementAtIndex(i).FindPropertyRelative("damage").floatValue = clip.newHits[i];
            so.FindProperty("damage").floatValue = clip.newHits.Sum();   // overview
            so.ApplyModifiedPropertiesWithoutUndo();
            changed++;
        }

        foreach (var attack in Attacks)
        {
            string path = $"{Root}/{attack.enemy}/AttackData/{attack.id}_{attack.enemy}.asset";
            AttackDataSO data = AssetDatabase.LoadAssetAtPath<AttackDataSO>(path);
            if (data == null) continue;
            SerializedObject so = new SerializedObject(data);
            SerializedProperty damage = so.FindProperty("damage");
            if (Mathf.Approximately(damage.floatValue, attack.newDamage)) { done++; continue; }
            if (!Mathf.Approximately(damage.floatValue, attack.oldDamage)) { report.AppendLine($"{attack.enemy} {attack.id}: tuned by hand ({damage.floatValue}), kept."); continue; }
            damage.floatValue = attack.newDamage;
            so.ApplyModifiedPropertiesWithoutUndo();
            changed++;
        }

        foreach (var scale in ComboScales)
        {
            string path = $"{Root}/{scale.enemy}/ComboData/{scale.id}_{scale.enemy}.asset";
            ComboDataSO combo = AssetDatabase.LoadAssetAtPath<ComboDataSO>(path);
            if (combo == null) continue;
            SerializedObject so = new SerializedObject(combo);
            SerializedProperty value = so.FindProperty("damageScale");
            if (value == null) continue;
            if (Mathf.Approximately(value.floatValue, scale.newScale)) { done++; continue; }
            if (!Mathf.Approximately(value.floatValue, scale.oldScale)) { report.AppendLine($"{scale.enemy} {scale.id}: damage scale tuned by hand ({value.floatValue}), kept."); continue; }
            value.floatValue = scale.newScale;
            so.ApplyModifiedPropertiesWithoutUndo();
            changed++;
        }

        AssetDatabase.SaveAssets();
        report.Insert(0, $"Enemy damage: {changed} values changed, {done} already up to date.\n");
        return report.ToString();
    }
}
