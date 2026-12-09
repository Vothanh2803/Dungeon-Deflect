using System;
using UnityEngine;

// Player sound effects (temporary SFX from the jam game, 10/10):
//   PlayerDefense.Deflected      -> deflectLightSound / deflectHeavySound (by the enemy attack's type), one semitone
//                                   higher for each deflect in a row (streak, 22/10: reset by a hit / a new Enemy turn)
//   PlayerDefense.HitTaken       -> hurtSound
//   ChainExecutor.HitLanded      -> one sound per card hit, from cardAttackSounds (by animation state + hit number)
//   ChainExecutor.HitBlocked     -> blockedHitSound (card hit on the enemy's shield)
//   CounterAttack hit frame      -> counterHitSound
//   ChainExecutor.EffectCastStarted -> the card's own CardDataSO.EffectSound (09/12: every Buff and Defense card,
//                                   sfx_player_buff), the moment the card is cast - not at its effect frame
// Each sound is a SoundFeedback (clip + volume + random pitch) on a child of "PlayerSFX"; they play through
// AudioManager's pool (CanvasInAllScene), so nothing plays without an AudioManager in the scene.
// Tools > Project D > 5. Add Temp SFX To Open Scene builds and wires all of it.
public class PlayerSFXController : MonoBehaviour
{
    // One card animation -> the sound of each of its hits, in order. More hits than sounds: the last sound repeats.
    [Serializable]
    private class CardAttackSounds
    {
        [Tooltip("CardDataSO.AnimationState of the attack (CardAttack1, Compile12...).")]
        [SerializeField] private string animationState;
        [SerializeField] private SoundFeedback[] hitSounds;

        public string AnimationState => animationState;

        public SoundFeedback GetHitSound(int hitIndex)
        {
            if (hitSounds == null || hitSounds.Length == 0) return null;
            return hitSounds[Mathf.Clamp(hitIndex, 0, hitSounds.Length - 1)];
        }
    }

    [SerializeField] private PlayerController playerController;
    [Tooltip("Optional. Found in the scene when empty.")]
    [SerializeField] private ChainExecutor chainExecutor;

    [Header("Defense")]
    [SerializeField] private SoundFeedback deflectLightSound;
    [SerializeField] private SoundFeedback deflectHeavySound;
    [SerializeField] private SoundFeedback hurtSound;
    [Tooltip("Each deflect in a row plays this many semitones higher (sound only, no bonus).")]
    [SerializeField, Min(0f)] private float streakSemitones = 1f;
    [Tooltip("The streak stops rising after this many steps.")]
    [SerializeField, Min(0)] private int streakMaxSteps = 7;

    [Header("Attacks")]
    [SerializeField] private CardAttackSounds[] cardAttackSounds;
    [Tooltip("Hits of a card that has no entry above.")]
    [SerializeField] private SoundFeedback defaultHitSound;
    [SerializeField] private SoundFeedback counterHitSound;
    [Tooltip("A card hit stopped by the enemy's shield. Empty = Deflect Heavy Sound (steel on steel).")]
    [SerializeField] private SoundFeedback blockedHitSound;

    private PlayerDefense defense;
    private PlayerAnimationController playerAnimation;
    private int hitIndex;   // hits already landed by the current chain action
    private const float EffectPitchMin = 0.97f;   // card effect sounds: a small random pitch, like the other SFX
    private const float EffectPitchMax = 1.03f;
    private int deflectStreak;
    private GameStateManager gameState;

