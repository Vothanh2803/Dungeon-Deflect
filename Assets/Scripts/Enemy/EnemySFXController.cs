using System;
using System.Collections;
using UnityEngine;

// Enemy attack sounds (temporary SFX from the jam game, 10/10).
// The swing sound starts BEFORE the hit, so its loudest part lands on the hit frame (AttackDataSO.HitTime):
//   EnemyTurnManager.EnemyAttackStarted -> wait (HitTime - lead) -> the attack's own sound (attackSounds),
//   or lightAttackSound / heavyAttackSound when the attack has no entry.
// Attack sounds may reuse player clips at a lower pitch (a heavier blade): pitch lives on each SoundFeedback.
// The lead also works as an audio cue for the deflect timing. Waits in scaled time, like the enemy animation.
// The pending sound is dropped if the enemy dies or the enemy turn ends first.
// Deflected (tap or charged): the swing is cut with a short fade, so only the deflect sound is heard from the hit on.
// The part before the hit (the lead) has already played: that is the audio cue.
// Tools > Project D > 5. Add Temp SFX To Open Scene builds and wires it (child "EnemySFX" of EnemyTurnManager).
// 09/12 (developer): + a short air "vụt" (CombatUISkinSO.enemySwingWhoosh, tool 2) once per hit, as the weapon comes
// forward: it starts Whoosh Lead before the hit (09/12: a little before the swing itself), then the hit sounds.
public class EnemySFXController : MonoBehaviour
{
    // One enemy attack -> its swing sound and how early it starts.
    [Serializable]
    private class AttackSound
    {
        [SerializeField] private AttackDataSO attack;
        [SerializeField] private SoundFeedback sound;
        [Tooltip("Scaled seconds before the hit: about the time the clip takes to get loud, divided by its pitch.")]
        [SerializeField, Min(0f)] private float lead = 0.1f;

        public AttackDataSO Attack => attack;
        public SoundFeedback Sound => sound;
        public float Lead => lead;
    }

    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private EnemyTurnManager enemyTurnManager;

    [Header("Per attack")]
    [SerializeField] private AttackSound[] attackSounds;

    [Header("Fallback (attacks with no entry)")]
    [SerializeField] private SoundFeedback lightAttackSound;
    [SerializeField] private SoundFeedback heavyAttackSound;

    [Tooltip("Light swing: loud from ~0.21 s into the clip, played at pitch ~0.8 -> ~0.26 s.")]
    [SerializeField, Min(0f)] private float lightLead = 0.26f;
    [Tooltip("Heavy swing: loud from ~0.09 s into the clip.")]
    [SerializeField, Min(0f)] private float heavyLead = 0.1f;

    [Header("Swing whoosh (09/12)")]
    [Tooltip("Scaled seconds before each hit when the whoosh starts. The whoosh lasts 0.13 s (loudest ~0.045 s in); the "
             + "forward swing is about the last frame before the hit (~0.08 s at 12 fps). 0.12 = during the swing; "
             + "0.25 (09/12 developer) = a little BEFORE the swing, over ~0.04 s before the blade moves.")]
    [SerializeField, Min(0f)] private float whooshLead = 0.25f;
    [Tooltip("09/12 (developer): Heavy attacks have no whoosh (they have the blood mark beats). Tick to give them one.")]
    [SerializeField] private bool whooshOnHeavy;

    [Header("Deflect")]
    [Tooltip("Fade used to cut the swing when the player deflects (real seconds).")]
    [SerializeField, Min(0f)] private float deflectFadeTime = 0.03f;

    private PlayerDefense playerDefense;
    private AudioSource swingSource;   // pooled source of the swing being played
    private AudioClip swingClip;
    private int attackSerial;   // bumped by every attack start / turn end: an older pending sound is dropped
    private float deflectedUpTo = -999f;   // pending swings of hits up to this time were deflected: dropped
    private CombatUISkinSO soundSkin;

    private void Start()
    {
        if (enemyTurnManager == null) enemyTurnManager = FindAnyObjectByType<EnemyTurnManager>();
        if (enemyTurnManager == null)
        {
            Debug.LogError("EnemySFXController can't find EnemyTurnManager", this);
            return;
        }

        enemyTurnManager.EnemyAttackStarted += HandleAttackStarted;
        enemyTurnManager.EnemyTurnFinished += HandleTurnFinished;

        PlayerController player = FindAnyObjectByType<PlayerController>();
        playerDefense = player != null ? player.PlayerDefense : null;
        if (playerDefense != null) playerDefense.Deflected += HandleDeflected;
    }

