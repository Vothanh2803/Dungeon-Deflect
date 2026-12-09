using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

// The 3 new enemies (18/10): Bone Knight, Hollow Duelist, Gate Warden. Strips in Assets/GameAssets/<Name>/ (drawn by the
// art pipeline, see claude/*_CONCEPT.md). Run by Tools > Project D > Setup Everything, or alone (Advanced > 11):
//   1. art_manifest_enemies.json is written from the table below and imported like tool 1: Point, no compression,
//      Grid slicing, pivot at the feet (same as the Dark Knight, so every enemy stands on the same floor line),
//      12 fps clips <Action>_<Name> and their Animator states (Idle first = default state);
//   2. AttackData: created with the design numbers; when it already exists only the timing (clip, hit times, chain out)
//      is refreshed, damage / type tuned in the Inspector are kept;
//   3. ComboData: created only when missing (edit them freely afterwards). Heavy steps are ticked Can Counter.
//      Warden combos made before the shield (18/10) get their Raise Shield step once, only if still unchanged;
//      a redesigned enemy (oldCombos, e.g. the Duelist 21/10: 3-4 attacks per combo) has its combos rewritten once,
//      only those still equal to the old design, and the new ones added to its prefab list;
//   4. prefab Assets/Prefab/Enemy/<Name>.prefab (created when missing; an existing one only gets what it lacks).
//      The Warden gets EnemyShield (Raise Shield step -> its shield blocks the player's next attack action, BLOCK clip).
//      The Duelist gets EnemyTargetFx: C3's heavy (hit 4, Dia Kiem) spawns FX_GROUNDBLADE under the player (the blade
//      erupts on the hit). 27/10: the Duelist is combo clips too (C1-C4).
// The fights and their order: Stage1 (StageSetupTool / StageManager).
// 08/12: Stage 1 THE VILLAGE enemies (Apprentice, Woodcutter, Bramble Knight) are combo clips too; their fights: StageVillageSetupTool.
// 27/10 COMBO CLIPS (claude/bone_knight_combo.py): an enemy with comboClips gets, per clip, the strip <PREFIX>_C<n>.png
// -> clip C<n>_<Name>, one AttackData (AttackDataSO.comboHits: time / type / damage / Can Counter per hit) and one
// ComboData (C<n>_<Name>, a single step, Pick Weight / Posture Full Weight). Its prefab list becomes exactly those.
// removedSheets / removedCombos: the old design, deleted once (strip, clip + Animator state, AttackData, ComboData).
// 10/11: the Gate Warden is combo clips too (claude/warden_combo.py, C1-C4; C1 / C3 end with the Raise Shield step,
// C4's thrown spear = WARDEN_FX_SPEAR at the player, behind him). The Dark Knight gets combo clips (claude/dk_combo.py,
// C1-C6) as a COMBO-ONLY entry: its own art / controller / prefab stay as they are, only the combo sheets are imported
// into its controller (DARKKNIGHT.controller) and its prefab's combo list becomes the 6 combos. The old single attacks
// of both enemies (strips, clips, AttackData, ComboData) are no longer used; their files are kept.
public static class EnemySetupTool
{
    public const string ManifestPath = "Assets/GameAssets/_Manifests/art_manifest_enemies.json";
    private const float Fps = 12f;
    private const float RecoveryAfterAttack = 0.2f;
    private const float WorldScale = 9f;   // 1 art px = 0.09 units, like the Dark Knight
    // 27/10: combo clip sheets are grids of this many frames per row (a one-row strip of a long combo is wider than the
    // 8192 px max texture size and gets scaled down = blurry). claude/bone_knight_combo.py writes them.
    public const int ComboSheetCols = 8;

    private class Attack
    {
        public string id; public AttackType type; public float damage; public int[] hits; public int chainOut;
        public bool raisesShield;   // "Raise Shield" step: hits[0] = frame where the shield goes up
        public Attack(string id, AttackType type, float damage, int chainOut, params int[] hits)
        { this.id = id; this.type = type; this.damage = damage; this.chainOut = chainOut; this.hits = hits; }
    }

    private class Enemy
    {
        public string name, prefix, displayName;
        public int cellW, cellH;
        public float pivotX, pivotY;
        public float maxHP; public int maxPosture;
        public int oldMaxPosture;     // 27/10: an existing prefab still at this value gets maxPosture (tuned values kept)
        public float attackOffsetX;   // EnemyController: attack spot vs the scene's (Dark Knight) spot
        public bool hasShield;        // EnemyShield on the prefab (needed by Raise Shield steps)
        public Attack[] attacks;
        public string[][] combos;
        public string[][] oldCombos = new string[0][];   // previous design: combos still equal to it get the new one
        public TargetFx targetFx;                         // effect spawned at the player by one attack (EnemyTargetFx)
        public string[] extraSheets = new string[0];   // SHEET -> Action (imported, not in combos)
        public string[] fxSheets = new string[0];      // strips without a clip (sliced only)
        public ComboClip[] comboClips = new ComboClip[0];   // 27/10: whole combos drawn as one clip each
        public string controllerName;                       // 10/11: Animator controller file name (default = name)
        public bool comboOnly;                              // 10/11: only the combo clips (+ fx) are set up (Dark Knight)
        public string[] removedSheets = new string[0];      // old attacks to delete (strip, clip, state, AttackData)
        public string[] removedCombos = new string[0];      // old ComboData asset names to delete
    }

    private class TargetFx
    {
        public string attackId, sheet; public int erupt, crack;
        public int hitIndex = -1;   // attackId is a combo clip: the hit that spawns it (27/10)
        public int order = 12;      // sorting order: in front of the player (12) or behind him (8, 10/11 Warden spear)
        public TargetFx(string attackId, string sheet, int erupt, int crack)
        { this.attackId = attackId; this.sheet = sheet; this.erupt = erupt; this.crack = crack; }
    }

    private class ComboHitDef
    {
        public int frame; public AttackType type; public float damage;
        public ComboHitDef(int frame, AttackType type, float damage) { this.frame = frame; this.type = type; this.damage = damage; }
    }