    private void Start()
    {
        if (playerController == null) playerController = GetComponentInParent<PlayerController>();
        if (playerController == null)
        {
            Debug.LogError("PlayerSFXController can't find PlayerController", this);
            return;
        }

        defense = playerController.PlayerDefense;
        if (defense != null)
        {
            defense.Deflected += HandleDeflected;
            defense.HitTaken += HandleHitTaken;
        }

        playerAnimation = playerController.PlayerAnimationController;
        if (playerAnimation != null) playerAnimation.CounterHitFrame += HandleCounterHitFrame;

        gameState = GameStateManager.Instance;
        if (gameState != null) gameState.StateChanged += HandleStateChanged;

        if (chainExecutor == null) chainExecutor = FindAnyObjectByType<ChainExecutor>();
        if (chainExecutor != null)
        {
            chainExecutor.ActionStarted += HandleActionStarted;
            chainExecutor.HitLanded += HandleHitLanded;
            chainExecutor.HitBlocked += HandleHitBlocked;
            chainExecutor.EffectCastStarted += HandleEffectCastStarted;
        }
    }

    private void OnDestroy()
    {
        if (defense != null)
        {
            defense.Deflected -= HandleDeflected;
            defense.HitTaken -= HandleHitTaken;
        }
        if (playerAnimation != null) playerAnimation.CounterHitFrame -= HandleCounterHitFrame;
        if (gameState != null) gameState.StateChanged -= HandleStateChanged;
        if (chainExecutor != null)
        {
            chainExecutor.ActionStarted -= HandleActionStarted;
            chainExecutor.HitLanded -= HandleHitLanded;
            chainExecutor.HitBlocked -= HandleHitBlocked;
            chainExecutor.EffectCastStarted -= HandleEffectCastStarted;
        }
    }

    // ---------- Defense ----------

    private void HandleDeflected(AttackDataSO attack)
    {
        bool isHeavy = attack != null && attack.AttackType == AttackType.Heavy;
        float pitch = Mathf.Pow(2f, Mathf.Min(deflectStreak, streakMaxSteps) * streakSemitones / 12f);
        deflectStreak++;
        SoundFeedback sound = isHeavy ? deflectHeavySound : deflectLightSound;
        if (sound != null) sound.PlayAndGetSource(pitch);
    }

    private void HandleHitTaken(AttackDataSO attack)
    {
        deflectStreak = 0;
        Play(hurtSound);
    }

    private void HandleStateChanged(GameState state)
    {
        if (state == GameState.Enemy) deflectStreak = 0;
    }

    // ---------- Attacks ----------

    private void HandleActionStarted(int index, ChainAction action) => hitIndex = 0;

    private void HandleHitLanded(ChainAction action, int damage)
    {
        Play(GetHitSound(action, hitIndex));
        hitIndex++;
    }

    private void HandleHitBlocked(ChainAction action)
    {
        Play(blockedHitSound != null ? blockedHitSound : deflectHeavySound);
        hitIndex++;
    }

    private void HandleCounterHitFrame() => Play(counterHitSound);

    // ---------- Defense / Buff cards ----------

    // 09/12: the sound comes with the card (CardDataSO.EffectSound), so a new card only needs its asset, no scene change.
    // It starts with the cast animation (developer: "phát ngay khi thi triển bài"), not when the effect lands.
    private void HandleEffectCastStarted(ChainAction action)
    {
        CardDataSO data = action != null ? action.Data : null;
        if (data == null || data.EffectSound == null || AudioManager.Instance == null) return;
        AudioManager.Instance.PlaySFX(data.EffectSound, data.EffectSoundVolume, UnityEngine.Random.Range(EffectPitchMin, EffectPitchMax));
    }

    private SoundFeedback GetHitSound(ChainAction action, int index)
    {
        string state = action != null && action.Data != null ? action.Data.AnimationState : null;
        if (cardAttackSounds != null && !string.IsNullOrEmpty(state))
        {
            foreach (CardAttackSounds entry in cardAttackSounds)
            {
                if (entry == null || entry.AnimationState != state) continue;
                SoundFeedback sound = entry.GetHitSound(index);
                if (sound != null) return sound;
            }
        }
        return defaultHitSound;
    }

    private static void Play(SoundFeedback sound)
    {
        if (sound != null) sound.PlaySound();
    }
}
