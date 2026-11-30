using UnityEngine;

[DisallowMultipleComponent]
public sealed class BattleOverlayAudioIsolation : MonoBehaviour
{
    static int activeIsolationCount;
    static bool listenerWasPaused;

    AudioSource overlayAudioSource;
    AudioSource voiceSource;
    bool isolationActive;

    public static BattleOverlayAudioIsolation Begin(GameObject owner)
    {
        if (owner == null)
            return null;

        BattleOverlayAudioIsolation isolation = owner.GetComponent<BattleOverlayAudioIsolation>();
        if (isolation == null)
            isolation = owner.AddComponent<BattleOverlayAudioIsolation>();

        isolation.Activate();
        return isolation;
    }

    public void Play(AudioClip clip, float volume = 1f, bool loop = false)
    {
        if (clip == null)
            return;

        EnsureAudioSource();
        overlayAudioSource.Stop();
        overlayAudioSource.loop = loop;
        GameAudioSettings.PlaySfxClip(overlayAudioSource, clip, volume);
    }

    public void PlayMusic(AudioClip clip, float volume = 1f)
    {
        if (clip == null)
            return;

        EnsureAudioSource();
        overlayAudioSource.clip = clip;
        float gain = CalibratedGain(clip, volume);
        overlayAudioSource.volume = GameAudioSettings.ApplyMusicVolume(gain);
        overlayAudioSource.loop = false;
        overlayAudioSource.Play();
    }

    static float CalibratedGain(AudioClip clip, float fallback)
    {
        var calibration = Resources.Load<MusicLoudnessCalibration>(MusicLoudnessCalibration.ResourcesPath);
        return calibration != null ? calibration.GetVolume(clip.name, fallback) : fallback;
    }

    public void PlayVoice(AudioClip clip)
    {
        if (clip == null)
            return;

        if (voiceSource == null)
            voiceSource = CreateAudioSource();
        float gain = CalibratedGain(clip, 1f);
        voiceSource.volume = GameAudioSettings.ApplyVoiceSfxVolume(gain);
        voiceSource.clip = clip;
        voiceSource.loop = false;
        voiceSource.Play();
    }

    public void Stop()
    {
        if (voiceSource != null)
            voiceSource.Stop();

        if (overlayAudioSource == null)
            return;

        overlayAudioSource.Stop();
        overlayAudioSource.clip = null;
    }

    void Activate()
    {
        if (isolationActive)
            return;

        EnsureAudioSource();

        if (activeIsolationCount == 0)
            listenerWasPaused = AudioListener.pause;

        activeIsolationCount++;
        isolationActive = true;

        StopGameplayAudio();
        AudioListener.pause = true;
    }

    void EnsureAudioSource()
    {
        if (overlayAudioSource != null)
            return;

        overlayAudioSource = CreateAudioSource();
    }

    AudioSource CreateAudioSource()
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.ignoreListenerPause = true;

        AudioSource musicSource = GameMusicController.Instance != null
            ? GameMusicController.Instance.GetMusicSource()
            : null;

        if (musicSource != null)
            source.outputAudioMixerGroup = musicSource.outputAudioMixerGroup;
        return source;
    }

    void StopGameplayAudio()
    {
        if (GameMusicController.Instance != null)
        {
            GameMusicController.Instance.StopMusic();
            GameMusicController.Instance.StopSfx();
        }

        AudioSource[] audioSources = FindObjectsByType<AudioSource>(FindObjectsInactive.Include);
        for (int i = 0; i < audioSources.Length; i++)
        {
            AudioSource source = audioSources[i];
            if (source == null || source == overlayAudioSource)
                continue;

            string sourceName = source.gameObject != null ? source.gameObject.name : string.Empty;
            bool isUnlockToastSfx = sourceName == UnlockToastPresenter.UnlockSfxSourceName;

            if (isUnlockToastSfx)
                continue;

            source.Stop();
        }
    }

    void OnDestroy()
    {
        if (!isolationActive)
            return;

        isolationActive = false;
        activeIsolationCount = Mathf.Max(0, activeIsolationCount - 1);

        if (activeIsolationCount == 0)
        {
            AudioListener.pause = listenerWasPaused;
        }
    }
}
