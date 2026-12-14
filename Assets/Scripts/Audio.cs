using System.Collections.Generic;
using UnityEngine;

// All the game's sound. It starts by itself and lives between scenes, so you don't need to add it to any scene.
//   Audio.Play(clips, position)  a sound in the world: quieter the farther from where the camera looks, skipped if too far
//   Audio.PlayUI(clips)          a sound with no position (UI, loot, wave start)
//   Audio.PlayMusic(clip)        crossfades to a looping track
// Every call takes a group of clips (one is picked at random, with a little pitch change). Empty or null = silent.
// The same group never plays twice within a short time, so a minigun or 20 hits in one frame don't pile up into noise.
// The pool of sources is fixed and nothing is allocated while playing.
public class Audio : MonoBehaviour
{
    const int Voices = 16;                 // sounds that can play at once; the oldest is cut when all are busy
    const float NearDistance = 10f;        // full volume closer than this to the camera's focus point
    const float FarDistance = 35f;         // silent (and skipped) beyond this
    const float PitchJitter = 0.06f;       // +-6% so repeated sounds don't sound identical
    const float FadeSeconds = 1f;          // music crossfade
    const float DefaultInterval = 0.05f;   // seconds before the same group may play again

    static Audio instance;
    static float sfxVolume = -1f, musicVolume = -1f;   // -1 = not read from PlayerPrefs yet
    static readonly Dictionary<AudioClip[], float> lastPlayed = new Dictionary<AudioClip[], float>();

    // The player's choices (settings, 0 to 1), kept between runs.
    public static float SfxVolume
    {
        get
        {
            if (sfxVolume < 0f) sfxVolume = PlayerPrefs.GetFloat("SfxVolume", 1f);
            return sfxVolume;
        }
        set
        {
            sfxVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat("SfxVolume", sfxVolume);
        }
    }

    public static float MusicVolume
    {
        get
        {
            if (musicVolume < 0f) musicVolume = PlayerPrefs.GetFloat("MusicVolume", 0.6f);
            return musicVolume;
        }
        set
        {
            musicVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat("MusicVolume", musicVolume);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        sfxVolume = musicVolume = -1f;
        lastPlayed.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("Audio");
        DontDestroyOnLoad(go);
        go.AddComponent<Audio>();
    }

    AudioSource[] voices;
    int nextVoice;
    AudioSource ui;
    readonly AudioSource[] music = new AudioSource[2];
    readonly float[] level = new float[2];      // 0..1 fade of each music source
    readonly float[] target = new float[2];
    int active;                                 // the music source that plays the current track
    AudioClip currentMusic;
    Vector3 focus;                              // the spot on the ground the camera looks at
    bool hasFocus;
    bool pausedByTimeScale;

    void Awake()
    {
        instance = this;

        voices = new AudioSource[Voices];
        for (int i = 0; i < voices.Length; i++) voices[i] = NewSource();

        ui = NewSource();
        ui.ignoreListenerPause = true;   // the pause menu freezes the game, but its buttons still click

        for (int i = 0; i < music.Length; i++)
        {
            music[i] = NewSource();
            music[i].loop = true;
            music[i].ignoreListenerPause = true;   // music keeps playing while paused
        }
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // Always 2D: the camera is high above the action, so distance is handled in Play instead of by 3D sound.
    AudioSource NewSource()
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = 0f;
        return s;
    }

    void Update()
    {
        // Sound effects (and weapon loops) freeze with the game; music and UI sounds ignore this.
        bool freeze = Time.timeScale == 0f;
        if (freeze != pausedByTimeScale)
        {
            pausedByTimeScale = freeze;
            AudioListener.pause = freeze;
        }

        UpdateFocus();

        // Fades use unscaled time, so the music still fades while the game is paused.
        float step = Time.unscaledDeltaTime / FadeSeconds;
        for (int i = 0; i < music.Length; i++)
        {
            level[i] = Mathf.MoveTowards(level[i], target[i], step);
            music[i].volume = level[i] * MusicVolume;
            if (level[i] <= 0f && target[i] <= 0f && music[i].isPlaying) music[i].Stop();
        }
    }

    // Where the camera's view line meets the ground. Sounds are quieter the farther they are from it.
    void UpdateFocus()
    {
        hasFocus = false;
        Camera cam = Camera.main;
        if (cam == null) return;

        Transform t = cam.transform;
        Vector3 f = t.forward;
        if (f.y > -0.05f) return;   // looking at the horizon or up: no ground point

        focus = t.position + f * (-t.position.y / f.y);
        hasFocus = true;
    }

    // ---- Sound effects --------------------------------------------------------------

    // A sound at a place in the world. minInterval: seconds before this same group may play again.
    public static void Play(AudioClip[] clips, Vector3 position, float volume = 1f, float minInterval = DefaultInterval)
    {
        if (instance == null || clips == null || clips.Length == 0) return;
        instance.PlayAt(clips, position, volume, minInterval);
    }

    // A sound with no place: UI, loot, wave start, boss roar.
    public static void PlayUI(AudioClip[] clips, float volume = 1f, float minInterval = DefaultInterval)
    {
        if (instance == null) return;
        AudioClip clip = Pick(clips, minInterval);
        if (clip != null) instance.ui.PlayOneShot(clip, volume * SfxVolume);
    }

    void PlayAt(AudioClip[] clips, Vector3 position, float volume, float minInterval)
    {
        float gain = volume * SfxVolume;
        if (hasFocus)
        {
            Vector3 d = position - focus;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist >= FarDistance) return;
            if (dist > NearDistance) gain *= 1f - (dist - NearDistance) / (FarDistance - NearDistance);
        }
        if (gain <= 0.001f) return;

        AudioClip clip = Pick(clips, minInterval);
        if (clip == null) return;

        // Round robin: the next source is the one that has been playing the longest.
        AudioSource v = voices[nextVoice];
        nextVoice = (nextVoice + 1) % voices.Length;
        v.clip = clip;
        v.volume = gain;
        v.pitch = 1f + Random.Range(-PitchJitter, PitchJitter);
        v.Play();
    }

    // A random clip of the group, or null when the group is empty or played too recently.
    // The dictionary is keyed by the group's array itself, so after the first time nothing is allocated.
    static AudioClip Pick(AudioClip[] clips, float minInterval)
    {
        if (clips == null || clips.Length == 0) return null;

        float now = Time.unscaledTime;
        if (lastPlayed.TryGetValue(clips, out float last) && now - last < minInterval) return null;
        lastPlayed[clips] = now;

        return clips[Random.Range(0, clips.Length)];
    }

    // ---- Music ------------------------------------------------------------------------

    // null fades the music out. Asking for the track that already plays does nothing.
    public static void PlayMusic(AudioClip clip)
    {
        if (instance != null) instance.SwitchMusic(clip);
    }

    void SwitchMusic(AudioClip clip)
    {
        if (clip == currentMusic) return;
        currentMusic = clip;

        target[active] = 0f;   // the old track fades out, Update stops it when silent
        active = 1 - active;
        if (clip == null) return;

        AudioSource s = music[active];
        s.clip = clip;
        s.volume = 0f;
        level[active] = 0f;
        target[active] = 1f;
        s.Play();
    }
}
