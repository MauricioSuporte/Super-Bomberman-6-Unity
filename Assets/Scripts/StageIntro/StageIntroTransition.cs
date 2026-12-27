using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(-500)]
public partial class StageIntroTransition : MonoBehaviour
{
    private static readonly WaitForSecondsRealtime _waitForSecondsRealtime2 = new(2f);
    private static readonly WaitForSecondsRealtime _waitForSecondsRealtimeStartDelay = new(0.5f);
    private const float AudioPreloadTimeoutSeconds = 3f;

    public static StageIntroTransition Instance;

    [Header("Fade")]
    public Image fadeImage;

    Coroutine fadeOutCoroutine;

    [Header("Audio")]
    public AudioClip introMusic;

    [Header("Stage Start SFX (Resources/Sounds)")]
    [SerializeField] private bool playStartSfxOnIntroEnd = true;
    private readonly float startSfxVolume = 0.5f;

    [Header("Stage Intro")]
    [SerializeField] private bool showStagePresentation = true;
    public StageLabel stageLabel;
    public int world = 1;
    public int stageNumber = 1;

    [Header("Gameplay Root")]
    public GameObject gameplayRoot;

    [Tooltip("Keep player controls disabled after the intro for scenes with scripted selection and movement.")]
    [SerializeField] private bool keepPlayerInputLockedAfterIntro;

    [Header("Only Stage_1-7")]
    public string stage17SceneName = "Stage_1-7";

    public bool IntroRunning { get; private set; }
    public bool EndingRunning { get; private set; }

    [Header("Debug / Overrides (Inspector is display-only during Play)")]
    [SerializeField] private bool skipPreIntroWalkNextRound_Inspector;

    static bool skipPreIntroWalkNextRound;

    MovementController[] movementControllers = new MovementController[0];
    BombController[] bombControllers = new BombController[0];
    PlayerManualDismount[] manualDismounts = new PlayerManualDismount[0];

    static AudioClip s_startSfxClip;

    [Header("Pre-Intro Walk (optional)")]
    public StagePreIntroPlayersWalk preIntroWalk;

    public static void SkipPreIntroWalkOnNextLoad()
    {
        skipPreIntroWalkNextRound = true;
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        skipPreIntroWalkNextRound_Inspector = skipPreIntroWalkNextRound;
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (Application.isPlaying)
            return;

        skipPreIntroWalkNextRound = skipPreIntroWalkNextRound_Inspector;
    }
#endif

    void Start()
    {
        if (IsBattleModeScene())
        {
            StartCoroutine(BattleRoundEntrance());
            return;
        }
        // Co-op runs the native intro on the server after all human players spawn.
        // Clients display replicated fades, labels, animation and audio.
        if (Assets.Scripts.Netcode.NetSync.IsOnline &&
            (!Assets.Scripts.Netcode.BombermanNetworkManager.IsCoopStage || !Mirror.NetworkServer.active))
        {
            IntroRunning = false;
            EndingRunning = false;
            Time.timeScale = 1f;
            if (gameplayRoot != null)
                gameplayRoot.SetActive(true);
            return;
        }

        PlayerPersistentStats.EnsureSessionBooted();

        if (GameMusicController.Instance != null && !QuickRooms.Active)
            GameMusicController.Instance.StopMusic();

        IntroRunning = true;
        EndingRunning = false;

        if (stageLabel != null)
            stageLabel.gameObject.SetActive(false);

        GamePauseController.ClearPauseFlag();
        Time.timeScale = 0f;

        if (gameplayRoot != null)
            gameplayRoot.SetActive(false);

        RefreshControllers(includeInactive: true);
        DisableGameplayControllersAndHideSprites(hideLouieAndEggs: IsStage17());

        if (fadeImage != null)
        {
            fadeImage.gameObject.SetActive(true);
            fadeImage.transform.SetAsLastSibling();
            SetFadeAlpha(1f);
        }

        StartCoroutine(FadeInToGame());
    }

