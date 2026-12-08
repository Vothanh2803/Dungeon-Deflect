using UnityEngine;

// One sound effect with its volume and a random pitch range (ported from GMTK-Game-Jam-2026).
// Put one per sound on a child object ("PlayerSFX/Deflect"...), then call PlaySound() from code, an animation event
// or a UnityEvent (button OnClick). Plays through AudioManager's pool; does nothing without an AudioManager.
public class SoundFeedback : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] private AudioClip audioFile;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;

    [Header("Pitch (random each time)")]
    [SerializeField, Range(-3f, 3f)] private float minPitch = 0.95f;
    [SerializeField, Range(-3f, 3f)] private float maxPitch = 1.05f;

    public AudioClip AudioFile => audioFile;

    // void: usable from UnityEvents (button OnClick) and animation events.
    public void PlaySound() => PlayAndGetSource();

    // Same, returns the pooled source (null if nothing played) so code can stop it early (AudioManager.FadeOutSFX).
    public AudioSource PlayAndGetSource() => PlayAndGetSource(1f);

    // An exact pitch: the middle of the random range x pitchMultiplier, no randomness (08/12: the card deal rises card by
    // card, a random wobble would blur the steps).
    public AudioSource PlayAtPitch(float pitchMultiplier)
    {
        if (audioFile == null || AudioManager.Instance == null) return null;
        return AudioManager.Instance.PlaySFX(audioFile, volume, (minPitch + maxPitch) * 0.5f * pitchMultiplier);
    }

    // pitchMultiplier on top of the random pitch (deflect streak: 2^(semitones / 12)).
    public AudioSource PlayAndGetSource(float pitchMultiplier)
    {
        if (audioFile == null || AudioManager.Instance == null) return null;
        return AudioManager.Instance.PlaySFX(audioFile, volume, Random.Range(minPitch, maxPitch) * pitchMultiplier);
    }
}