    private class ComboClip
    {
        public string id; public ComboHitDef[] hits; public float pickWeight = 1f, postureFullWeight = 1f;
        public bool raiseShieldAfter;   // 10/11 Warden: a second step after the clip = the RaiseShield attack
        public ComboClip(string id, params ComboHitDef[] hits) { this.id = id; this.hits = hits; }
    }

    private static ComboHitDef CL(int frame, float damage) => new ComboHitDef(frame, AttackType.Light, damage);
    private static ComboHitDef CH(int frame, float damage) => new ComboHitDef(frame, AttackType.Heavy, damage);

    private static Attack L(string id, float damage, int chainOut, params int[] hits) => new Attack(id, AttackType.Light, damage, chainOut, hits);
    private static Attack H(string id, float damage, int chainOut, params int[] hits) => new Attack(id, AttackType.Heavy, damage, chainOut, hits);
    // Clip <id>_<Name> comes from extraSheets. No damage, never countered.
    private static Attack Shield(string id, int raiseFrame) => new Attack(id, AttackType.Light, 0f, 0, raiseFrame) { raisesShield = true };

    // Numbers: claude/BONE_KNIGHT_CONCEPT.md, DUELIST_CONCEPT.md, WARDEN_CONCEPT.md (hit / chain out = frame at 12 fps).
    private static readonly Enemy[] Enemies =
    {
        new Enemy
        {
            name = "BoneKnight", prefix = "BONE_KNIGHT", displayName = "BONE KNIGHT", cellW = 160, cellH = 84,
            pivotX = 0.5f, pivotY = 22f / 84f, maxHP = 90f, maxPosture = 120, oldMaxPosture = 80, attackOffsetX = -0.9f,
            // 27/10 (developer): the combos are whole clips (claude/bone_knight_combo.py, BONE_KNIGHT_CONCEPT "Combo một
            // clip"); the old L1-L4 / H1 attacks and their 6 combos are removed. Hit frames at 12 fps.
            attacks = new Attack[0],
            combos = new string[0][],
            comboClips = new[]
            {
                // 27/10 damage x~1.75 (EnemyBalanceTool): 3 Enemy turns without a deflect
                // 08/12 (developer, claude/CASTLE_COMBO_CONCEPT_0812.md): C1-C3 redrawn on the Dark Knight's beats
                new ComboClip("C1", CL(11, 11), CL(18, 11), CL(28, 13)),             // Quét bổ = DK C4 hits 1-3
                new ComboClip("C2", CL(10, 10), CL(21, 10), CH(39, 20)),             // Bổ nát = DK C1
                new ComboClip("C3", CL(11, 11), CL(20, 11), CL(30, 13)),             // Thử sức = DK C5 without its crush
                new ComboClip("C4", CH(15, 38)) { pickWeight = 0.35f, postureFullWeight = 6f },   // Nhảy bổ: the lone heavy
            },
            removedSheets = new[] { "L1", "L2", "L3", "L4", "H1" },
            removedCombos = new[] { "Combo01", "Combo02", "Combo03", "Combo04", "Combo05", "Combo06" },
        },
        new Enemy
        {
            name = "Duelist", prefix = "DUELIST", displayName = "HOLLOW DUELIST", cellW = 128, cellH = 84,
            pivotX = 0.5f, pivotY = 22f / 84f, maxHP = 110f, maxPosture = 100, oldMaxPosture = 60, attackOffsetX = 0.2f,
            // 27/10 (developer): the combos are whole clips (claude/duelist_combo.py, DUELIST_CONCEPT "Combo một clip").
            // The old L1-L4 / H1-H2 attacks and Combo01-06 are no longer used (their files are kept). Hit frames at 12 fps.
            attacks = new Attack[0],
            combos = new string[0][],
            comboClips = new[]
            {
                new ComboClip("C1", CL(8, 10), CL(17, 10), CL(32, 15)),              // 08/12 Thủ thế = Warden C1 hits 1-3
                new ComboClip("C2", CL(8, 8), CL(19, 8), CL(25, 7), CH(45, 22)),     // Chém bổ: cut, late thrust, sweep, Xuyên tâm
                new ComboClip("C3", CL(11, 9), CL(17, 9), CH(35, 24)),               // 08/12 Đâm liên tục: 2 thrusts 0.5 s apart, Địa Kiếm
                new ComboClip("C4", CH(22, 42)) { pickWeight = 0.35f, postureFullWeight = 6f },   // Sao băng: the lone heavy
            },
            fxSheets = new[] { "DUELIST_FX_GROUNDBLADE:64:120" },
            targetFx = new TargetFx("C3", "FX_GROUNDBLADE", 11, 13) { hitIndex = 2 },   // C3 hit 3 (Địa Kiếm; 08/12: 2 thrusts before it)
        },
        new Enemy
        {
            name = "Warden", prefix = "WARDEN", displayName = "GATE WARDEN", cellW = 144, cellH = 120,
            pivotX = 0.5417f, pivotY = 0.0667f, maxHP = 220f, maxPosture = 140, attackOffsetX = 0.8f, hasShield = true,
            // 10/11 (developer): the combos are whole clips (claude/warden_combo.py, WARDEN_COMBO_0711); the spear only
            // THRUSTS (no sweep, no slam). The old L1-L6 / H1-H3 attacks and Combo01-07 are no longer used (files kept).
            attacks = new[] { Shield("RaiseShield", 2) },   // RAISE_SHIELD F2 = the shield is up (WARDEN_CONCEPT §7)
            combos = new string[0][],
            comboClips = new[]
            {
                new ComboClip("C1", CL(8, 11), CL(17, 11), CL(32, 13), CH(50, 24)) { raiseShieldAfter = true },   // 08/12 Thủ thế + húc khiên
                new ComboClip("C2", CL(8, 10), CL(21, 11), CH(39, 24)),                                     // Húc khiên
                new ComboClip("C3", CL(7, 9), CL(13, 9), CH(33, 26)) { raiseShieldAfter = true },            // Mưa giáo (08/12: 2 thrusts 0.5 s apart)
                new ComboClip("C4", CL(12, 10), CH(28, 30)) { pickWeight = 0.5f, postureFullWeight = 4f },  // Ném giáo
            },
            fxSheets = new[] { "WARDEN_FX_SPEAR:144:120" },
            targetFx = new TargetFx("C4", "FX_SPEAR", 1, -1) { hitIndex = 0, order = 8 },   // the thrown spear, behind him
            extraSheets = new[] { "BLOCK:Block", "RAISE_SHIELD:RaiseShield" },
        },
        new Enemy
        {
            // 10/11: combo clips only (claude/dk_combo.py, DK_COMBO_0911). Pivot / cell as the Dark Knight strips.
            name = "DarkKnight", prefix = "DARK_KNIGHT", displayName = "CURSED KNIGHT", cellW = 160, cellH = 128,
            pivotX = 0.5f, pivotY = 0.0625f, controllerName = "DARKKNIGHT", comboOnly = true,
            attacks = new Attack[0],
            combos = new string[0][],
            comboClips = new[]
            {
                new ComboClip("C1", CL(10, 10), CL(21, 12), CH(39, 26)),                       // Bổ nát
                new ComboClip("C2", CL(10, 12), CL(18, 12), CH(38, 28)),                       // Xoay nặng (08/12: thrust, slam, spin)
                new ComboClip("C3", CL(11, 12), CL(20, 10), CH(45, 30)),                       // Trời giáng
                new ComboClip("C4", CL(11, 10), CL(18, 10), CL(28, 11), CL(38, 11), CL(48, 11)),   // Bão kiếm (08/12: 5 Lights, no ram / rising cut)
                new ComboClip("C5", CL(11, 10), CL(20, 10), CL(30, 12), CH(48, 24)),           // Thử sức + bổ nát (08/12)
                new ComboClip("C6", CH(25, 42)) { pickWeight = 0.35f, postureFullWeight = 6f },   // Huyết kiếm: the lone special heavy
            },
        },
        // ---- Stage 1 "THE VILLAGE" (08/12, claude/STAGE1_FOREST_CONCEPT.md, art claude/s1_*_build.py): every hit is Light
        // (tap deflect only, no Counter). Damage (developer 08/12): the player (100 HP, 1 combo per Enemy turn) falls
        // without a single deflect in 5-6 Enemy turns to the Apprentice (combos 18-20), 4-5 to the Woodcutter (22-26),
        // 3-4 to the Bramble Knight (32-35). attackOffsetX: idle front 27 / 19 / 23 art px vs the Dark Knight's 31.
        new Enemy
        {
            name = "Apprentice", prefix = "APPRENTICE", displayName = "THE APPRENTICE", cellW = 128, cellH = 96,
            pivotX = 0.5f, pivotY = 8f / 96f, maxHP = 70f, maxPosture = 70, attackOffsetX = -0.4f,
            attacks = new Attack[0],
            combos = new string[0][],
            comboClips = new[]
            {
                // 08/12 (developer): every combo has at least 3 hits - C1 / C3 got a 3rd (totals kept)
                new ComboClip("C1", CL(7, 6), CL(17, 6), CL(27, 6)),       // chém xéo · xéo · ngang          18
                new ComboClip("C2", CL(9, 6), CL(19, 6), CL(29, 7)),       // chém ngang · xéo · ngang       19
                new ComboClip("C3", CL(11, 7), CL(21, 7), CL(31, 6)),      // lao tới chém · xéo · ngang     20
            },
        },
        new Enemy
        {
            name = "Woodcutter", prefix = "WOODCUTTER", displayName = "WOODCUTTER", cellW = 160, cellH = 112,
            pivotX = 0.5f, pivotY = 8f / 112f, maxHP = 100f, maxPosture = 90, attackOffsetX = -1.1f,
            attacks = new Attack[0],
            combos = new string[0][],
            comboClips = new[]
            {
                // 08/12 (developer): every combo has at least 3 hits - C1 / C3 got a 3rd (totals kept)
                new ComboClip("C1", CL(10, 8), CL(23, 8), CL(36, 8)),      // bổ · bổ · bổ                   24
                new ComboClip("C2", CL(10, 8), CL(23, 8), CL(36, 10)),     // ngang · ngang ngược · bổ       26
                new ComboClip("C3", CL(12, 8), CL(25, 7), CL(38, 7)),      // lao tới bổ · chém ngang · bổ   22
            },
        },
        new Enemy
        {
            name = "BrambleKnight", prefix = "BRAMBLE_KNIGHT", displayName = "BRAMBLE KNIGHT", cellW = 192, cellH = 128,
            pivotX = 0.5f, pivotY = 8f / 128f, maxHP = 180f, maxPosture = 120, attackOffsetX = -0.7f,
            attacks = new Attack[0],
            combos = new string[0][],
            comboClips = new[]
            {
                new ComboClip("C1", CL(11, 7), CL(24, 7), CL(34, 8), CL(46, 10)),                 // bổ · bổ · xéo · đâm kích          32
                new ComboClip("C2", CL(12, 6), CL(25, 6), CL(38, 6), CL(51, 7), CL(63, 9)),       // lao chém · ngang · ngược · bổ · đâm thấp 34
                new ComboClip("C3", CL(10, 5), CL(20, 6), CL(30, 6), CL(42, 8), CL(54, 10)),      // ngang · lao chém · xéo · gai trồi · nhảy bổ 35
            },
            fxSheets = new[] { "BRAMBLE_KNIGHT_FX_THORNS:64:96" },
            targetFx = new TargetFx("C3", "FX_THORNS", 4, -1) { hitIndex = 3 },   // C3 hit 4 (gai trồi): spawned 4 frames before (F38)
        },
        // ---- Tutorial enemy (08/12, claude/TUTORIAL_2STAGES_0812.md, art claude/s1_tk_*.py): THE MASTER-AT-ARMS, the old
        // sword instructor. C1 = his one LIGHT (Tutorial 1), C2 = his one HEAVY (Tutorial 2, can counter; red outline pulse
        // baked, blood mark by HeavyMarkView). No death: the DEATH strip is his IDLE (at 0 HP he stays on guard).
        // HP / damage are the free-play numbers; lesson hits cost no HP (TutorialDirector). Idle front 35 art px (the
        // waster's point) vs the Dark Knight's 31.
        new Enemy
        {
            name = "MasterAtArms", prefix = "MASTER_AT_ARMS", displayName = "THE MASTER",   // 09/12 (developer): "The Master"
            cellW = 160, cellH = 112,
            pivotX = 0.5f, pivotY = 8f / 112f, maxHP = 60f, maxPosture = 40, attackOffsetX = -0.7f,   // 08/12: art 0.52 (Apprentice size); stands with its front foot at the forest tree, the cut lands on the player's body
            attacks = new Attack[0],
            combos = new string[0][],
            comboClips = new[]
            {
                new ComboClip("C1", CL(9, 4)),                                                   // LIGHT: chém xéo
                new ComboClip("C2", CH(20, 10)) { pickWeight = 0.5f, postureFullWeight = 4f },   // HEAVY: bổ thẳng hai tay
            },
        },
    };

