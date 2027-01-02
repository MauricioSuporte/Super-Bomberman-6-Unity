using System.Collections;
using UnityEngine;

public abstract class EndStage : MonoBehaviour
{
    [Header("SFX")]
    public AudioClip enterSfx;

    [Header("Music")]
    public AudioClip endStageMusic;

    [Header("End Stage - Random Good SFX (Resources/Sounds)")]
    [SerializeField] private bool playRandomGoodSfx = true;

    [Header("End Stage - Nightmare Bomber Override")]
    [SerializeField] private bool playSkullForNightmareBomber = true;
    [SerializeField] private float skullVolume = 1f;

    [Header("Unlock Mode")]
    [SerializeField] private bool manualUnlockOnly = false;

    protected bool isActivated;
    protected bool isUnlocked;

    protected GameManager gameManager;

    protected virtual void Start()
    {
        EndStageVoiceSfx.ResetPlaybackState();

        gameManager = FrameObjectCache<GameManager>.Any();

        if (!manualUnlockOnly && gameManager != null)
        {
            gameManager.OnAllEnemiesDefeated += HandleAllEnemiesDefeated;
            StartCoroutine(InitialEnemyCheckNextFrame());
        }

        OnStartSetup();
    }

    protected virtual void OnDestroy()
    {
        if (gameManager != null)
            gameManager.OnAllEnemiesDefeated -= HandleAllEnemiesDefeated;
    }

    IEnumerator InitialEnemyCheckNextFrame()
    {
        yield return null;

        if (gameManager != null && gameManager.AreAllEnemiesCleared())
            HandleAllEnemiesDefeated();
    }

    void HandleAllEnemiesDefeated()
    {
        if (isUnlocked)
            return;

        isUnlocked = true;
        OnUnlocked();
    }

    public void ForceUnlock()
    {
        if (isUnlocked)
            return;

        isUnlocked = true;
        OnUnlocked();
    }

    protected virtual void OnStartSetup() { }

    protected abstract void OnUnlocked();

    protected virtual bool CanTrigger(Collider2D other)
    {
        if (!isUnlocked || isActivated)
            return false;

        if (!other)
            return false;

        // Whoever travels through a teleporter or flies over it has no body for the moment.
        if (!other.enabled || !other.CompareTag("Player"))
            return false;

        if (!other.TryGetComponent<MovementController>(out var triggerMovement))
            return false;

        if (triggerMovement.isDead || triggerMovement.IsEndingStage)
            return false;

        return true;
    }

    protected virtual Vector2 GetPortalCenterWorld(Collider2D triggeredBy)
    {
        return new Vector2(
            Mathf.Round(transform.position.x),
            Mathf.Round(transform.position.y)
        );
    }

    protected virtual void OnTriggerEnter2D(Collider2D other)
    {
        if (!CanTrigger(other))
            return;

        isActivated = true;

        AudioSource audio = other.GetComponent<AudioSource>();

        bool hasNightmareBomber = SendPlayersOff(other.GetComponent<MovementController>(), GetPortalCenterWorld(other));

        // The endless mode goes on at once: no jingle, no voice, and its song never stops.
        if (EndlessRun.Active)
        {
            EndlessRun.Enter(gameManager);
            return;
        }

        EndStageVoiceSfx.TryPlayVictoryVoice(
            audio,
            hasNightmareBomber,
            playRandomGoodSfx,
            playSkullForNightmareBomber,
            skullVolume,
            "StageEnd");

        if (audio != null && enterSfx != null)
            GameAudioSettings.PlaySfx(audio, enterSfx);

        if (GameMusicController.Instance != null)
            GameMusicController.Instance.StopMusic();

        if (endStageMusic != null && GameMusicController.Instance != null)
            GameMusicController.Instance.PlayMusic(endStageMusic, 1f, false);

        if (StageIntroTransition.Instance != null)
            StageIntroTransition.Instance.StartFadeOut(3f);

        if (gameManager != null)
            gameManager.EndStage();
    }

    // Whoever stepped in stands in the middle of the portal, and nobody moves any more. True when a Nightmare Bomber is here.
    public static bool SendPlayersOff(MovementController triggerMovement, Vector2 portalCenter)
    {
        MovementController[] players = FrameObjectCache<MovementController>.Active();

        bool hasNightmareBomber = EndStageVoiceSfx.HasAnyActiveNightmareBomber(players, "StageEnd");

        for (int i = 0; i < players.Length; i++)
        {
            MovementController m = players[i];
            if (m == null) continue;
            if (!m.CompareTag("Player")) continue;
            if (!m.gameObject.activeInHierarchy) continue;
            if (m.isDead || m.IsEndingStage) continue;

            if (m.TryGetComponent<PowerGloveAbility>(out var glove) && glove != null)
                glove.DestroyHeldBombIfHolding();

            if (m.TryGetComponent<BombController>(out var bombController))
                bombController.ClearPlantedBombsOnStageEnd(false);

            bool snapThisOne = triggerMovement != null && m == triggerMovement;
            m.PlayEndStageSequence(portalCenter, snapThisOne);
        }

        return hasNightmareBomber;
    }
}
