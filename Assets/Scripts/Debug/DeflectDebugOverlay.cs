using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// DEBUG ONLY - shows deflect timing results on screen (IMGUI, no Canvas needed).
// Top-left : result log of each enemy hit (DEFLECT / HIT, early / late in ms).
// Top-right: live tap-window settings read from PlayerDeflectInput (via reflection,
//            so PlayerDeflectInput does not need extra public getters).
public class DeflectDebugOverlay : MonoBehaviour
{
    [Header("Layout")]
    [SerializeField] private Vector2 screenOffset = new Vector2(10f, 10f);
    [SerializeField] private float settingsPanelWidth = 420f;
    [SerializeField] private int fontSize = 20;
    [SerializeField] private int maxEntries = 8;

    [Header("Result log")]
    [Tooltip("A press within this time AFTER a missed hit is reported as LATE.")]
    [SerializeField] private float lateCheckTime = 0.5f;
    [Tooltip("A press older than this before the hit is treated as 'no press'.")]
    [SerializeField] private float unrelatedPressTime = 1.5f;

    private class Entry { public string Text; }

    private PlayerDeflectInput deflectInput;
    private PlayerDefense defense;

    private float lastPressTime = -999f;
    private float lastWindow;
    private bool pressUsed = true;

    private float lastHitTime = -999f;
    private Entry lateCandidate;

    private readonly List<Entry> entries = new List<Entry>();
    private GUIStyle style;
    private GUIStyle boxStyle;

    // Private fields of PlayerDeflectInput. Several names are tried so renames don't break the overlay.
    private FieldInfo baseWindowField, minWindowField, reduceField, resetTimeField, currentWindowField, pressTimeField;

    private void OnEnable()
    {
        PlayerController player = FindAnyObjectByType<PlayerController>();
        if (player == null)
        {
            Debug.LogError("DeflectDebugOverlay can't find PlayerController", this);
            return;
        }

        deflectInput = player.PlayerDeflectInput;
        defense = player.PlayerDefense;

        deflectInput.DeflectTapped += HandleDeflectTapped;
        defense.Deflected += HandleDeflected;
        defense.HitTaken += HandleHitTaken;

        CacheInputFields();
    }