    void RefreshControllers(bool includeInactive)
    {
        var inactive = includeInactive ? FindObjectsInactive.Include : FindObjectsInactive.Exclude;

        movementControllers = FindObjectsByType<MovementController>(inactive);
        bombControllers = FindObjectsByType<BombController>(inactive);
        manualDismounts = FindObjectsByType<PlayerManualDismount>(inactive);
    }

    void DisableGameplayControllersAndHideSprites(bool hideLouieAndEggs)
    {
        for (int i = 0; i < movementControllers.Length; i++)
        {
            var m = movementControllers[i];
            if (m == null) continue;

            bool isPlayer = m.CompareTag("Player") || m.GetComponent<PlayerIdentity>() != null;
            if (!isPlayer)
                continue;

            Vector2 idleFace = ShouldFaceUpOnIntro() ? Vector2.up : Vector2.down;
            m.SetInputLocked(true, true, idleFace);
            m.ApplyDirectionFromVector(Vector2.zero);

            if (m.Rigidbody != null)
                m.Rigidbody.linearVelocity = Vector2.zero;

            m.enabled = false;
            m.SetAllSpritesVisible(false);

            ApplyLouieAndEggsIntroVisibility(m, visible: !hideLouieAndEggs);
        }

        for (int i = 0; i < bombControllers.Length; i++)
        {
            var b = bombControllers[i];
            if (b == null) continue;

            bool isPlayer = b.CompareTag("Player") || b.GetComponent<PlayerIdentity>() != null;
            if (!isPlayer)
                continue;

            b.enabled = false;
        }

        for (int i = 0; i < manualDismounts.Length; i++)
        {
            var d = manualDismounts[i];
            if (d == null) continue;

            bool isPlayer = d.CompareTag("Player") || d.GetComponent<PlayerIdentity>() != null;
            if (!isPlayer)
                continue;

            d.enabled = false;
        }
    }

    void ApplyLouieAndEggsIntroVisibility(MovementController m, bool visible)
    {
        if (m == null) return;

        var q = m.GetComponentInChildren<MountEggQueue>(true);
        if (q != null)
        {
            if (!q.gameObject.activeSelf)
                q.gameObject.SetActive(true);

            q.ForceVisible(visible);

            if (visible)
                q.RebindAndReseedNow(resetHistoryToOwnerNow: true);
        }

        if (m.TryGetComponent<PlayerMountCompanion>(out var comp) && comp != null)
            comp.SetMountedLouieVisible(visible);

        var rider = m.GetComponentInChildren<MountVisualController>(true);
        if (rider != null)
            rider.gameObject.SetActive(visible);
    }

    bool IsStage17()
    {
        var scene = SceneManager.GetActiveScene();
        return scene.IsValid() && scene.name == stage17SceneName;
    }

    void SetFadeAlpha(float a)
    {
        if (fadeImage == null) return;
        var c = fadeImage.color;
        c.a = a;
        fadeImage.color = c;
    }

    IEnumerator PreloadIntroAudio()
    {
        EnsureStartClipLoaded();
        RequestAudioDataLoad(s_startSfxClip);

        yield return null;

        var gmc = GameMusicController.Instance;
        if (gmc != null)
        {
            RequestAudioDataLoad(gmc.defaultMusic);
            RequestAudioDataLoad(gmc.defaultMusicLoop);
        }

        RequestAudioDataLoad(introMusic);

        float timeoutAt = Time.realtimeSinceStartup + AudioPreloadTimeoutSeconds;
        while (!IsClipReady(s_startSfxClip) ||
               !IsClipReady(introMusic) ||
               (gmc != null && (!IsClipReady(gmc.defaultMusic) || !IsClipReady(gmc.defaultMusicLoop))))
        {
            if (Time.realtimeSinceStartup >= timeoutAt)
                break;

            yield return null;
        }

        yield return null;
    }

