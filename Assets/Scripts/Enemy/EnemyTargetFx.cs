using System.Collections;
using UnityEngine;

// An effect that one enemy attack spawns AT THE PLAYER (rule 26 of the enemy template). Duelist H2 "Dia Kiem":
// DUELIST_FX_GROUNDBLADE, the cursed sigil opens under the player's feet and the energy blade erupts on the hit.
// Added to the prefab by Tools > Project D > Setup Everything (EnemySetupTool).
// 27/10: the attack may be ONE HIT of a combo clip (Combo Hit >= 0, e.g. Duelist C3 hit 4 = Dia Kiem): the runtime hit
// data the combo sends (AttackDataSO.ComboSource / ComboHitIndex) is matched, and its Hit Time is the lead from the
// moment it starts (the previous hit) to the hit.
//   - spawned eruptFrame frames before the hit (12 fps x the enemy's Animation Speed), at the player's sprite position
//     (the strip's floor row is as far under its pivot as the player's soles: claude/DUELIST_CONCEPT.md);
//   - the eruption frame is forced on the hit itself (AttackHit), so slow motion / hitstop never pull them apart;
//   - a deflect of that hit skips straight to crackFrame (the blade cracks on the parry);
//   - the effect plays once on scaled time and removes itself; the enemy dying removes it too.
// 10/11: Gate Warden C4 "Nem giao" (hit 1 = the thrown spear): WARDEN_FX_SPEAR, the spear sticks in the floor BEHIND the
// player (sortingOrder 8 = behind him) and flies back when the Warden calls it; a deflect changes nothing (crack -1).
public class EnemyTargetFx : MonoBehaviour
{
    [Tooltip("The attack that spawns the effect (e.g. H2_Duelist).")]
    [SerializeField] private AttackDataSO attack;
    [Tooltip("Attack is a combo clip: the hit that spawns the effect (0 = first hit). -1 = Attack is a normal attack.")]
    [SerializeField] private int comboHit = -1;
    [SerializeField] private Sprite[] frames = new Sprite[0];
    [SerializeField, Min(1f)] private float fps = 12f;
    [Tooltip("Frame of the effect that lands on the attack's hit.")]
    [SerializeField, Min(0)] private int eruptFrame = 11;
    [Tooltip("Frame jumped to when the player deflects the hit (-1 = keep playing).")]
    [SerializeField] private int crackFrame = 13;
    [Tooltip("In front of the player (9-11), under the vignette (40).")]
    [SerializeField] private int sortingOrder = 12;

    private EnemyAttackController attackController;
    private Health enemyHealth;
    private PlayerController player;
    private SpriteRenderer playerSprite;

    private SpriteRenderer fx;
    private AttackDataSO current;   // the attack data of the running effect (the runtime hit for a combo clip)
    private Coroutine routine;
    private int frame;
    private bool hasHit;
    private bool wasDeflected;

    private void Start()
    {
        attackController = GetComponent<EnemyAttackController>();
        enemyHealth = GetComponent<Health>();
        player = FindAnyObjectByType<PlayerController>();
        playerSprite = player != null ? player.GetComponent<SpriteRenderer>() : null;
        if (attackController == null || player == null || attack == null || frames == null || frames.Length == 0)
        {
            enabled = false;
            return;
        }

        attackController.AttackStarted += HandleAttackStarted;
        attackController.AttackHit += HandleAttackHit;
        player.PlayerDefense.Deflected += HandleDeflected;
        if (enemyHealth != null) enemyHealth.Died += HandleDied;
    }

    private void OnDestroy()
    {
        if (attackController != null)
        {
            attackController.AttackStarted -= HandleAttackStarted;
            attackController.AttackHit -= HandleAttackHit;
        }
        if (player != null) player.PlayerDefense.Deflected -= HandleDeflected;
        if (enemyHealth != null) enemyHealth.Died -= HandleDied;
        RemoveFx();
    }

    private void HandleAttackStarted(ComboStep step)
    {
        if (step == null || !Matches(step.AttackData)) return;
        RemoveFx();
        current = step.AttackData;
        routine = StartCoroutine(PlayRoutine());
    }

    private void HandleAttackHit(ComboStep step)
    {
        if (step == null || fx == null || !Matches(step.AttackData)) return;
        hasHit = true;
        frame = eruptFrame;
        Show();
    }

    // Raised right after AttackHit in the same frame (PlayerDefense listens to the hit).
    private void HandleDeflected(AttackDataSO deflected)
    {
        if (deflected != null && deflected == current && fx != null && hasHit) wasDeflected = true;
    }

    private void HandleDied() => RemoveFx();

    private bool Matches(AttackDataSO data) => data != null && data.Is(attack, comboHit);

    private IEnumerator PlayRoutine()
    {
        hasHit = false;
        wasDeflected = false;
        float speed = Mathf.Max(0.01f, attackController.AnimationSpeed);
        float frameTime = 1f / (fps * speed);
        float lead = current.HitTime / speed - eruptFrame * frameTime;
        if (lead > 0f) yield return new WaitForSeconds(lead);

        Spawn();
        frame = 0;
        Show();
        float held = 0f;
        while (true)
        {
            yield return new WaitForSeconds(frameTime);
            if (fx == null) yield break;
            if (!hasHit && frame >= eruptFrame - 1)              // wait on the last telegraph frame for the real hit
            {
                held += frameTime;
                if (held > 1f) break;                            // the attack was cut off: no hit is coming
                continue;
            }
            if (wasDeflected && crackFrame > frame) { frame = crackFrame; wasDeflected = false; }
            else frame++;
            if (frame >= frames.Length) break;
            Show();
        }
        RemoveFx();
    }

    private void Spawn()
    {
        GameObject go = new GameObject("TargetFx_" + attack.name);
        Transform anchor = playerSprite != null ? playerSprite.transform : player.transform;
        go.transform.position = anchor.position;
        go.transform.localScale = new Vector3(Mathf.Abs(anchor.lossyScale.x), Mathf.Abs(anchor.lossyScale.y), 1f);
        fx = go.AddComponent<SpriteRenderer>();
        fx.sortingOrder = sortingOrder;
        if (playerSprite != null) fx.sortingLayerID = playerSprite.sortingLayerID;
    }

    private void Show()
    {
        if (fx != null && frame >= 0 && frame < frames.Length) fx.sprite = frames[frame];
    }

    private void RemoveFx()
    {
        if (routine != null) StopCoroutine(routine);
        routine = null;
        if (fx != null) Destroy(fx.gameObject);
        fx = null;
    }

#if UNITY_EDITOR
    public void EditorSetup(AttackDataSO spawnedBy, Sprite[] strip, int erupt, int crack, int hitIndex = -1, int order = 12)
    {
        attack = spawnedBy;
        comboHit = hitIndex;
        frames = strip ?? new Sprite[0];
        eruptFrame = erupt;
        crackFrame = crack;
        sortingOrder = order;
    }
#endif
}