    private void OnDisable()
    {
        if (deflectInput != null) deflectInput.DeflectTapped -= HandleDeflectTapped;
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.HitTaken -= HandleHitTaken;
        }
    }

    // ---------- Result log ----------

    private void HandleDeflectTapped(float pressTime, float window)
    {
        // Pressed shortly after a hit that already landed -> the player was late.
        float lateBy = pressTime - lastHitTime;
        if (lateCandidate != null && lateBy <= lateCheckTime)
        {
            lateCandidate.Text += $"  <color=orange>-> pressed {Ms(lateBy)}ms LATE</color>";
        }
        lateCandidate = null;

        lastPressTime = pressTime;
        lastWindow = window;
        pressUsed = false;
    }

    private void HandleDeflected(AttackDataSO attack)
    {
        float before = Time.time - lastPressTime;
        AddEntry($"<color=lime>{attack.AttackType,-5} DEFLECT</color>  pressed {Ms(before)}ms before hit (window {Ms(lastWindow)}ms)");

        pressUsed = true;
        lateCandidate = null;
        lastHitTime = Time.time;
    }

    private void HandleHitTaken(AttackDataSO attack)
    {
        float before = Time.time - lastPressTime;
        string text = $"<color=red>{attack.AttackType,-5} HIT</color>  ";
        bool canBeLate = true;

        if (pressUsed || before > unrelatedPressTime)
        {
            text += "no press";
        }
        else if (attack.AttackType == AttackType.Heavy && before <= lastWindow)
        {
            text += $"timing OK ({Ms(before)}ms before hit) but Tap can't deflect Heavy";
            canBeLate = false;
        }
        else
        {
            text += $"pressed {Ms(before - lastWindow)}ms TOO EARLY ({Ms(before)}ms before hit, window {Ms(lastWindow)}ms)";
        }

        Entry entry = AddEntry(text);
        lateCandidate = canBeLate ? entry : null;
        lastHitTime = Time.time;
    }

    private Entry AddEntry(string text)
    {
        Entry entry = new Entry { Text = text };
        entries.Add(entry);
        if (entries.Count > maxEntries) entries.RemoveAt(0);
        return entry;
    }

    // ---------- Window settings (reflection) ----------

    private void CacheInputFields()
    {
        baseWindowField    = FindField("baseTapWindow");
        minWindowField     = FindField("minTapWindow");
        reduceField        = FindField("reducePerSpam", "shrinkPerSpam", "reducePerSpawn");
        resetTimeField     = FindField("spamResetTime", "spawnResetTime");
        currentWindowField = FindField("currentTapWindow");
        pressTimeField     = FindField("pressTime");
    }

    private static FieldInfo FindField(params string[] names)
    {
        foreach (string name in names)
        {
            FieldInfo field = typeof(PlayerDeflectInput).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field != null && field.FieldType == typeof(float)) return field;
        }
        return null;
    }

    private float? Read(FieldInfo field)
    {
        if (field == null || deflectInput == null) return null;
        return (float)field.GetValue(deflectInput);
    }

    private static string MsText(float? seconds) => seconds.HasValue ? $"{Ms(seconds.Value)}ms" : "<color=grey>n/a</color>";

    private string BuildSettingsText()
    {
        float? baseWindow = Read(baseWindowField);
        float? minWindow = Read(minWindowField);
        float? reduce = Read(reduceField);
        float? resetTime = Read(resetTimeField);
        float? current = Read(currentWindowField);
        float? pressTime = Read(pressTimeField);

        string text = "<b>[Tap Window]</b>\n";
        text += $"current : <b>{MsText(current)}</b>\n";
        text += $"base    : {MsText(baseWindow)}\n";
        text += $"min     : {MsText(minWindow)}\n";
        text += $"reduce  : {MsText(reduce)} / spam\n";
        text += $"reset   : {MsText(resetTime)}\n";

        if (pressTime.HasValue && resetTime.HasValue)
        {
            float sincePress = Time.time - pressTime.Value;
            float remaining = resetTime.Value - sincePress;
            text += remaining > 0f
                ? $"<color=orange>SPAM ZONE</color>: next press shrinks ({Ms(remaining)}ms left)"
                : "<color=lime>READY</color>: next press = base";
        }

        if (baseWindow.HasValue && minWindow.HasValue && minWindow.Value > baseWindow.Value)
        {
            text += "\n<color=red>WARNING: min > base</color>";
        }

        return text;
    }

    // ---------- Drawing ----------

    private static int Ms(float seconds) => Mathf.RoundToInt(seconds * 1000f);

    private void OnGUI()
    {
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, richText = true };
            style.normal.textColor = Color.white;
            boxStyle = new GUIStyle(GUI.skin.box) { fontSize = fontSize, richText = true, alignment = TextAnchor.UpperLeft };
            boxStyle.normal.textColor = Color.white;
            boxStyle.padding = new RectOffset(10, 10, 8, 8);
        }

        // Top-left: result log
        GUILayout.BeginArea(new Rect(screenOffset.x, screenOffset.y, Screen.width - settingsPanelWidth - screenOffset.x * 3f, Screen.height - screenOffset.y));
        GUILayout.Label($"<b>[Deflect Debug]</b> last press window: <b>{Ms(lastWindow)}ms</b>  (newest at bottom)", style);
        foreach (Entry entry in entries) GUILayout.Label(entry.Text, style);
        GUILayout.EndArea();

        // Top-right: window settings
        if (deflectInput == null) return;
        GUIContent content = new GUIContent(BuildSettingsText());
        float height = boxStyle.CalcHeight(content, settingsPanelWidth);
        Rect rect = new Rect(Screen.width - settingsPanelWidth - screenOffset.x, screenOffset.y, settingsPanelWidth, height);
        GUI.Box(rect, content, boxStyle);
    }
}
