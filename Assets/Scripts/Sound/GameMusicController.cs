using UnityEngine;
using UnityEngine.Audio;
using System.Collections;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(AudioSource))]
public class GameMusicController : MonoBehaviour
{
    [System.Serializable]
    public struct RoomMusic
    {
        [Tooltip("Identifier used by room transitions to select this music.")]
        public string roomId;
        public AudioClip music;
        public AudioClip musicLoop;
        [Range(0f, 1f)] public float volume;
    }

    const string BattleModeMusicResourcesPath = "Sounds/BattleModeMusics";

    static readonly BattleModeMusicConfig[] BattleModeMusicConfigs =
    {
        new(BattleModeRules.BattleMusicSelection.SB1Battle, "SB1 - Battle", 0.5f),
        new(BattleModeRules.BattleMusicSelection.SB2Battle1, "SB2 - Battle1", 0.6f),
        new(BattleModeRules.BattleMusicSelection.SB2Battle2, "SB2 - Battle2", 0.6f, "SB2 - Battle2 Loop", 0.6f),
        new(BattleModeRules.BattleMusicSelection.SB2Battle3, "SB2 - Battle3", 0.6f, "SB2 - Battle3 Loop", 0.6f),
        new(BattleModeRules.BattleMusicSelection.SB3Battle, "SB3 - Battle", 0.3f, "SB3 - Battle Loop", 0.3f),
        new(BattleModeRules.BattleMusicSelection.SB4Battle, "SB4 - Battle", 0.5f, "SB4 - Battle Loop", 0.5f),
        new(BattleModeRules.BattleMusicSelection.SB5Battle1, "SB5 - Battle1", 0.5f, "SB5 - Battle1 Loop", 0.5f, "SB5 - Battle1 Critical", 0.5f),
        new(BattleModeRules.BattleMusicSelection.SB5Battle2, "SB5 - Battle2", 0.5f, null, 0.5f, "SB5 - Battle2 Critical", 0.5f),
    };

    public static GameMusicController Instance;

    private AudioSource musicSource;
    private AudioSource sfxSource;
    private AudioSource unpausedSfxSource;
    Coroutine musicTransitionRoutine;
    Coroutine preloadAndPlayRoutine;
    bool musicPausedForGamePause;
    float currentMusicVolume = 1f;
    float defaultMusicLoopVolume = 1f;
    const float MusicLoadTimeoutSeconds = 5f;
    // Music imports load in the background so scene loads never decode a whole track on the
    // main thread. Play() on a clip still loading is re-issued once its data arrives.
    AudioClip clipAwaitingData;

    public AudioClip defaultMusic;
    public AudioClip defaultMusicLoop;
    public AudioClip deathMusic;
    [Tooltip("Optional room-specific music. The default room is used by PlayDefaultMusic.")]
    public RoomMusic[] roomMusics;
    [SerializeField] private string defaultRoomId;
    [Header("Room Loudness Calibration")]
    [Tooltip("The loop whose perceived loudness is the target for room music normalization.")]
    public AudioClip roomMusicLoudnessReference;
    [Tooltip("The playback volume used by the reference music.")]
    [Range(0f, 1f)] public float roomMusicLoudnessReferenceVolume = 0.4f;
    [HideInInspector] public bool stageMusicLoudnessCalibrated;
    AudioClip battleCriticalMusic;

    [Range(0f, 1f)]
    public float defaultMusicVolume = 1f;

    float battleCriticalMusicVolume = 1f;

    private void Awake()
    {
        if (SceneManager.GetActiveScene().name == StageAssets.World3HallPortalSelectionController.SceneName &&
            StageAssets.World3HallChipAssemblyController.HasPendingReveal)
        {
            defaultMusic = Resources.Load<AudioClip>("Sounds/Stage_World3HallStageClear");
            defaultMusicLoop = null;
            if (TryGetRoomMusic("Stage_World3HallStageClear", out RoomMusic clearMusic))
                defaultMusicVolume = clearMusic.volume;
        }
        musicSource = GetComponent<AudioSource>();

        if (Instance != null && Instance != this)
        {
            Instance.ApplySceneMusicSettingsFrom(this);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        defaultMusicLoopVolume = defaultMusicVolume;
        ApplyDefaultRoomMusicSettings();
        UseAdventureSong();
        // The first scene controller is the persistent instance, so it does
        // not pass through ApplySceneMusicSettingsFrom. Preload here as well
        // to keep room transitions from synchronously loading their clips.
        PreloadDefaultMusic();

        if (musicSource != null)
        {
            musicSource.playOnAwake = false;
            musicSource.loop = true;
            musicSource.clip = null;
            musicSource.pitch = 1f;
        }

        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        sfxSource.loop = false;
        sfxSource.clip = null;

        unpausedSfxSource = gameObject.AddComponent<AudioSource>();
        unpausedSfxSource.playOnAwake = false;
        unpausedSfxSource.loop = false;
        unpausedSfxSource.clip = null;
        unpausedSfxSource.ignoreListenerPause = true;

        SceneManager.sceneLoaded += HandleSceneLoaded;
        GameAudioSettings.Changed += HandleAudioSettingsChanged;
    }

    private void Start()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!ConfigureBattleModeMusicForScene(scene))
            return;