    // Reactions every enemy has: SHEET -> Animator state / clip action.
    private static readonly string[][] Reactions =
    {
        new[] { "IDLE", "Idle" }, new[] { "HURT", "Hurt" }, new[] { "STAGGER", "Stagger" },
        new[] { "STAGGER_LOOP", "StaggerLoop" }, new[] { "RECOVER", "Recover" }, new[] { "DEATH", "Death" },
    };

    // ---------- Menu ----------

    [MenuItem("Tools/Project D/Advanced/11. Set Up New Enemies (art, data, prefabs)", priority = 111)]
    public static void SetupMenu()
    {
        string report = SetupAll();
        Debug.Log("[Enemies] " + report);
        EditorUtility.DisplayDialog("Project D - Enemies", report, "OK");
    }

    // ---------- Setup ----------

    public static string SetupAll()
    {
        StringBuilder report = new StringBuilder();
        List<Enemy> ready = new List<Enemy>();
        foreach (Enemy enemy in Enemies)
        {
            if (File.Exists(SheetPath(enemy, "IDLE"))) ready.Add(enemy);
            else report.AppendLine($"{enemy.name}: no {SheetPath(enemy, "IDLE")}, skipped.");
        }
        if (ready.Count == 0) return report.ToString();

        foreach (Enemy enemy in ready)
        {
            EnsureController(enemy);
            string removed = RemoveOldDesign(enemy);
            if (removed.Length > 0) report.AppendLine(removed);
        }
        WriteManifest(ready);
        AssetDatabase.ImportAsset(ManifestPath, ImportAssetOptions.ForceUpdate);
        if (!ArtImportTool.Import(ManifestPath, out string importReport)) report.AppendLine("Art import had problems:\n" + importReport);

        foreach (Enemy enemy in ready)
        {
            if (enemy.comboOnly)
            {
                List<ComboDataSO> clipCombos = SetupComboClips(enemy, new Dictionary<string, AttackDataSO>());
                report.AppendLine($"{enemy.name}: {clipCombos.Count} combo clips, {SetupComboList(enemy, clipCombos)}");
                continue;
            }
            SetDefaultIdle(enemy);
            Dictionary<string, AttackDataSO> attacks = SetupAttacks(enemy);
            List<ComboDataSO> combos = SetupCombos(enemy, attacks, out int shieldStepsAdded, out int redesigned);
            combos.AddRange(SetupComboClips(enemy, attacks));
            string prefab = SetupPrefab(enemy, combos, attacks);
            report.AppendLine($"{enemy.name}: {attacks.Count} attacks, {combos.Count} combos, {prefab}");
            if (redesigned > 0) report.AppendLine($"{enemy.name}: {redesigned} unchanged combos rewritten to the new design.");
            if (shieldStepsAdded > 0) report.AppendLine($"{enemy.name}: Raise Shield step added to {shieldStepsAdded} unchanged combos.");
        }
        report.AppendLine(EnsureDarkKnightPosture());
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static string AssetFolder(Enemy enemy) => $"Assets/GameAssets/{enemy.name}";
    private static string SheetPath(Enemy enemy, string sheet) => $"{AssetFolder(enemy)}/{enemy.prefix}_{sheet}.png";
    private static string AnimFolder(Enemy enemy) => $"Assets/Animations/Enemy/{enemy.name}";
    private static string ControllerPath(Enemy enemy) => $"{AnimFolder(enemy)}/{enemy.controllerName ?? enemy.name}.controller";
    private static string DataFolder(Enemy enemy, string kind) => $"Assets/ScriptableObject/Enemy/{enemy.name}/{kind}";
    public static string PrefabPath(string enemyName) => $"Assets/Prefab/Enemy/{enemyName}.prefab";

    private static void EnsureController(Enemy enemy)
    {
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath(enemy)) != null) return;
        ArtImportTool.CreateFolders(AnimFolder(enemy));
        AnimatorController.CreateAnimatorControllerAtPath(ControllerPath(enemy));
    }

    private static void SetDefaultIdle(Enemy enemy)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath(enemy));
        if (controller == null) return;
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState child in machine.states)
        {
            if (child.state.name != $"Idle_{enemy.name}") continue;
            if (machine.defaultState != child.state)
            {
                machine.defaultState = child.state;
                EditorUtility.SetDirty(controller);
            }
            return;
        }
    }

    // Manifest for ArtImportTool: every strip of the enemy + one clip per strip (frames = PNG width / cell width).
    private static void WriteManifest(List<Enemy> enemies)
    {
        List<ArtImportTool.TextureEntry> textures = new List<ArtImportTool.TextureEntry>();
        List<ArtImportTool.ClipEntry> clips = new List<ArtImportTool.ClipEntry>();
        foreach (Enemy enemy in enemies)
        {
            List<string[]> sheets = enemy.comboOnly ? new List<string[]>()   // combo-only: its own art stays as it is
                                                    : new List<string[]>(Reactions);   // Idle first: the default state
            foreach (Attack attack in enemy.attacks)
                if (!attack.raisesShield) sheets.Add(new[] { attack.id, attack.id });   // shield clips: extraSheets
            foreach (ComboClip comboClip in enemy.comboClips) sheets.Add(new[] { comboClip.id, comboClip.id });
            foreach (string extra in enemy.extraSheets) sheets.Add(extra.Split(':'));

            foreach (string[] sheet in sheets)
            {
                string path = SheetPath(enemy, sheet[0]);
                bool isGrid = System.Array.Exists(enemy.comboClips, c => c.id == sheet[0]);
                int frames = isGrid ? CountGridFrames(path, enemy.cellW, enemy.cellH) : ReadPngWidth(path) / enemy.cellW;
                if (frames <= 0) continue;
                ArtImportTool.TextureEntry texture = Texture(path, enemy.cellW, enemy.cellH, frames, enemy.pivotX, enemy.pivotY);
                if (isGrid) texture.cols = ComboSheetCols;
                textures.Add(texture);

                ArtImportTool.ClipEntry clip = new ArtImportTool.ClipEntry
                {
                    clip = $"{sheet[1]}_{enemy.name}",
                    folder = AnimFolder(enemy),
                    controller = ControllerPath(enemy),
                    sheets = new[] { path },
                    fps = Fps,
                    loop = sheet[1] == "Idle" || sheet[1] == "StaggerLoop",
                    frames = new ArtImportTool.FrameRef[frames],
                };
                for (int i = 0; i < frames; i++) clip.frames[i] = new ArtImportTool.FrameRef { s = 0, i = i };
                clips.Add(clip);
            }

            foreach (string fx in enemy.fxSheets)   // NAME:cellW:cellH, sprites only
            {
                string[] parts = fx.Split(':');
                string path = $"{AssetFolder(enemy)}/{parts[0]}.png";
                int cellW = int.Parse(parts[1]);
                int frames = ReadPngWidth(path) / cellW;
                if (frames > 0) textures.Add(Texture(path, cellW, int.Parse(parts[2]), frames, 0.5f, 0.5f));
            }
        }

        ArtImportTool.ArtManifest manifest = new ArtImportTool.ArtManifest { textures = textures.ToArray(), clips = clips.ToArray() };
        File.WriteAllText(ManifestPath, JsonUtility.ToJson(manifest, true));
    }

    private static ArtImportTool.TextureEntry Texture(string path, int cellW, int cellH, int frames, float pivotX, float pivotY)
    {
        return new ArtImportTool.TextureEntry
        {
            path = path, ppu = 100f, cellW = cellW, cellH = cellH, frames = frames, pivotX = pivotX, pivotY = pivotY,
        };
    }

    // Frames of a grid sheet (ComboSheetCols per row, row by row from the top left): up to the last cell that is not
    // empty (combo clips always end on IDLE F0, so no trailing empty frame is lost). 0 when the file is missing.
    private static int CountGridFrames(string path, int cellW, int cellH)
    {
        if (!File.Exists(path)) return 0;
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!texture.LoadImage(File.ReadAllBytes(path))) return 0;
            int rows = texture.height / cellH;
            Color32[] pixels = texture.GetPixels32();
            int last = -1;
            for (int i = 0; i < rows * ComboSheetCols; i++)
            {
                int x0 = (i % ComboSheetCols) * cellW, y0 = texture.height - (i / ComboSheetCols + 1) * cellH;
                if (x0 + cellW > texture.width) continue;
                bool any = false;
                for (int y = y0; y < y0 + cellH && !any; y++)
                    for (int x = x0; x < x0 + cellW; x++)
                        if (pixels[y * texture.width + x].a > 0) { any = true; break; }
                if (any) last = i;
            }
            return last + 1;
        }
        finally
        {
            Object.DestroyImmediate(texture);
        }
    }

    // PNG header: the width is the big-endian int at byte 16. 0 when the file is missing.
    private static int ReadPngWidth(string path)
    {
        if (!File.Exists(path)) return 0;
        using (FileStream stream = File.OpenRead(path))
        {
            byte[] header = new byte[24];
            if (stream.Read(header, 0, 24) < 24) return 0;
            return (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        }
    }

    private static Dictionary<string, AttackDataSO> SetupAttacks(Enemy enemy)
    {
        Dictionary<string, AttackDataSO> result = new Dictionary<string, AttackDataSO>();
        string folder = DataFolder(enemy, "AttackData");
        ArtImportTool.CreateFolders(folder);
        foreach (Attack attack in enemy.attacks)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimFolder(enemy)}/{attack.id}_{enemy.name}.anim");
            if (clip == null) continue;

            string path = $"{folder}/{attack.id}_{enemy.name}.asset";
            AttackDataSO data = AssetDatabase.LoadAssetAtPath<AttackDataSO>(path);
            bool isNew = data == null;
            if (isNew)
            {
                data = ScriptableObject.CreateInstance<AttackDataSO>();
                AssetDatabase.CreateAsset(data, path);
            }

            SerializedObject serialized = new SerializedObject(data);
            serialized.FindProperty("animClip").objectReferenceValue = clip;
            if (isNew)
            {
                serialized.FindProperty("attackType").enumValueIndex = (int)attack.type;
                serialized.FindProperty("damage").floatValue = attack.damage;
            }
            serialized.FindProperty("hitTime").floatValue = Seconds(attack.hits[0]);
            serialized.FindProperty("chainOutTime").floatValue = Seconds(attack.chainOut);
            serialized.FindProperty("raisesShield").boolValue = attack.raisesShield;
            SerializedProperty extra = serialized.FindProperty("extraHitTimes");
            extra.arraySize = attack.hits.Length - 1;
            for (int i = 1; i < attack.hits.Length; i++) extra.GetArrayElementAtIndex(i - 1).floatValue = Seconds(attack.hits[i]);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            result[attack.id] = data;
        }
        return result;
    }

    private static float Seconds(int frame) => (float)System.Math.Round(frame / Fps, 4);

    private static List<ComboDataSO> SetupCombos(Enemy enemy, Dictionary<string, AttackDataSO> attacks, out int shieldStepsAdded,
                                                 out int redesigned)
    {
        List<ComboDataSO> result = new List<ComboDataSO>();
        shieldStepsAdded = 0;
        redesigned = 0;
        string folder = DataFolder(enemy, "ComboData");
        ArtImportTool.CreateFolders(folder);
        for (int c = 0; c < enemy.combos.Length; c++)
        {
            string path = $"{folder}/Combo{c + 1:00}_{enemy.name}.asset";
            ComboDataSO combo = AssetDatabase.LoadAssetAtPath<ComboDataSO>(path);
            if (combo == null)
            {
                combo = ScriptableObject.CreateInstance<ComboDataSO>();
                AssetDatabase.CreateAsset(combo, path);
                WriteSteps(combo, enemy.combos[c], attacks);
            }
            else if (c < enemy.oldCombos.Length && IsDesign(combo, enemy.oldCombos[c], attacks)
                     && !IsDesign(combo, enemy.combos[c], attacks))
            {
                WriteSteps(combo, enemy.combos[c], attacks);
                redesigned++;
            }
            else if (AddShieldSteps(combo, enemy.combos[c], attacks)) shieldStepsAdded++;
            result.Add(combo);
        }
        return result;
    }

    private static void WriteSteps(ComboDataSO combo, string[] ids, Dictionary<string, AttackDataSO> attacks)
    {
        List<AttackDataSO> design = new List<AttackDataSO>();   // attacks whose clip is missing are left out
        foreach (string id in ids)
            if (attacks.TryGetValue(id, out AttackDataSO attack)) design.Add(attack);

        SerializedObject serialized = new SerializedObject(combo);
        SerializedProperty steps = serialized.FindProperty("comboSteps");
        steps.arraySize = design.Count;
        for (int s = 0; s < design.Count; s++) FillStep(steps.GetArrayElementAtIndex(s), design[s]);
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    // The combo holds exactly these attacks in this order (recovery / Can Counter not compared).
    private static bool IsDesign(ComboDataSO combo, string[] ids, Dictionary<string, AttackDataSO> attacks)
    {
        SerializedProperty steps = new SerializedObject(combo).FindProperty("comboSteps");
        if (steps.arraySize != ids.Length) return false;
        for (int s = 0; s < ids.Length; s++)
        {
            if (!attacks.TryGetValue(ids[s], out AttackDataSO attack)) return false;
            if (steps.GetArrayElementAtIndex(s).FindPropertyRelative("attackData").objectReferenceValue != attack) return false;
        }
        return true;
    }

    private static void FillStep(SerializedProperty step, AttackDataSO attack)
    {
        step.FindPropertyRelative("attackData").objectReferenceValue = attack;
        step.FindPropertyRelative("recoveryAfterAttack").floatValue = RecoveryAfterAttack;
        step.FindPropertyRelative("canCounter").boolValue = attack != null && attack.AttackType == AttackType.Heavy && !attack.RaisesShield;
    }

    // Combos made before the shield was coded (18/10) get their Raise Shield step(s), only when the developer has not
    // changed them: same attacks in the same order as the design without its shield steps. Tuned values are kept.
    private static bool AddShieldSteps(ComboDataSO combo, string[] design, Dictionary<string, AttackDataSO> attacks)
    {
        List<int> shieldIndexes = new List<int>();
        List<AttackDataSO> others = new List<AttackDataSO>();
        for (int s = 0; s < design.Length; s++)
        {
            if (!attacks.TryGetValue(design[s], out AttackDataSO attack)) return false;
            if (attack.RaisesShield) shieldIndexes.Add(s);
            else others.Add(attack);
        }
        if (shieldIndexes.Count == 0) return false;

        SerializedObject serialized = new SerializedObject(combo);
        SerializedProperty steps = serialized.FindProperty("comboSteps");
        if (steps.arraySize != others.Count) return false;   // already has them, or edited
        for (int i = 0; i < others.Count; i++)
            if (steps.GetArrayElementAtIndex(i).FindPropertyRelative("attackData").objectReferenceValue != others[i]) return false;

        foreach (int index in shieldIndexes)   // ascending: every index is already right when it is inserted
        {
            if (index >= steps.arraySize) steps.arraySize = index + 1;
            else steps.InsertArrayElementAtIndex(index);
            FillStep(steps.GetArrayElementAtIndex(index), attacks[design[index]]);
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return true;
    }

    // ---------- Combo clips (27/10) ----------

    // One AttackData + one single-step ComboData per combo clip. AttackData: clip and hit times always refreshed; hit types
    // and damage written when new or when the number of hits changed (tuned damage is kept otherwise). ComboData:
    // created when missing (weights set then; edit them freely afterwards), its step always points at the clip.
    private static List<ComboDataSO> SetupComboClips(Enemy enemy, Dictionary<string, AttackDataSO> attacks)
    {
        List<ComboDataSO> result = new List<ComboDataSO>();
        if (enemy.comboClips.Length == 0) return result;
        string attackFolder = DataFolder(enemy, "AttackData");
        string comboFolder = DataFolder(enemy, "ComboData");
        ArtImportTool.CreateFolders(attackFolder);
        ArtImportTool.CreateFolders(comboFolder);
        foreach (ComboClip def in enemy.comboClips)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimFolder(enemy)}/{def.id}_{enemy.name}.anim");
            if (clip == null) continue;

            string attackPath = $"{attackFolder}/{def.id}_{enemy.name}.asset";
            AttackDataSO data = AssetDatabase.LoadAssetAtPath<AttackDataSO>(attackPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<AttackDataSO>();
                AssetDatabase.CreateAsset(data, attackPath);
            }
            SerializedObject serialized = new SerializedObject(data);
            bool isHeavy = System.Array.Exists(def.hits, h => h.type == AttackType.Heavy);
            float total = 0f;
            foreach (ComboHitDef h in def.hits) total += h.damage;
            serialized.FindProperty("animClip").objectReferenceValue = clip;
            serialized.FindProperty("attackType").enumValueIndex = (int)(isHeavy ? AttackType.Heavy : AttackType.Light);
            serialized.FindProperty("damage").floatValue = total;                       // overview only
            serialized.FindProperty("hitTime").floatValue = Seconds(def.hits[0].frame);
            serialized.FindProperty("chainOutTime").floatValue = 0f;
            serialized.FindProperty("raisesShield").boolValue = false;
            SerializedProperty extra = serialized.FindProperty("extraHitTimes");
            extra.arraySize = def.hits.Length - 1;
            for (int i = 1; i < def.hits.Length; i++) extra.GetArrayElementAtIndex(i - 1).floatValue = Seconds(def.hits[i].frame);
            SerializedProperty hits = serialized.FindProperty("comboHits");
            bool rewrite = hits.arraySize != def.hits.Length;
            // 08/12: a redrawn clip with as many hits but other hit types (Dark Knight C5 gained its Heavy) takes the table
            // damage too
            for (int i = 0; i < hits.arraySize && !rewrite; i++)
                rewrite = hits.GetArrayElementAtIndex(i).FindPropertyRelative("attackType").enumValueIndex != (int)def.hits[i].type;
            hits.arraySize = def.hits.Length;
            for (int i = 0; i < def.hits.Length; i++)
            {
                SerializedProperty hit = hits.GetArrayElementAtIndex(i);
                hit.FindPropertyRelative("time").floatValue = Seconds(def.hits[i].frame);
                hit.FindPropertyRelative("attackType").enumValueIndex = (int)def.hits[i].type;
                hit.FindPropertyRelative("canCounter").boolValue = def.hits[i].type == AttackType.Heavy;
                if (rewrite) hit.FindPropertyRelative("damage").floatValue = def.hits[i].damage;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();

            string comboPath = $"{comboFolder}/{def.id}_{enemy.name}.asset";
            ComboDataSO combo = AssetDatabase.LoadAssetAtPath<ComboDataSO>(comboPath);
            bool isNew = combo == null;
            if (isNew)
            {
                combo = ScriptableObject.CreateInstance<ComboDataSO>();
                AssetDatabase.CreateAsset(combo, comboPath);
            }
            SerializedObject comboData = new SerializedObject(combo);
            SerializedProperty steps = comboData.FindProperty("comboSteps");
            // 10/11 Warden: the clip, then the Raise Shield step (its own clip, no damage)
            bool shieldStep = def.raiseShieldAfter && attacks.TryGetValue("RaiseShield", out AttackDataSO raise);
            int oldSize = steps.arraySize;
            steps.arraySize = shieldStep ? 2 : 1;
            SerializedProperty step = steps.GetArrayElementAtIndex(0);
            step.FindPropertyRelative("attackData").objectReferenceValue = data;
            if (isNew) step.FindPropertyRelative("recoveryAfterAttack").floatValue = RecoveryAfterAttack;
            step.FindPropertyRelative("canCounter").boolValue = false;                 // per hit: comboHits
            if (shieldStep)
            {
                SerializedProperty shield = steps.GetArrayElementAtIndex(1);
                shield.FindPropertyRelative("attackData").objectReferenceValue = attacks["RaiseShield"];
                if (isNew || oldSize < 2) shield.FindPropertyRelative("recoveryAfterAttack").floatValue = RecoveryAfterAttack;
                shield.FindPropertyRelative("canCounter").boolValue = false;
            }
            if (isNew)
            {
                comboData.FindProperty("pickWeight").floatValue = def.pickWeight;
                comboData.FindProperty("postureFullWeight").floatValue = def.postureFullWeight;
            }
            comboData.ApplyModifiedPropertiesWithoutUndo();
            result.Add(combo);
        }
        return result;
    }

    // The old design of an enemy redrawn as combo clips: strips, clips, Animator states, AttackData and ComboData are
    // deleted (developer 27/10: "bỏ hoàn toàn animation cũ"). Nothing happens once they are gone.
    private static string RemoveOldDesign(Enemy enemy)
    {
        List<string> removed = new List<string>();
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath(enemy));
        foreach (string sheet in enemy.removedSheets)
        {
            string state = $"{sheet}_{enemy.name}";
            if (controller != null)
            {
                AnimatorStateMachine machine = controller.layers[0].stateMachine;
                foreach (ChildAnimatorState child in machine.states)
                {
                    if (child.state.name != state) continue;
                    machine.RemoveState(child.state);
                    EditorUtility.SetDirty(controller);
                    removed.Add($"state {state}");
                    break;
                }
            }
            foreach (string path in new[] { $"{AnimFolder(enemy)}/{state}.anim", $"{DataFolder(enemy, "AttackData")}/{state}.asset",
                                            SheetPath(enemy, sheet) })
                if (AssetDatabase.LoadMainAssetAtPath(path) != null && AssetDatabase.DeleteAsset(path)) removed.Add(path);
        }
        foreach (string combo in enemy.removedCombos)
        {
            string path = $"{DataFolder(enemy, "ComboData")}/{combo}_{enemy.name}.asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) != null && AssetDatabase.DeleteAsset(path)) removed.Add(path);
        }
        if (removed.Count == 0) return "";
        AssetDatabase.SaveAssets();
        return $"{enemy.name}: old design removed ({removed.Count}): " + string.Join(", ", removed);
    }

    private static string SetupPrefab(Enemy enemy, List<ComboDataSO> combos, Dictionary<string, AttackDataSO> attacks)
    {
        string path = PrefabPath(enemy.name);
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath(enemy));
        Sprite[] idle = ArtImportTool.LoadStripSprites(SheetPath(enemy, "IDLE"));

        bool isNew = AssetDatabase.LoadAssetAtPath<GameObject>(path) == null;
        GameObject root = isNew ? new GameObject(enemy.name) : PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (isNew) root.transform.localScale = Vector3.one * WorldScale;

            SpriteRenderer spriteRenderer = GetOrAdd<SpriteRenderer>(root);
            if (spriteRenderer.sprite == null && idle.Length > 0) spriteRenderer.sprite = idle[0];
            if (isNew) spriteRenderer.sortingOrder = 5;

            Animator animator = GetOrAdd<Animator>(root);
            if (animator.runtimeAnimatorController == null) animator.runtimeAnimatorController = controller;

            Health health = GetOrAdd<Health>(root);
            EnemyAttackController attackController = GetOrAdd<EnemyAttackController>(root);
            EnemyController enemyController = GetOrAdd<EnemyController>(root);
            EnemyPosture posture = root.GetComponent<EnemyPosture>();
            if (posture == null)
            {
                posture = root.AddComponent<EnemyPosture>();
                posture.EditorSetMax(enemy.maxPosture);
            }
            else if (enemy.oldMaxPosture > 0 && posture.Max == enemy.oldMaxPosture)   // 27/10: combo clips fill it faster
                posture.EditorSetMax(enemy.maxPosture);

            if (isNew) SetFloat(health, "maxHP", enemy.maxHP);
            SerializedObject attackData = new SerializedObject(attackController);
            attackData.FindProperty("animator").objectReferenceValue = animator;
            SerializedProperty list = attackData.FindProperty("comboDataList");
            // Empty: the whole design. Still the first combos of the design in order (the list made before a redesign
            // added combos): the new ones are appended. Edited by hand: kept.
            bool isDesignStart = list.arraySize < combos.Count;
            for (int i = 0; i < list.arraySize && isDesignStart; i++)
                isDesignStart = list.GetArrayElementAtIndex(i).objectReferenceValue == combos[i];
            if (enemy.comboClips.Length > 0)                       // combo clips: the list is exactly the design
            {
                list.arraySize = combos.Count;
                for (int i = 0; i < combos.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = combos[i];
            }
            else if (isDesignStart)
            {
                int from = list.arraySize;
                list.arraySize = combos.Count;
                for (int i = from; i < combos.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = combos[i];
            }
            attackData.ApplyModifiedPropertiesWithoutUndo();

            AttackDataSO fxAttack = null;
            if (enemy.targetFx != null && !attacks.TryGetValue(enemy.targetFx.attackId, out fxAttack))   // a combo clip
                fxAttack = AssetDatabase.LoadAssetAtPath<AttackDataSO>(
                    DataFolder(enemy, "AttackData") + "/" + enemy.targetFx.attackId + "_" + enemy.name + ".asset");
            if (fxAttack != null)
            {
                Sprite[] strip = ArtImportTool.LoadStripSprites(SheetPath(enemy, enemy.targetFx.sheet));
                if (strip.Length > 0)
                    GetOrAdd<EnemyTargetFx>(root).EditorSetup(fxAttack, strip, enemy.targetFx.erupt, enemy.targetFx.crack,
                                                              enemy.targetFx.hitIndex, enemy.targetFx.order);
            }

            SerializedObject controllerData = new SerializedObject(enemyController);
            controllerData.FindProperty("enemyAttackController").objectReferenceValue = attackController;
            controllerData.FindProperty("enemyHealth").objectReferenceValue = health;
            controllerData.FindProperty("enemyPosture").objectReferenceValue = posture;
            if (enemy.hasShield) controllerData.FindProperty("enemyShield").objectReferenceValue = GetOrAdd<EnemyShield>(root);
            // Set once (0 = never set): body front 3.8 units from the scene's attack spot like the Dark Knight
            // (idle front 21 / 33 / 40 art px vs the Dark Knight's 31, 1 art px = 0.09 units).
            SerializedProperty offset = controllerData.FindProperty("attackOffsetX");
            if (Mathf.Approximately(offset.floatValue, 0f)) offset.floatValue = enemy.attackOffsetX;
            controllerData.ApplyModifiedPropertiesWithoutUndo();

            ArtImportTool.CreateFolders("Assets/Prefab/Enemy");
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            if (isNew) Object.DestroyImmediate(root);
            else PrefabUtility.UnloadPrefabContents(root);
        }
        return isNew ? "prefab created" : "prefab checked";
    }

    // 10/11 combo-only enemy (Dark Knight): its prefab's combo list becomes exactly the combo clips; nothing else changes.
    private static string SetupComboList(Enemy enemy, List<ComboDataSO> combos)
    {
        string path = PrefabPath(enemy.name);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return "no prefab";
        if (combos.Count == 0) return "no combo clips imported, prefab unchanged";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            EnemyAttackController attackController = root.GetComponent<EnemyAttackController>();
            if (attackController == null) return "prefab has no EnemyAttackController";
            SerializedObject attackData = new SerializedObject(attackController);
            SerializedProperty list = attackData.FindProperty("comboDataList");
            list.arraySize = combos.Count;
            for (int i = 0; i < combos.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = combos[i];
            attackData.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
            return "prefab combo list set";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // The Dark Knight prefab gets its EnemyPosture too (max 180, claude/POSTURE_DESIGN.md).
    private static string EnsureDarkKnightPosture()
    {
        string path = PrefabPath("DarkKnight");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return "No DarkKnight prefab.";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (root.GetComponent<EnemyPosture>() != null) return "DarkKnight prefab already has EnemyPosture.";
            root.AddComponent<EnemyPosture>().EditorSetMax(PostureSetupTool.MaxPostureFor("DarkKnight"));
            PrefabUtility.SaveAsPrefabAsset(root, path);
            return "DarkKnight prefab: EnemyPosture added.";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static T GetOrAdd<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component != null ? component : target.AddComponent<T>();
    }

    private static void SetFloat(Object target, string field, float value)
    {
        SerializedObject data = new SerializedObject(target);
        SerializedProperty property = data.FindProperty(field);
        if (property == null) return;
        property.floatValue = value;
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