    IEnumerator FadeInToGame()
    {
        bool isBattleMode = IsBattleModeScene();

        if (gameplayRoot != null)
            gameplayRoot.SetActive(true);

        yield return Assets.Scripts.Netcode.BombermanNetworkManager.WaitForOnlineSceneReady();
        if (Assets.Scripts.Netcode.BombermanNetworkManager.IsCoopStage)
            yield return new WaitUntil(() => Assets.Scripts.Netcode.BombermanNetworkManager.OnlineCoopPlayersReady);

        if (!QuickRooms.Active) yield return PreloadIntroAudio();

        LoadProbe.Begin();
        var spawner = FindAnyObjectByType<PlayersSpawner>();
        if (spawner != null)
            spawner.SpawnNow();
        LoadProbe.Mark("stage spawn total");

        bool skipPreIntroNow =
            StagePreIntroPlayersWalk.ConsumeSkipOnNextLoad() | skipPreIntroWalkNextRound;
        skipPreIntroNow |= BossRushSession.IsActive || Assets.Scripts.Netcode.BombermanNetworkManager.HasAlreadyEnteredCoopStage(gameObject.scene.name);

        skipPreIntroWalkNextRound = false;
        skipPreIntroWalkNextRound_Inspector = false;

        bool hasPreIntro = !isBattleMode && (preIntroWalk != null && preIntroWalk.IsEnabled && !skipPreIntroNow);

        if (skipPreIntroNow && preIntroWalk != null)
            preIntroWalk.ForceMainCameraActive();

        if (hasPreIntro)
            preIntroWalk.PrepareEntranceCamerasForIntro();

        if (hasPreIntro)
            preIntroWalk.PreSnapPlayersForSequence();

        RefreshControllers(includeInactive: false);
        DisableGameplayControllersAndHideSprites(hideLouieAndEggs: IsStage17());

        yield return null;

        LoadProbe.Begin();
        RefreshControllers(includeInactive: false);
        LoadProbe.Mark("stage refresh");
        DisableGameplayControllersAndHideSprites(hideLouieAndEggs: IsStage17());
        LoadProbe.Mark("stage hide");

        ResyncSpawnedPlayersFromIdentity();
        LoadProbe.Mark("stage resync");
        ApplyPersistentPlayerSkin();
        LoadProbe.Mark("stage skin");

        for (int i = 0; i < movementControllers.Length; i++)
        {
            var m = movementControllers[i];
            if (m == null)
                continue;

            m.SyncMountedFromPersistent();

            if (IsStage17() && m.CompareTag("Player"))
            {
                m.SetAllSpritesVisible(false);

                if (m.TryGetComponent<PlayerMountCompanion>(out var comp) && comp != null)
                    comp.SetMountedLouieVisible(false);

                var q = m.GetComponentInChildren<MountEggQueue>(true);
                if (q != null)
                    q.ForceVisible(false);

                var rider = m.GetComponentInChildren<MountVisualController>(true);
                if (rider != null)
                    rider.gameObject.SetActive(false);

                m.enabled = false;

                var b = m.GetComponent<BombController>();
                if (b != null) b.enabled = false;

                var d = m.GetComponent<PlayerManualDismount>();
                if (d != null) d.enabled = false;

                continue;
            }

            ApplyLouieAndEggsIntroVisibility(m, visible: true);
            m.EnableExclusiveFromState();
            if (m.gameObject.scene.name == StageAssets.World3HallPortalSelectionController.SceneName &&
                m.CompareTag("Player"))
                m.ForceMountedUpExclusive();
        }

        yield return null;

        var mainCam = Camera.main;
        if (mainCam != null)
        {
            if (mainCam.TryGetComponent<CameraFollowClamp2D>(out var camFollow))
                camFollow.ForceSnapNow(refreshPlayersNow: true);
        }

        if (fadeImage == null)
        {
            if (hasPreIntro)
                yield return preIntroWalk.Play(spawner);

            if (hasPreIntro)
                TryPlayIntroMusic();

            if (isBattleMode)
            {
                GamePauseController.ClearPauseFlag();
                Time.timeScale = 1f;
                EnableGameplay();
                TryStartDefaultMusicNormalFlow();
                yield break;
            }

            if (!showStagePresentation)
            {
                GamePauseController.ClearPauseFlag();
                Time.timeScale = 1f;
                EnableGameplay();
                TryStartDefaultMusicNormalFlow();
                yield break;
            }

            if (stageLabel != null)
            {
                stageLabel.gameObject.SetActive(true);
                stageLabel.SetStage(world, stageNumber);
            }

            yield return PreloadIntroAudio();

            yield return _waitForSecondsRealtime2;

            if (stageLabel != null)
                stageLabel.gameObject.SetActive(false);

            GamePauseController.ClearPauseFlag();
            Time.timeScale = 1f;
            EnableGameplay();

            if (!IsStage17())
                yield return PlayStartSfxThenMusic();

            yield break;
        }

        float duration = QuickRooms.Active ? 0.25f : isBattleMode ? 0.5f : 1f;
        float t = 0f;
        Color baseColor = fadeImage.color;

        if (!isBattleMode && !hasPreIntro && !QuickRooms.Active)
        {
            TryPlayIntroMusic();
        }

        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float a = 1f - Mathf.Clamp01(t / duration);
            fadeImage.color = new Color(baseColor.r, baseColor.g, baseColor.b, a);
            yield return null;
        }

