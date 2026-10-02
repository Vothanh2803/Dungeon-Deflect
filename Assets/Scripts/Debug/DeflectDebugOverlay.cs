using System.Collections.Generic;
using UnityEngine;

// DEBUG ONLY - shows deflect timing results on screen (IMGUI, no Canvas needed).
// Add this component to any object in the scene (e.g. Manager), then press Play.
public class DeflectDebugOverlay : MonoBehaviour
{
    [SerializeField] private Vector2 screenOffset = new Vector2(10f, 10f);
    [SerializeField] private int fontSize = 20;
    [SerializeField] private int maxEntries = 8;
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

    private static int Ms(float seconds) => Mathf.RoundToInt(seconds * 1000f);

    private void OnGUI()
    {
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, richText = true };
            style.normal.textColor = Color.white;
        }

        GUILayout.BeginArea(new Rect(screenOffset.x, screenOffset.y, Screen.width - screenOffset.x, Screen.height - screenOffset.y));
        GUILayout.Label("<b>[Deflect Debug]</b> newest at bottom", style);
        foreach (Entry entry in entries) GUILayout.Label(entry.Text, style);
        GUILayout.EndArea();
    }
}
