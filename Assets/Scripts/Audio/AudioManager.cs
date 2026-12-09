using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Music + sound effects for every scene (ported from GMTK-Game-Jam-2026, 10/10). Lives on CanvasInAllScene
// (DontDestroyOnLoad): the copy in the next scene destroys itself, this one keeps playing.
//   Music: on every scene load it looks for a SceneBGM in the new scene and plays its tracks in random order
//          (never the same track twice in a row), each track once, real time. No SceneBGM = silence.
//          09/12: PlayMusic(tracks) plays a list chosen by code (main menu: title / stage select), same rules; a
//          scene without SceneBGM keeps the music its own code started.
//          09/12 (developer): every music change is smooth - the playing track fades out, a short silence, the next
//          one fades in (also each new track of a list, and the loop of a one-track list).
//   SFX  : PlaySFX(clip, volume, pitch) plays on a pooled 2D AudioSource (no Instantiate / Destroy per sound).
//          Usually called through a SoundFeedback component.
// Volumes (0-1) are saved in PlayerPrefs. AudioSource pitch is NOT tied to Time.timeScale: slow motion doesn't slow
// the sounds down (SFX_DESIGN.md).
public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    // 09/12: new key - the default became 100 % (the combat BGM files were made 4x quieter, see MENU_MUSIC / BGM_LEVELS):
    // a volume saved under the old key (25 % default) is not read any more, everyone starts at 100 % once.
    // 09/12 (later): v3 - the default became 50 %; a volume saved under v2 (100 % default) is not read any more.
    private const string MusicVolumeKey = "BGM_Volume_Save_v3";
    private const string SfxVolumeKey = "SFX_Volume_Save";
    private const float VolumeStep = 0.1f;
    public const float DefaultMusicVolume = 0.5f;    // first launch (nothing saved yet); 09/12 developer: 50 % (was 100 %, 25 % before)
    public const float DefaultSfxVolume = 0.5f;      // first launch: BGM 25 %, SFX 50 % (developer 08/12)

    [Header("Music")]
    [Tooltip("Optional. Created on this object when empty.")]
    [SerializeField] private AudioSource musicSource;

    [Header("Music change (09/12, real seconds)")]
    [SerializeField, Min(0f)] private float musicFadeOut = 1.2f;
    [SerializeField, Min(0f)] private float musicSilence = 0.6f;
    [SerializeField, Min(0f)] private float musicFadeIn = 1.5f;

    [Header("SFX pool")]
    [Tooltip("AudioSources created at start for sound effects.")]
    [SerializeField, Min(1)] private int initialSfxSources = 8;
    [Tooltip("The pool grows up to this; past it, the source that started playing first is reused.")]
    [SerializeField, Min(1)] private int maxSfxSources = 24;

    private readonly List<AudioSource> sfxSources = new List<AudioSource>();
    private int nextStealIndex;
    private Transform sfxRoot;
    private float musicVolume = DefaultMusicVolume;
    private float sfxVolume = DefaultSfxVolume;

    private SceneBGM.BGMTrack[] playlist;
    private int lastTrackIndex = -1;
    private Coroutine playlistRoutine;

    private float musicDuck = 1f;   // kill blow (CombatCameraFx): music ducked for a moment
    private Scene codeMusicScene;                 // the scene whose code called PlayMusic (default: none)

    public float MusicVolume => musicVolume;
    public float SfxVolume => sfxVolume;
    public string CurrentMusicName => musicSource != null && musicSource.clip != null ? musicSource.clip.name : "No Music";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (transform.parent == null) DontDestroyOnLoad(gameObject);

        if (musicSource == null) musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.loop = false;
        musicSource.spatialBlend = 0f;

        sfxRoot = new GameObject("SFX_Pool").transform;
        sfxRoot.SetParent(transform, false);
        for (int i = 0; i < initialSfxSources; i++) CreateSfxSource();

        musicVolume = PlayerPrefs.GetFloat(MusicVolumeKey, DefaultMusicVolume);
        sfxVolume = PlayerPrefs.GetFloat(SfxVolumeKey, DefaultSfxVolume);
    }

    private void OnEnable() => SceneManager.sceneLoaded += HandleSceneLoaded;
    private void OnDisable() => SceneManager.sceneLoaded -= HandleSceneLoaded;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;   // Domain Reload is off
    }

    private void Start() => PlaySceneMusic();

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Instance == this) PlaySceneMusic();
    }

    // ---------- Music ----------

    private void PlaySceneMusic()
    {
        SceneBGM sceneBgm = FindAnyObjectByType<SceneBGM>();
        if (sceneBgm == null || sceneBgm.Tracks == null || sceneBgm.Tracks.Length == 0)
        {
            // 09/12: the main menu starts its music by code (MainMenuView) - maybe before this runs on the first launch
            if (codeMusicScene != SceneManager.GetActiveScene()) FadeOutMusic();
            return;
        }

        codeMusicScene = default;
        SwitchTo(sceneBgm.Tracks);
    }

    // Fade out what plays, a short silence, then the list (each track fades in).
    private void SwitchTo(SceneBGM.BGMTrack[] tracks)
    {
        if (playlistRoutine != null) StopCoroutine(playlistRoutine);
        playlist = tracks;
        lastTrackIndex = -1;
        playlistRoutine = StartCoroutine(FadeOutThenPlay());
    }

    private void FadeOutMusic()
    {
        if (playlistRoutine != null) StopCoroutine(playlistRoutine);
        playlist = null;
        playlistRoutine = StartCoroutine(FadeOut());
    }

    private IEnumerator FadeOut()
    {
        if (musicSource.isPlaying && musicFadeOut > 0f)
        {
            float start = musicSource.volume;
            for (float t = 0f; t < musicFadeOut; t += Time.unscaledDeltaTime)
            {
                musicSource.volume = start * (1f - t / musicFadeOut);
                yield return null;
            }
        }
        musicSource.Stop();
    }

    private float TrackVolume(SceneBGM.BGMTrack track) => track.baseVolume * musicVolume * musicDuck;

    private IEnumerator PlayPlaylist()
    {
        while (playlist != null && playlist.Length > 0)
        {
            int index = PickTrackIndex();
            lastTrackIndex = index;
            SceneBGM.BGMTrack track = playlist[index];
            if (track.clip == null)
            {
                yield return null;
                continue;
            }

            musicSource.clip = track.clip;
            musicSource.volume = musicFadeIn > 0f ? 0f : TrackVolume(track);
            musicSource.Play();
            float fadeIn = Mathf.Min(musicFadeIn, track.clip.length);
            for (float t = 0f; t < fadeIn; t += Time.unscaledDeltaTime)
            {
                musicSource.volume = TrackVolume(track) * (t / fadeIn);   // follows the volume slider / duck meanwhile
                yield return null;
            }
            musicSource.volume = TrackVolume(track);
            yield return new WaitForSecondsRealtime(Mathf.Max(0f, track.clip.length - fadeIn));
        }
    }

    private int PickTrackIndex()
    {
        if (playlist.Length == 1) return 0;
        if (lastTrackIndex < 0) return Random.Range(0, playlist.Length);
        int index = Random.Range(0, playlist.Length - 1);   // skip the track that just played
        return index >= lastTrackIndex ? index + 1 : index;
    }

    // 09/12: a list chosen by code. The same list again while it plays: nothing changes (no restart).
    public void PlayMusic(SceneBGM.BGMTrack[] tracks)
    {
        codeMusicScene = SceneManager.GetActiveScene();
        if (tracks == null || tracks.Length == 0)
        {
            StopMusic();
            return;
        }
        if (tracks == playlist && playlistRoutine != null) return;
        SwitchTo(tracks);
    }

    private IEnumerator FadeOutThenPlay()
    {
        if (musicSource.isPlaying)
        {
            yield return FadeOut();
            if (musicSilence > 0f) yield return new WaitForSecondsRealtime(musicSilence);
        }
        yield return PlayPlaylist();
    }

    public void StopMusic()
    {
        if (playlistRoutine != null)
        {
            StopCoroutine(playlistRoutine);
            playlistRoutine = null;
        }
        if (musicSource != null) musicSource.Stop();
        playlist = null;
    }

    public void IncreaseMusicVolume() => SetMusicVolume(musicVolume + VolumeStep);
    public void DecreaseMusicVolume() => SetMusicVolume(musicVolume - VolumeStep);

    // Set + save (buttons, UnityEvents).
    public void SetMusicVolume(float volume)
    {
        ApplyMusicVolume(volume);
        SaveVolumes();
    }

    public void SetSfxVolume(float volume)
    {
        ApplySfxVolume(volume);
        SaveVolumes();
    }

    // Set without writing PlayerPrefs (a slider being dragged calls this every frame): call SaveVolumes when done.
    // Music changes right away on the playing track; SFX volume applies to the next sounds.
    public void ApplyMusicVolume(float volume)
    {
        musicVolume = Mathf.Clamp01(volume);
        float baseVolume = playlist != null && lastTrackIndex >= 0 && lastTrackIndex < playlist.Length ? playlist[lastTrackIndex].baseVolume : 1f;
        if (musicSource != null) musicSource.volume = baseVolume * musicVolume * musicDuck;
    }

    // 1 = normal, 0.3 = 30 % (the saved volume setting is not touched).
    public void SetMusicDuck(float factor)
    {
        musicDuck = Mathf.Clamp01(factor);
        ApplyMusicVolume(musicVolume);
    }

    public void ApplySfxVolume(float volume) => sfxVolume = Mathf.Clamp01(volume);

    public void SaveVolumes()
    {
        PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
        PlayerPrefs.SetFloat(SfxVolumeKey, sfxVolume);
        PlayerPrefs.Save();
    }

    // ---------- SFX ----------

    // Returns the pooled source playing it (null if no clip), to stop it early with FadeOutSFX.
    public AudioSource PlaySFX(AudioClip clip, float volume, float pitch)
    {
        if (clip == null) return null;

        AudioSource source = GetFreeSfxSource();
        source.clip = clip;
        source.volume = volume * sfxVolume;
        source.pitch = pitch;
        source.Play();
        return source;
    }

    // Stops a sound started by PlaySFX with a short fade (no click). Does nothing if that pooled source has moved on
    // to another clip or already finished. Real time.
    public void FadeOutSFX(AudioSource source, AudioClip clip, float fadeTime)
    {
        if (source == null || clip == null || source.clip != clip || !source.isPlaying) return;
        if (fadeTime <= 0f)
        {
            source.Stop();
            return;
        }
        StartCoroutine(FadeOutRoutine(source, clip, fadeTime));
    }

    private IEnumerator FadeOutRoutine(AudioSource source, AudioClip clip, float fadeTime)
    {
        float startVolume = source.volume;
        float elapsed = 0f;
        while (elapsed < fadeTime)
        {
            if (source == null || source.clip != clip || !source.isPlaying) yield break;   // reused or done
            elapsed += Time.unscaledDeltaTime;
            source.volume = startVolume * (1f - Mathf.Clamp01(elapsed / fadeTime));
            yield return null;
        }
        if (source != null && source.clip == clip) source.Stop();
    }

    private AudioSource GetFreeSfxSource()
    {
        foreach (AudioSource source in sfxSources)
        {
            if (!source.isPlaying) return source;
        }
        if (sfxSources.Count < maxSfxSources) return CreateSfxSource();

        AudioSource stolen = sfxSources[nextStealIndex];   // all busy: reuse in turn
        nextStealIndex = (nextStealIndex + 1) % sfxSources.Count;
        stolen.Stop();
        return stolen;
    }

    private AudioSource CreateSfxSource()
    {
        GameObject sourceObject = new GameObject($"SFX_{sfxSources.Count}");
        sourceObject.transform.SetParent(sfxRoot, false);
        AudioSource source = sourceObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        sfxSources.Add(source);
        return source;
    }
}