    private void OnDestroy()
    {
        if (playerDefense != null) playerDefense.Deflected -= HandleDeflected;
        if (enemyTurnManager == null) return;
        enemyTurnManager.EnemyAttackStarted -= HandleAttackStarted;
        enemyTurnManager.EnemyTurnFinished -= HandleTurnFinished;
    }

    // The swing of the deflected attack: cut it if it is playing, drop it if it hasn't started yet.
    private void HandleDeflected(AttackDataSO attack)
    {
        deflectedUpTo = Time.time + 0.01f;   // later hits of the same clip (multi-hit attacks) keep their swing
        if (AudioManager.Instance != null) AudioManager.Instance.FadeOutSFX(swingSource, swingClip, deflectFadeTime);
        swingSource = null;
        swingClip = null;
    }

    private void HandleTurnFinished() => attackSerial++;

    private void HandleAttackStarted(ComboStep step)
    {
        AttackDataSO attack = step != null ? step.AttackData : null;
        if (attack == null) return;

        SoundFeedback sound;
        float lead;
        AttackSound entry = FindEntry(attack);
        if (entry != null)
        {
            sound = entry.Sound;
            lead = entry.Lead;
        }
        else
        {
            bool isHeavy = attack.AttackType == AttackType.Heavy;
            sound = isHeavy ? heavyAttackSound : lightAttackSound;
            lead = isHeavy ? heavyLead : lightLead;
        }

        attackSerial++;   // also drops an older pending sound when this attack has none
        if (!attack.RaisesShield && (whooshOnHeavy || attack.AttackType != AttackType.Heavy))
        {
            for (int hit = 0; hit < attack.HitCount; hit++)   // one whoosh per swing (= per hit)
            {
                float hitTime = attack.GetHitTime(hit) / GetEnemySpeed();
                StartCoroutine(PlayWhooshLater(Mathf.Max(0f, hitTime - whooshLead), Time.time + hitTime, attackSerial));
            }
        }
        if (sound == null) return;
        // One swing per hit (multi-hit attacks: AttackDataSO.extraHitTimes).
        for (int hit = 0; hit < attack.HitCount; hit++)
        {
            float hitTime = attack.GetHitTime(hit) / GetEnemySpeed();   // slower enemies (tutorial Goblin) hit later
            StartCoroutine(PlayLater(sound, Mathf.Max(0f, hitTime - lead), Time.time + hitTime, attackSerial));
        }
    }

    private IEnumerator PlayLater(SoundFeedback sound, float delay, float hitMoment, int serial)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (serial != attackSerial || hitMoment <= deflectedUpTo || IsEnemyDead()) yield break;
        swingClip = sound.AudioFile;
        swingSource = sound.PlayAndGetSource();
    }

    private IEnumerator PlayWhooshLater(float delay, float hitMoment, int serial)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (serial != attackSerial || hitMoment <= deflectedUpTo || IsEnemyDead()) yield break;
        if (soundSkin == null)
        {
            HandView hand = FindAnyObjectByType<HandView>();
            soundSkin = hand != null ? hand.Skin : null;
        }
        if (soundSkin == null || soundSkin.enemySwingWhoosh == null || AudioManager.Instance == null) yield break;
        AudioManager.Instance.PlaySFX(soundSkin.enemySwingWhoosh, soundSkin.enemySwingWhooshVolume, 1f);
    }

    private AttackSound FindEntry(AttackDataSO attack)
    {
        if (attackSounds == null) return null;
        foreach (AttackSound entry in attackSounds)
        {
            if (entry != null && entry.Attack == attack && entry.Sound != null) return entry;
        }
        return null;
    }

    private float GetEnemySpeed()
    {
        EnemyController enemy = enemyTurnManager != null ? enemyTurnManager.CurrentEnemy : null;
        return enemy != null ? Mathf.Max(0.05f, enemy.EnemyAttackController.AnimationSpeed) : 1f;
    }

    private bool IsEnemyDead()
    {
        EnemyController enemy = enemyTurnManager != null ? enemyTurnManager.CurrentEnemy : null;
        return enemy == null || enemy.EnemyHealth.IsDead;
    }
}