        PreloadSelectedBattleMusicThenPlay();
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        GameAudioSettings.Changed -= HandleAudioSettingsChanged;
        Instance = null;
    }

    void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!ConfigureBattleModeMusicForScene(scene))
            return;

        PreloadSelectedBattleMusicThenPlay();
    }

    void ApplySceneMusicSettingsFrom(GameMusicController sceneMusicController)
    {
        if (sceneMusicController == null)
            return;

        defaultMusic = sceneMusicController.defaultMusic;
        defaultMusicLoop = sceneMusicController.defaultMusicLoop;
        defaultMusicLoopVolume = sceneMusicController.defaultMusicVolume;
        roomMusics = sceneMusicController.roomMusics;
        defaultRoomId = sceneMusicController.defaultRoomId;
        battleCriticalMusic = sceneMusicController.battleCriticalMusic;
        defaultMusicVolume = sceneMusicController.defaultMusicVolume;
        battleCriticalMusicVolume = sceneMusicController.battleCriticalMusicVolume;

        if (sceneMusicController.deathMusic != null)
            deathMusic = sceneMusicController.deathMusic;

        ApplyDefaultRoomMusicSettings();
        UseAdventureSong();
        PreloadDefaultMusic();
    }

    // Each stage of an adventure brings its own song to the same scene.
    internal void UseAdventureSong()
    {
        if (AdventureSession.Song is not { } song) return;
        defaultMusic = song.intro ? song.intro : song.loop;
        defaultMusicLoop = song.intro ? song.loop : null;
        defaultMusicVolume = defaultMusicLoopVolume = song.volume;
    }

    public void PlayMusic(AudioClip clip, float volume = 1f, bool loop = true, float pitch = 1f, bool restart = true)
    {
        Assets.Scripts.Netcode.BombermanNetworkManager.CoopPlayMusic(clip, volume, loop, pitch);
        PlayMusicLocal(clip, volume, loop, pitch, restart);
    }

    void PlayMusicLocal(AudioClip clip, float volume, bool loop, float pitch, bool restart)
    {
        if (clip == null || musicSource == null)
            return;

        if (!restart && musicSource.isPlaying && musicSource.clip == clip)
        {
            currentMusicVolume = Mathf.Clamp01(volume);
            musicSource.volume = GameAudioSettings.ApplyMusicVolume(currentMusicVolume);
            musicSource.pitch = pitch; musicSource.loop = loop;
            return;
        }
        StopMusicTransitionRoutine();

        bool sameClip = musicSource.clip == clip;

        musicSource.loop = loop;
        musicSource.clip = clip;
        currentMusicVolume = Mathf.Clamp01(volume);
        musicSource.volume = GameAudioSettings.ApplyMusicVolume(currentMusicVolume);
        musicSource.pitch = pitch;

        if (restart || !sameClip || !musicSource.isPlaying)
            musicSource.time = 0f;

        musicSource.Play();
        TrackClipAwaitingData(clip);
    }

    void TrackClipAwaitingData(AudioClip clip)
    {
        clipAwaitingData = clip != null && clip.loadState == AudioDataLoadState.Loading ? clip : null;
    }

    private void Update()
    {
        AudioClip clip = clipAwaitingData;
        if (clip == null || clip.loadState == AudioDataLoadState.Loading)
            return;

        clipAwaitingData = null;
        if (musicSource == null || musicSource.clip != clip || clip.loadState != AudioDataLoadState.Loaded)
            return;

        if (musicPausedForGamePause)
        {
            if (musicSource.isPlaying)
                musicSource.Pause();
        }
        else if (!musicSource.isPlaying)
        {
            musicSource.Play();
        }
    }

    public void PlayMusicIntroThenLoop(
        AudioClip introClip,
        float introVolume,
        AudioClip loopClip,
        float loopVolume,
        float pitch = 1f,
        bool restart = true)
    {
        Assets.Scripts.Netcode.BombermanNetworkManager.CoopPlayMusic(introClip, introVolume, false, pitch, loopClip, loopVolume);
        if (introClip == null || musicSource == null)
            return;

        if (!restart && musicSource.isPlaying && (musicSource.clip == introClip || (loopClip != null && musicSource.clip == loopClip)))
        {
            currentMusicVolume = Mathf.Clamp01(musicSource.clip == introClip ? introVolume : loopVolume);
            musicSource.volume = GameAudioSettings.ApplyMusicVolume(currentMusicVolume);
            musicSource.pitch = pitch;
            return;
        }
        StopMusicTransitionRoutine();

        if (loopClip == null)
        {
            PlayMusic(introClip, introVolume, true, pitch, restart);
            return;
        }

        PreloadAudioData(introClip);
        PreloadAudioData(loopClip);

        bool sameClip = musicSource.clip == introClip;

        musicSource.loop = false;
        musicSource.clip = introClip;
        currentMusicVolume = Mathf.Clamp01(introVolume);
        musicSource.volume = GameAudioSettings.ApplyMusicVolume(currentMusicVolume);
        musicSource.pitch = pitch;

        if (restart || !sameClip || !musicSource.isPlaying)
            musicSource.time = 0f;

        musicSource.Play();
        TrackClipAwaitingData(introClip);
        musicTransitionRoutine = StartCoroutine(PlayLoopAfterIntroRoutine(introClip, loopClip, loopVolume, pitch));
    }

    public void PlayDefaultMusic(bool restart = true)
    {
        if (TryGetRoomMusic(defaultRoomId, out RoomMusic roomMusic))
        {
            PlayRoomMusic(roomMusic, restart);
            return;
        }

        if (defaultMusic == null || musicSource == null)
            return;

        PlayMusicIntroThenLoop(defaultMusic, defaultMusicVolume, defaultMusicLoop, defaultMusicLoopVolume, 1f, restart);
    }

    public bool PlayRoomMusic(string roomId, bool restart = true)
    {
        if (!TryGetRoomMusic(roomId, out RoomMusic roomMusic))
            return false;

        PlayRoomMusic(roomMusic, restart);
        return true;
    }

    public bool PlayBattleModeMusicPreview(BattleModeRules.BattleMusicSelection selection, float volumeMultiplier = 1f)
    {
        if (selection == BattleModeRules.BattleMusicSelection.Random)
            return false;

        AudioClip[] battleModeClips = Resources.LoadAll<AudioClip>(BattleModeMusicResourcesPath);
        if (battleModeClips == null || battleModeClips.Length <= 0)
            return false;

        for (int i = 0; i < BattleModeMusicConfigs.Length; i++)
        {
            BattleModeMusicConfig config = BattleModeMusicConfigs[i];
            if (config.Selection != selection)
                continue;

            AudioClip introClip = FindClipByName(battleModeClips, config.IntroClipName);
            if (introClip == null)
                return false;

            AudioClip loopClip = string.IsNullOrWhiteSpace(config.LoopClipName)
                ? null
                : FindClipByName(battleModeClips, config.LoopClipName);

            float clampedMultiplier = Mathf.Clamp01(volumeMultiplier);
            PlayMusicIntroThenLoop(
                introClip,
                GetBattleModeClipVolume(config.IntroClipName, config.IntroVolume) * clampedMultiplier,
                loopClip,
                GetBattleModeClipVolume(config.LoopClipName, config.LoopVolume) * clampedMultiplier,
                1f,
                true);
            return true;
        }

        return false;
    }

    public void PlayDefaultMusicWithPitch(float pitch, bool restart = true)
    {
        if (defaultMusic == null || musicSource == null)
            return;

        PlayMusicIntroThenLoop(defaultMusic, defaultMusicVolume, defaultMusicLoop, defaultMusicLoopVolume, pitch, restart);
    }

    public bool PlayBattleCriticalMusic(bool restart = true)
    {
        if (battleCriticalMusic == null || musicSource == null)
            return false;

        PlayMusic(battleCriticalMusic, battleCriticalMusicVolume, true, 1f, restart);
        return true;
    }

    public void PlayDeathMusic(bool restart = true)
    {
        if (deathMusic == null || musicSource == null)
            return;

        PlayMusic(deathMusic, defaultMusicVolume, true, 1f, restart);
    }

    public void PlaySfx(AudioClip clip, float volume = 1f)
    {
        if (clip == null || sfxSource == null)
            return;

        GameAudioSettings.PlaySfx(sfxSource, clip, volume);
    }

    public void PlaySfxIgnoringListenerPause(AudioClip clip, float volume = 1f)
    {
        if (clip == null || unpausedSfxSource == null)
            return;

        GameAudioSettings.PlaySfx(unpausedSfxSource, clip, volume);
    }

    // Local UI notifications are already delivered to every peer by their owner.
    public void PlayLocalSfxIgnoringListenerPause(AudioClip clip, float volume = 1f)
    {
        if (clip != null && unpausedSfxSource != null)
            unpausedSfxSource.PlayOneShot(clip, GameAudioSettings.ApplySfxVolume(volume));
    }

    public void StopMusic()
    {
        Assets.Scripts.Netcode.BombermanNetworkManager.CoopPlayMusic(null, 0, false, 1f, stopped: true);
        if (musicSource == null)
            return;

        musicSource.Stop();
        musicSource.clip = null;
        musicSource.pitch = 1f;
        currentMusicVolume = 1f;
        musicPausedForGamePause = false;
        clipAwaitingData = null;
        StopMusicTransitionRoutine();
    }

    public void StopSfx()
    {
        if (sfxSource == null)
            return;

        sfxSource.Stop();
        sfxSource.clip = null;
    }

    public void PauseMusic()
    {
        if (musicSource == null)
            return;

        musicPausedForGamePause = true;

        if (musicSource.isPlaying)
            musicSource.Pause();
    }

    public void ResumeMusic()
    {
        if (musicSource == null)
            return;

        if (GamePauseController.IsPaused)
            return;

        if (!musicPausedForGamePause)
            return;

        musicPausedForGamePause = false;

        if (musicSource.clip == null)
            return;

        musicSource.UnPause();
    }

    public AudioSource GetMusicSource()
    {
        return musicSource;
    }

    public void PlayOneShotSfx(AudioClip clip, float volume = 1f)
    {
        if (sfxSource == null || clip == null)
            return;

        GameAudioSettings.PlaySfx(sfxSource, clip, volume);
    }

    public void ResumeMusicWithPitch(float pitch)
    {
        PlayDefaultMusicWithPitch(pitch, true);
    }

    public void ResetMusicPitch()
    {
        if (musicSource == null)
            return;

        musicSource.pitch = 1f;
    }

    IEnumerator PlayLoopAfterIntroRoutine(AudioClip introClip, AudioClip loopClip, float loopVolume, float pitch)
    {
        // Clients received the complete intro/loop pair and time it on their audio device.
        // A dedicated server has no playing AudioSource; its completion is not an audio clock.
        if (Assets.Scripts.Netcode.BombermanNetworkManager.IsCoopStage && Mirror.NetworkServer.active &&
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            yield break;
        PreloadAudioData(loopClip);
        // The intro clock starts when its data is ready; a background load must not shorten it.
        float introTimeoutAt = Time.realtimeSinceStartup + MusicLoadTimeoutSeconds;
        while (musicSource != null && musicSource.clip == introClip &&
               (introClip.loadState == AudioDataLoadState.Loading || clipAwaitingData == introClip) &&
               Time.realtimeSinceStartup < introTimeoutAt)
            yield return null;
        double previousDspTime = AudioSettings.dspTime;
        double playedClipSeconds = musicSource != null ? musicSource.time : 0;

        while (musicSource != null && musicSource.clip == introClip)
        {
            double dspTime = AudioSettings.dspTime;
            double dspDelta = System.Math.Max(0, dspTime - previousDspTime);
            previousDspTime = dspTime;
            if (musicPausedForGamePause)
            {
                yield return null;
                continue;
            }

            // isPlaying can be false on focus loss, and time resets at completion.
            // The audio-device clock still identifies the end while minimized.
            // It freezes with a suspended device; gameplay pause is excluded above.
            playedClipSeconds += dspDelta * Mathf.Abs(musicSource.pitch);
            if ((Application.isFocused && !musicSource.isPlaying) ||
                musicSource.time >= introClip.length || playedClipSeconds >= introClip.length)
                break;

            yield return null;
        }

        float timeoutAt = Time.realtimeSinceStartup + MusicLoadTimeoutSeconds;
        while (!IsAudioDataLoaded(loopClip))
        {
            if (Time.realtimeSinceStartup >= timeoutAt)
                break;

            yield return null;
        }

        if (musicSource == null || musicSource.clip != introClip)
        {
            musicTransitionRoutine = null;
            yield break;
        }

        musicTransitionRoutine = null;
        PlayMusicLocal(loopClip, loopVolume, true, pitch, true);
    }

    void StopMusicTransitionRoutine()
    {
        if (musicTransitionRoutine == null)
            return;

        StopCoroutine(musicTransitionRoutine);
        musicTransitionRoutine = null;
    }

    bool ConfigureBattleModeMusicForScene(Scene scene)
    {
        if (!IsBattleModeScene(scene))
            return false;

        AudioClip[] battleModeClips = Resources.LoadAll<AudioClip>(BattleModeMusicResourcesPath);
        if (battleModeClips == null || battleModeClips.Length <= 0)
            return false;

        BattleModeMusicConfig[] availableConfigs = GetAvailableBattleModeMusicConfigs(battleModeClips);
        if (availableConfigs.Length <= 0)
            return false;

        BattleModeMusicConfig selectedConfig = SelectBattleModeMusicConfig(availableConfigs);
        AudioClip selectedIntroClip = FindClipByName(battleModeClips, selectedConfig.IntroClipName);
        if (selectedIntroClip == null)
            return false;

        defaultMusic = selectedIntroClip;
        defaultMusicVolume = GetBattleModeClipVolume(selectedConfig.IntroClipName, selectedConfig.IntroVolume);
        defaultMusicLoopVolume = string.IsNullOrWhiteSpace(selectedConfig.LoopClipName)
            ? defaultMusicVolume
            : GetBattleModeClipVolume(selectedConfig.LoopClipName, selectedConfig.LoopVolume);
        defaultMusicLoop = null;
        battleCriticalMusic = null;
        battleCriticalMusicVolume = string.IsNullOrWhiteSpace(selectedConfig.CriticalClipName)
            ? selectedConfig.CriticalVolume
            : GetBattleModeClipVolume(selectedConfig.CriticalClipName, selectedConfig.CriticalVolume);

        if (!string.IsNullOrWhiteSpace(selectedConfig.LoopClipName))
            defaultMusicLoop = FindClipByName(battleModeClips, selectedConfig.LoopClipName);

        if (!string.IsNullOrWhiteSpace(selectedConfig.CriticalClipName))
            battleCriticalMusic = FindClipByName(battleModeClips, selectedConfig.CriticalClipName);

        PreloadSelectedBattleMusic();

        return true;
    }

    void PreloadSelectedBattleMusicThenPlay()
    {
        if (preloadAndPlayRoutine != null)
            StopCoroutine(preloadAndPlayRoutine);

        preloadAndPlayRoutine = StartCoroutine(PreloadSelectedBattleMusicThenPlayRoutine());
    }

    IEnumerator PreloadSelectedBattleMusicThenPlayRoutine()
    {
        PreloadSelectedBattleMusic();

        float timeoutAt = Time.realtimeSinceStartup + 5f;
        while (!IsAudioDataLoaded(defaultMusic) ||
               !IsAudioDataLoaded(defaultMusicLoop) ||
               !IsAudioDataLoaded(battleCriticalMusic))
        {
            if (Time.realtimeSinceStartup >= timeoutAt)
                break;

            yield return null;
        }

        yield return null; // Allow the arena entrance to take ownership of music playback.
        preloadAndPlayRoutine = null;
        if ((StageIntroTransition.Instance != null && StageIntroTransition.Instance.IntroRunning) ||
            Assets.Scripts.Netcode.BombermanNetworkManager.BattleStartPending) yield break;
        PlayDefaultMusic(true);
    }

    void ApplyMusicPauseStateIfNeeded()
    {
        if (musicSource == null)
            return;

        if (!musicPausedForGamePause)
            return;

        if (musicSource.isPlaying)
            musicSource.Pause();
    }

    void HandleAudioSettingsChanged()
    {
        if (musicSource != null)
            musicSource.volume = GameAudioSettings.ApplyMusicVolume(currentMusicVolume);
    }

    void PreloadSelectedBattleMusic()
    {
        PreloadAudioData(defaultMusic);
        PreloadAudioData(defaultMusicLoop);
        PreloadAudioData(battleCriticalMusic);
    }

    void PreloadDefaultMusic()
    {
        PreloadAudioData(defaultMusic);
        PreloadAudioData(defaultMusicLoop);
        PreloadAudioData(deathMusic);

        if (roomMusics == null)
            return;

        for (int i = 0; i < roomMusics.Length; i++)
            PreloadRoomMusic(roomMusics[i]);
    }

    void ApplyDefaultRoomMusicSettings()
    {
        if (!TryGetRoomMusic(defaultRoomId, out RoomMusic roomMusic))
            return;

        defaultMusic = roomMusic.music;
        defaultMusicLoop = roomMusic.musicLoop;
        defaultMusicVolume = roomMusic.volume;
    }

    bool TryGetRoomMusic(string roomId, out RoomMusic roomMusic)
    {
        if (!string.IsNullOrWhiteSpace(roomId) && roomMusics != null)
        {
            for (int i = 0; i < roomMusics.Length; i++)
            {
                if (string.Equals(roomMusics[i].roomId, roomId, System.StringComparison.OrdinalIgnoreCase) &&
                    roomMusics[i].music != null)
                {
                    roomMusic = roomMusics[i];
                    return true;
                }
            }
        }

        roomMusic = default;
        return false;
    }

    void PlayRoomMusic(RoomMusic roomMusic, bool restart)
    {
        PlayMusicIntroThenLoop(
            roomMusic.music,
            roomMusic.volume,
            roomMusic.musicLoop,
            roomMusic.volume,
            1f,
            restart);
    }

    void PreloadRoomMusic(RoomMusic roomMusic)
    {
        PreloadAudioData(roomMusic.music);
        PreloadAudioData(roomMusic.musicLoop);
    }

#if UNITY_EDITOR
    public bool CalibrateStageMusic(AudioClip referenceClip, float referenceVolume)
    {
        if (referenceClip == null)
            return false;

        float referenceRms = CalculateRepresentativeRms(referenceClip);
        if (referenceRms <= 0f)
            return false;

        float targetOutputRms = referenceRms * Mathf.Clamp01(referenceVolume);
        bool changed = false;

        Undo.RecordObject(this, "Calibrate Stage Music");

        if (defaultMusic != null)
        {
            AudioClip defaultClip = defaultMusicLoop != null ? defaultMusicLoop : defaultMusic;
            float defaultRms = CalculateRepresentativeRms(defaultClip);
            if (defaultRms > 0f)
            {
                defaultMusicVolume = Mathf.Clamp01(targetOutputRms / defaultRms);
                changed = true;
            }
        }

        if (roomMusics != null)
        {
            for (int i = 0; i < roomMusics.Length; i++)
            {
                AudioClip roomClip = roomMusics[i].musicLoop != null
                    ? roomMusics[i].musicLoop
                    : roomMusics[i].music;
                float roomRms = CalculateRepresentativeRms(roomClip);
                if (roomRms <= 0f)
                    continue;

                RoomMusic roomMusic = roomMusics[i];
                roomMusic.volume = Mathf.Clamp01(targetOutputRms / roomRms);
                roomMusics[i] = roomMusic;
                changed = true;
            }
        }

        if (!changed)
            return false;

        roomMusicLoudnessReference = referenceClip;
        roomMusicLoudnessReferenceVolume = Mathf.Clamp01(referenceVolume);
        stageMusicLoudnessCalibrated = true;
        EditorUtility.SetDirty(this);
        return true;
    }

    [ContextMenu("Normalize Room Music Volumes")]
    void NormalizeRoomMusicVolumes()
    {
        if (roomMusics == null || roomMusics.Length == 0)
            return;

        AudioClip calibrationReferenceClip = roomMusicLoudnessReference;
        if (calibrationReferenceClip == null)
        {
            Debug.LogWarning("Assign a Room Music Loudness Reference before normalizing room music volumes.", this);
            return;
        }

        float referenceRms = CalculateRepresentativeRms(calibrationReferenceClip);
        if (referenceRms <= 0f)
        {
            Debug.LogWarning("The Room Music Loudness Reference could not be sampled.", this);
            return;
        }

        float[] rmsLevels = new float[roomMusics.Length];

        for (int i = 0; i < roomMusics.Length; i++)
        {
            AudioClip roomClip = roomMusics[i].musicLoop != null
                ? roomMusics[i].musicLoop
                : roomMusics[i].music;
            float rms = CalculateRepresentativeRms(roomClip);
            if (rms <= 0f)
                continue;

            rmsLevels[i] = rms;
        }

        float targetOutputRms = referenceRms * Mathf.Clamp01(roomMusicLoudnessReferenceVolume);
        Undo.RecordObject(this, "Normalize Room Music Volumes");

        for (int i = 0; i < roomMusics.Length; i++)
        {
            if (rmsLevels[i] <= 0f)
                continue;

            RoomMusic roomMusic = roomMusics[i];
            roomMusic.volume = Mathf.Clamp01(targetOutputRms / rmsLevels[i]);
            roomMusics[i] = roomMusic;
        }

        stageMusicLoudnessCalibrated = true;
        EditorUtility.SetDirty(this);
    }

    public static float CalculateRepresentativeRms(AudioClip clip)
    {
        if (clip == null || clip.samples <= 0 || clip.channels <= 0)
            return 0f;

        if (clip.loadState == AudioDataLoadState.Unloaded)
            clip.LoadAudioData();
        // Music imports load in the background; calibration needs the decoded samples.
        var loadWatch = System.Diagnostics.Stopwatch.StartNew();
        while (clip.loadState == AudioDataLoadState.Loading && loadWatch.ElapsedMilliseconds < 30000)
            System.Threading.Thread.Sleep(10);

        const int windowCount = 12;
        int framesPerWindow = Mathf.Min(clip.frequency * 2, clip.samples);
        if (framesPerWindow <= 0)
            return 0f;

        float[] samples = new float[framesPerWindow * clip.channels];
        double sumSquares = 0d;
        long sampleCount = 0;
        int maxOffset = Mathf.Max(0, clip.samples - framesPerWindow);

        for (int window = 0; window < windowCount; window++)
        {
            int offset = windowCount == 1
                ? 0
                : Mathf.RoundToInt(maxOffset * (window / (float)(windowCount - 1)));
            if (!clip.GetData(samples, offset))
                continue;

            for (int sample = 0; sample < samples.Length; sample++)
            {
                sumSquares += samples[sample] * samples[sample];
                sampleCount++;
            }
        }

        return sampleCount > 0
            ? Mathf.Sqrt((float)(sumSquares / sampleCount))
            : 0f;
    }
#endif

    static void PreloadAudioData(AudioClip clip)
    {
        if (clip == null)
            return;

        SceneLoadProfiler.LoadAudioData(clip);
    }

    static bool IsAudioDataLoaded(AudioClip clip)
    {
        return clip == null ||
               clip.loadState == AudioDataLoadState.Loaded ||
               clip.loadState == AudioDataLoadState.Failed;
    }

    static BattleModeMusicConfig SelectBattleModeMusicConfig(BattleModeMusicConfig[] availableConfigs)
    {
        BattleModeRules.BattleMusicSelection selection = BattleModeRules.Instance != null
            ? BattleModeRules.Instance.CurrentBattleMusic
            : BattleModeRules.BattleMusicSelection.Random;

        if (selection != BattleModeRules.BattleMusicSelection.Random)
        {
            for (int i = 0; i < availableConfigs.Length; i++)
            {
                if (availableConfigs[i].Selection == selection)
                    return availableConfigs[i];
            }
        }

        int selectedMask = SaveSystem.GetBattleModeMusicSelectionMask();
        int matchingCount = 0;
        for (int i = 0; i < availableConfigs.Length; i++)
        {
            if (IsBattleModeMusicSelected(selectedMask, availableConfigs[i].Selection))
                matchingCount++;
        }

        if (matchingCount <= 0)
            return availableConfigs[Random.Range(0, availableConfigs.Length)];

        int pick = Random.Range(0, matchingCount);
        for (int i = 0; i < availableConfigs.Length; i++)
        {
            if (!IsBattleModeMusicSelected(selectedMask, availableConfigs[i].Selection))
                continue;

            if (pick == 0)
                return availableConfigs[i];

            pick--;
        }

        return availableConfigs[Random.Range(0, availableConfigs.Length)];
    }

    public static BattleModeRules.BattleMusicSelection[] GetBattleModeMusicSelections()
    {
        BattleModeRules.BattleMusicSelection[] result = new BattleModeRules.BattleMusicSelection[BattleModeMusicConfigs.Length + 1];
        result[0] = BattleModeRules.BattleMusicSelection.Random;
        for (int i = 0; i < BattleModeMusicConfigs.Length; i++)
            result[i + 1] = BattleModeMusicConfigs[i].Selection;

        return result;
    }

    public static string GetBattleModeMusicDisplayName(BattleModeRules.BattleMusicSelection selection)
    {
        for (int i = 0; i < BattleModeMusicConfigs.Length; i++)
        {
            if (BattleModeMusicConfigs[i].Selection == selection)
                return BattleModeMusicConfigs[i].IntroClipName;
        }

        return selection == BattleModeRules.BattleMusicSelection.Random
            ? "Random"
            : selection.ToString();
    }

    public static bool IsBattleModeMusicSelected(int selectionMask, BattleModeRules.BattleMusicSelection selection)
    {
        if (selection == BattleModeRules.BattleMusicSelection.Random)
            return selectionMask == 0;

        int bit = 1 << ((int)selection - 1);
        return (selectionMask & bit) != 0;
    }

    public static int SetBattleModeMusicSelected(int selectionMask, BattleModeRules.BattleMusicSelection selection, bool selected)
    {
        if (selection == BattleModeRules.BattleMusicSelection.Random)
            return selected ? 0 : selectionMask;

        int bit = 1 << ((int)selection - 1);
        return selected ? selectionMask | bit : selectionMask & ~bit;
    }

    public static string FormatBattleModeMusicDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return displayName;

        const string battlePrefix = "Battle";
        int battleIndex = displayName.IndexOf(battlePrefix, System.StringComparison.OrdinalIgnoreCase);
        if (battleIndex < 0)
            return displayName;

        int afterBattle = battleIndex + battlePrefix.Length;
        if (afterBattle >= displayName.Length || !char.IsDigit(displayName[afterBattle]))
            return displayName;

        return displayName.Insert(afterBattle, " ");
    }

    static bool IsBattleModeScene(Scene scene)
    {
        return scene.IsValid() &&
               scene.name.StartsWith("BattleMode_", System.StringComparison.OrdinalIgnoreCase);
    }

    static float GetBattleModeClipVolume(string clipName, float fallback)
    {
        MusicLoudnessCalibration calibration = Resources.Load<MusicLoudnessCalibration>(MusicLoudnessCalibration.ResourcesPath);
        return calibration != null
            ? calibration.GetVolume(clipName, fallback)
            : Mathf.Clamp01(fallback);
    }

    static BattleModeMusicConfig[] GetAvailableBattleModeMusicConfigs(AudioClip[] clips)
    {
        int count = 0;

        for (int i = 0; i < BattleModeMusicConfigs.Length; i++)
        {
            if (FindClipByName(clips, BattleModeMusicConfigs[i].IntroClipName) != null)
                count++;
        }

        BattleModeMusicConfig[] availableConfigs = new BattleModeMusicConfig[count];
        int next = 0;

        for (int i = 0; i < BattleModeMusicConfigs.Length; i++)
        {
            BattleModeMusicConfig config = BattleModeMusicConfigs[i];
            if (FindClipByName(clips, config.IntroClipName) == null)
                continue;

            availableConfigs[next] = config;
            next++;
        }

        return availableConfigs;
    }

    static AudioClip FindClipByName(AudioClip[] clips, string clipName)
    {
        if (clips == null || string.IsNullOrWhiteSpace(clipName))
            return null;

        for (int i = 0; i < clips.Length; i++)
        {
            AudioClip clip = clips[i];
            if (clip != null &&
                string.Equals(clip.name, clipName, System.StringComparison.OrdinalIgnoreCase))
            {
                return clip;
            }
        }

        return null;
    }

    readonly struct BattleModeMusicConfig
    {
        public readonly BattleModeRules.BattleMusicSelection Selection;
        public readonly string IntroClipName;
        public readonly float IntroVolume;
        public readonly string LoopClipName;
        public readonly float LoopVolume;
        public readonly string CriticalClipName;
        public readonly float CriticalVolume;

        public BattleModeMusicConfig(BattleModeRules.BattleMusicSelection selection, string introClipName, float introVolume)
            : this(selection, introClipName, introVolume, null, introVolume, null, introVolume)
        {
        }

        public BattleModeMusicConfig(
            BattleModeRules.BattleMusicSelection selection,
            string introClipName,
            float introVolume,
            string loopClipName,
            float loopVolume,
            string criticalClipName = null,
            float criticalVolume = -1f)
        {
            Selection = selection;
            IntroClipName = introClipName;
            IntroVolume = Mathf.Clamp01(introVolume);
            LoopClipName = loopClipName;
            LoopVolume = Mathf.Clamp01(loopVolume >= 0f ? loopVolume : introVolume);
            CriticalClipName = criticalClipName;
            CriticalVolume = Mathf.Clamp01(criticalVolume >= 0f ? criticalVolume : introVolume);
        }
    }
}