        fadeImage.gameObject.SetActive(false);

        // The next room begins at once, and the song goes on.
        if (QuickRooms.Active)
        {
            GamePauseController.ClearPauseFlag();
            Time.timeScale = 1f;
            EnableGameplay();
            if (GameMusicController.Instance != null) GameMusicController.Instance.PlayDefaultMusic(false);
            yield break;
        }

        if (isBattleMode)
        {
            GamePauseController.ClearPauseFlag();
            Time.timeScale = 1f;
            EnableGameplay();
            TryStartDefaultMusicNormalFlow();
            yield break;
        }

        if (!showStagePresentation)
        {
            GamePauseController.ClearPauseFlag();
            Time.timeScale = 1f;
            EnableGameplay();
            TryStartDefaultMusicNormalFlow();
            yield break;
        }

        if (!IsStage17() && hasPreIntro)
            yield return preIntroWalk.Play(spawner);

        if (hasPreIntro)
            TryPlayIntroMusic();

        if (stageLabel != null)
        {
            stageLabel.gameObject.SetActive(true);
            stageLabel.SetStage(world, stageNumber);
        }

        yield return _waitForSecondsRealtime2;

        if (stageLabel != null)
            stageLabel.gameObject.SetActive(false);

        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;
        EnableGameplay();

        if (!IsStage17())
            yield return PlayStartSfxThenMusic();
    }

    private static void EnsureStartClipLoaded()
    {
        if (s_startSfxClip != null)
            return;

        s_startSfxClip = Resources.Load<AudioClip>("Sounds/start");
    }

    private IEnumerator PlayStartSfxThenMusic()
    {
        if (GameMusicController.Instance == null)
            yield break;

        if (playStartSfxOnIntroEnd)
        {
            EnsureStartClipLoaded();
            if (s_startSfxClip != null)
                GameMusicController.Instance.PlaySfx(s_startSfxClip, startSfxVolume);
        }

        yield return _waitForSecondsRealtimeStartDelay;

        TryStartDefaultMusicNormalFlow();
    }

    void TryStartDefaultMusicNormalFlow()
    {
        if (GameMusicController.Instance != null && GameMusicController.Instance.defaultMusic != null)
            GameMusicController.Instance.PlayDefaultMusic(true);
    }

    bool IsBattleModeScene()
    {
        var scene = SceneManager.GetActiveScene();
        return scene.IsValid() &&
               scene.name.StartsWith("BattleMode_", System.StringComparison.OrdinalIgnoreCase);
    }

    void EnableGameplay()
    {
        RefreshControllers(includeInactive: false);

        if (IsStage17())
        {
            for (int i = 0; i < movementControllers.Length; i++)
            {
                var m = movementControllers[i];
                if (!m) continue;

                bool isPlayer = m.CompareTag("Player") || m.GetComponent<PlayerIdentity>() != null;
                if (!isPlayer)
                    continue;

                m.SetInputLocked(true, true);
                m.enabled = false;
                m.SetAllSpritesVisible(false);

                if (m.Rigidbody != null)
                {
                    m.Rigidbody.simulated = false;
                    m.Rigidbody.linearVelocity = Vector2.zero;
                }

                var q = m.GetComponentInChildren<MountEggQueue>(true);
                if (q != null)
                    q.ForceVisible(false);

                if (m.TryGetComponent<PlayerMountCompanion>(out var comp) && comp != null)
                    comp.SetMountedLouieVisible(false);

                var rider = m.GetComponentInChildren<MountVisualController>(true);
                if (rider != null)
                    rider.gameObject.SetActive(false);

                var b = m.GetComponent<BombController>();
                if (b != null) b.enabled = false;

                var d = m.GetComponent<PlayerManualDismount>();
                if (d != null) d.enabled = false;
            }

            for (int i = 0; i < manualDismounts.Length; i++)
                if (manualDismounts[i] != null)
                    manualDismounts[i].enabled = false;

            IntroRunning = false;
            return;
        }

        foreach (var m in movementControllers)
        {
            if (!m) continue;

            // Mounted Louies are driven by MountVisualController. Their own
            // movement must stay disabled when the stage intro releases players.
            if (m is MountMovementController && m.GetComponentInParent<PlayerIdentity>() != null)
                continue;

            bool isPlayer = m.CompareTag("Player") || m.GetComponent<PlayerIdentity>() != null;
            if (isPlayer)
            {
                if (m.TryGetComponent<Collider2D>(out var col)) col.enabled = true;

                if (m.Rigidbody != null)
                    m.Rigidbody.simulated = true;
            }

            m.SetInputLocked(isPlayer && keepPlayerInputLockedAfterIntro, true);
            m.enabled = true;
        }

        foreach (var b in bombControllers)
        {
            if (b == null) continue;
            if (b.GetComponent<MountMovementController>() != null &&
                b.GetComponentInParent<PlayerIdentity>() != null)
                continue;

            b.enabled = !keepPlayerInputLockedAfterIntro;
        }

        for (int i = 0; i < manualDismounts.Length; i++)
        {
            var d = manualDismounts[i];
            if (d == null) continue;

            bool isPlayer = d.CompareTag("Player") || d.GetComponent<PlayerIdentity>() != null;
            if (!isPlayer)
                continue;

            d.enabled = !keepPlayerInputLockedAfterIntro;
        }

        IntroRunning = false;
    }

    public void StartEndingScreenSequence()
    {
        EndingRunning = true;

        StopAllCoroutines();
        StartCoroutine(EndingScreenSequence());
    }

    IEnumerator EndingScreenSequence()
    {
        GamePauseController.ClearPauseFlag();
        Time.timeScale = 0f;

        if (stageLabel != null)
            stageLabel.gameObject.SetActive(false);

        if (gameplayRoot != null)
            gameplayRoot.SetActive(false);

        if (fadeImage != null)
        {
            fadeImage.gameObject.SetActive(true);
            fadeImage.transform.SetAsLastSibling();
            var fc = fadeImage.color;
            fc.a = 1f;
            fadeImage.color = fc;
        }

        if (EndingScreenController.Instance != null)
            yield return EndingScreenController.Instance.Play(null);

        if (GameMusicController.Instance != null)
            GameMusicController.Instance.StopMusic();

        GamePauseController.ClearPauseFlag();
        Time.timeScale = 1f;

        PlayerPersistentStats.ResetToDefaultsAll();

        EndingRunning = false;
    }

    void ApplyPersistentPlayerSkin()
    {
        var ids = FrameObjectCache<PlayerIdentity>.Active();

        for (int i = 0; i < ids.Length; i++)
        {
            var id = ids[i];
            if (id == null) continue;

            int playerId = Mathf.Clamp(id.playerId, 1, 6);
            var state = PlayerPersistentStats.Get(playerId);

            var skins = id.GetComponentsInChildren<PlayerBomberSkinController>(true);
            for (int s = 0; s < skins.Length; s++)
                if (skins[s] != null)
                    skins[s].Apply(state.Character, state.Skin);
        }
    }

    void ResyncSpawnedPlayersFromIdentity()
    {
        var ids = FrameObjectCache<PlayerIdentity>.Active();

        for (int i = 0; i < ids.Length; i++)
        {
            var id = ids[i];
            if (id == null) continue;

            int playerId = Mathf.Clamp(id.playerId, 1, 6);

            if (!id.TryGetComponent<MovementController>(out var move))
                move = id.GetComponentInChildren<MovementController>(true);

            if (!id.TryGetComponent<BombController>(out var bomb))
                bomb = id.GetComponentInChildren<BombController>(true);

            if (move != null)
                move.SetPlayerId(playerId);

            if (bomb != null)
                bomb.SetPlayerId(playerId);
        }
    }

    public void StartFadeOut(float fadeDuration)
    {
        StartFadeOut(fadeDuration, true);
    }

    public void StartFadeOut(float fadeDuration, bool stopOtherCoroutines)
    {
        if (StageMechaIntroController.Instance != null)
        {
            StageMechaIntroController.Instance.StartFadeOut(fadeDuration);
            return;
        }

        if (!fadeImage)
            return;

        fadeImage.gameObject.SetActive(true);
        fadeImage.transform.SetAsLastSibling();

        Color c = fadeImage.color;
        c.a = 0f;
        fadeImage.color = c;

        if (stopOtherCoroutines)
            StopAllCoroutines();
        else if (fadeOutCoroutine != null)
            StopCoroutine(fadeOutCoroutine);

        fadeOutCoroutine = StartCoroutine(FadeOutRoutine(fadeDuration));
    }

    IEnumerator FadeOutRoutine(float fadeDuration)
    {
        if (!fadeImage)
            yield break;

        float t = 0f;
        Color baseColor = fadeImage.color;

        while (t < fadeDuration)
        {
            t += Time.unscaledDeltaTime;
            float a = Mathf.Clamp01(t / fadeDuration);
            fadeImage.color = new Color(baseColor.r, baseColor.g, baseColor.b, a);
            yield return null;
        }
    }

    private void TryPlayIntroMusic()
    {
        if (!showStagePresentation || introMusic == null)
            return;

        if (GameMusicController.Instance == null)
            return;

        GameMusicController.Instance.PlaySfx(introMusic, 1f);
    }

    private static void RequestAudioDataLoad(AudioClip clip)
    {
        if (clip == null)
            return;

        if (clip.loadState == AudioDataLoadState.Unloaded)
            clip.LoadAudioData();
    }

    private static bool IsClipReady(AudioClip clip)
    {
        return clip == null ||
               clip.loadState == AudioDataLoadState.Loaded ||
               clip.loadState == AudioDataLoadState.Failed;
    }

    bool ShouldFaceUpOnIntro()
    {
        if (StageMechaIntroController.Instance != null)
            return true;

        var spawner = FindAnyObjectByType<PlayersSpawner>();
        if (spawner != null)
            return spawner.IsBossStage;

        return false;
    }
}
