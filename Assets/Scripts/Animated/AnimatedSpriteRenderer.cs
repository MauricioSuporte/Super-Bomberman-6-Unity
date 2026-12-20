using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class AnimatedSpriteRenderer : MonoBehaviour
{
    SpriteRenderer spriteRenderer;
    Image uiImage;
    RectTransform uiRect;

    [Header("Sprites")]
    public Sprite idleSprite;
    public Sprite[] animationSprite;

    [Header("Flip")]
    public bool allowFlipX = false;

    [Header("Timing")]
    public float animationTime = 0.25f;
    public bool useSequenceDuration = false;
    public float sequenceDuration = 0.5f;
    public float[] frameDurations;

    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField] private bool respectGamePause = true;

    [Header("Loop / Idle")]
    public bool loop = true;
    [Min(0)] public int loopStartFrame;
    [Min(0f)] public float loopRestartDelay;
    public bool idle = true;

    [Header("Frame Offsets")]
    public Vector2[] frameOffsets;

    [Header("Ping Pong")]
    public bool pingPong = false;

    [Header("Safety")]
    public bool disableOffsetsIfThisObjectHasRigidbody2D = true;

    [Header("Safety (Standalone Objects)")]
    [SerializeField] private bool disableOffsetsIfStandaloneRoot = true;

    public bool UseUnscaledTime => useUnscaledTime;
    public bool RespectGamePause => respectGamePause;
    public float DebugFrameTimer => frameTimer;

    int animationFrame;
    int direction = 1;

    Transform visualTransform;
    Vector3 initialVisualLocalPosition;
    bool canMoveVisualLocal;
    bool frozen;

    Vector3 runtimeBaseOffset;
    public Vector3 RuntimeBaseLocalOffset => runtimeBaseOffset;
    // Excludes animation-frame bobbing while retaining the configured seat/base.
    public Vector3 RestingLocalPosition
    {
        get
        {
            EnsureTargets();
            Vector3 value = (hasExternalBase ? externalBaseLocalPos : initialVisualLocalPosition) +
                (hasExternalBase && externalBaseOverridesRuntimeOffset ? Vector3.zero : runtimeBaseOffset);
            if (runtimeLockX && !(hasExternalBase && externalBaseOverridesRuntimeOffset)) value.x = runtimeLockedLocalX;
            return value;
        }
    }

    bool runtimeLockX;
    float runtimeLockedLocalX;

    bool hasExternalBase;
    Vector3 externalBaseLocalPos;

    bool savedRuntimeLockX;
    float savedRuntimeLockedLocalX;
    bool hasSavedRuntimeLockXState;

    float frameTimer;
    float loopRestartTimer;
    bool manualAnimationUpdate;
    public bool ManualAnimationUpdate => manualAnimationUpdate;

    // Playback state is visual only; remote peers never run animation owners or gameplay.
    public struct PlaybackState
    {
        public int frame, direction;
        public float timer, restartTimer, speed;
        public bool idle, frozen;
    }

    public PlaybackState CapturePlayback() => new()
    {
        frame = animationFrame, direction = direction, timer = frameTimer,
        restartTimer = loopRestartTimer, idle = idle,
        frozen = frozen || (respectGamePause && GamePauseController.IsPaused),
        speed = useUnscaledTime ? 1f : Time.timeScale
    };

    public Vector2 CurrentSpriteOffset => frameOffsets != null && frameOffsets.Length > 0
        ? frameOffsets[Mathf.Clamp(animationFrame, 0, frameOffsets.Length - 1)] : Vector2.zero;

    public Vector3 FrameOffsetToWorld(Vector2 offset)
    {
        if (!canMoveVisualLocal || frozen || visualTransform == null) return Vector3.zero;
        if (spriteRenderer != null && spriteRenderer.flipX) offset.x = -offset.x;
        if (runtimeLockX) offset.x = 0;
        return visualTransform.parent != null ? visualTransform.parent.TransformVector(offset) : (Vector3)offset;
    }

    public void PresentPlayback(PlaybackState state, float elapsed, bool applyOffsets = true)
    {
        CurrentFrame = state.frame;
        direction = state.direction;
        frameTimer = state.timer;
        loopRestartTimer = state.restartTimer;
        idle = state.idle;
        frozen = state.frozen;
        bool offsets = canMoveVisualLocal;
        if (!applyOffsets) canMoveVisualLocal = false;
        ApplyFrame();
        if (!frozen && !(respectGamePause && GamePauseController.IsPaused))
            AdvanceAnimation(elapsed * state.speed, elapsed * state.speed);
        canMoveVisualLocal = offsets;
    }

    public int CurrentFrame
    {
        get => animationFrame;
        set
        {
            animationFrame = value;
            if (animationSprite != null && animationSprite.Length > 0)
            {
                if (animationFrame < 0) animationFrame = 0;
                if (animationFrame >= animationSprite.Length) animationFrame = animationSprite.Length - 1;
            }
        }
    }

    bool imageSearched;

    SpriteRenderer ownSpriteRenderer;
    bool ownSpriteSearched;

    /// <summary>
    /// The SpriteRenderer on this same object, as TryGetComponent returns it, looked up once.
    /// Movement toggles it every frame while walking.
    /// </summary>
    public bool TryGetOwnSpriteRenderer(out SpriteRenderer renderer)
    {
        if (!ownSpriteSearched)
        {
            TryGetComponent(out ownSpriteRenderer);
            ownSpriteSearched = true;
        }

        renderer = ownSpriteRenderer;
        return renderer != null;
    }

    void EnsureTargets()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        // Sprite-based visuals have no Image; asking again on every frame change is pure overhead.
        if (uiImage == null && !(imageSearched && spriteRenderer != null))
        {
            uiImage = GetComponent<Image>();
            imageSearched = true;
        }

        if (spriteRenderer == null && uiImage == null)
            uiImage = GetComponentInChildren<Image>(true);

        if (spriteRenderer == null && uiImage == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);

        if (uiImage != null && uiRect == null)
            uiRect = uiImage.rectTransform;

        if (visualTransform == null)
        {
            if (spriteRenderer != null) visualTransform = spriteRenderer.transform;
            else if (uiImage != null) visualTransform = uiImage.transform;
            else visualTransform = transform;
        }
    }

    void Awake()
    {
        EnsureTargets();

        initialVisualLocalPosition = visualTransform != null ? visualTransform.localPosition : Vector3.zero;

        bool hasRbHere = disableOffsetsIfThisObjectHasRigidbody2D && GetComponent<Rigidbody2D>() != null;

        bool isStandaloneRoot =
            disableOffsetsIfStandaloneRoot &&
            transform.parent == null &&
            visualTransform == transform;

        canMoveVisualLocal = visualTransform != null && !hasRbHere && !isStandaloneRoot;
    }

    void OnEnable()
    {
        imageSearched = false;
        EnsureTargets();

        if (spriteRenderer != null) spriteRenderer.enabled = true;
        if (uiImage != null) uiImage.enabled = true;

        direction = 1;
        frameTimer = 0f;
        loopRestartTimer = 0f;
        animationFrame = 0;

        SetupTiming();
        ApplyFrame();
        Assets.Scripts.Netcode.BombermanNetworkManager.CoopTrackAnimation(this);
    }

    void OnDisable()
    {
        ResetOffset();

        EnsureTargets();

        if (spriteRenderer != null) spriteRenderer.enabled = false;
        if (uiImage != null) uiImage.enabled = false;
    }

    void Update()
    {
        using var frameTiming = GameplayPerformanceCapture.Measure(GameplayPerformancePhase.SpriteAnimation);
        using var performanceSample = BattleModePerformanceMarkers.AnimatedSpriteUpdate.Auto();

        if (!isActiveAndEnabled)
            return;

        if (frozen)
            return;

        if (respectGamePause && GamePauseController.IsPaused)
            return;

        if (manualAnimationUpdate)
            return;

        AdvanceAnimation(Time.unscaledDeltaTime, Time.deltaTime);
    }

    public void SetManualAnimationUpdate(bool value)
    {
        if (manualAnimationUpdate == value)
            return;

        manualAnimationUpdate = value;
        frameTimer = 0f;
    }

    public void AdvanceAnimation(float unscaledDeltaTime, float scaledDeltaTime)
    {
        if (idle)
        {
            ApplyFrame();
            return;
        }

        if (animationSprite == null || animationSprite.Length == 0)
            return;

        SetupTiming();

        float dt = useUnscaledTime ? unscaledDeltaTime : scaledDeltaTime;
        if (dt <= 0f)
            return;

        if (loopRestartTimer > 0f)
        {
            loopRestartTimer -= dt;
            if (loopRestartTimer > 0f)
                return;

            animationFrame = Mathf.Clamp(loopStartFrame, 0, animationSprite.Length - 1);
            ApplyFrame();
            return;
        }

        frameTimer += dt;

        float step = GetCurrentFrameDuration();

        while (frameTimer >= step)
        {
            frameTimer -= step;
            NextFrameInternal();
            step = GetCurrentFrameDuration();
        }
    }

    public float RemainingCurrentFrameSeconds => Mathf.Max(0, GetCurrentFrameDuration() - frameTimer);

    float GetCurrentFrameDuration() => FrameDurationAt(animationFrame);

    public float FrameDurationAt(int frame)
    {
        if (frameDurations != null &&
            frameDurations.Length == animationSprite?.Length &&
            frame >= 0 &&
            frame < frameDurations.Length)
        {
            return Mathf.Max(0.0001f, frameDurations[frame]);
        }

        return Mathf.Max(0.0001f, animationTime);
    }

    void SetupTiming()
    {
        if (animationSprite == null || animationSprite.Length == 0) return;
        if (!useSequenceDuration) return;
        if (frameDurations != null && frameDurations.Length == animationSprite.Length) return;

        sequenceDuration = Mathf.Max(sequenceDuration, 0.0001f);

        int framesInCycle;
        if (pingPong && animationSprite.Length > 1)
            framesInCycle = animationSprite.Length * 2 - 2;
        else
            framesInCycle = animationSprite.Length;

        animationTime = sequenceDuration / Mathf.Max(1, framesInCycle);
        animationTime = Mathf.Max(animationTime, 0.0001f);
    }

    /// <summary>
    /// Takes the visual's current local position as the base frame offsets are added to.
    /// The base is captured once in Awake, so an instance moved while inactive (a pooled
    /// one) would otherwise jump back to where it first played when enabled or disabled.
    /// </summary>
    public void RebaseVisualPosition()
    {
        EnsureTargets();
        if (visualTransform != null)
            initialVisualLocalPosition = visualTransform.localPosition;
    }

    public void RefreshFrame() => ApplyFrame();

    public void RestartAnimation()
    {
        direction = 1;
        frameTimer = 0f;
        loopRestartTimer = 0f;
        CurrentFrame = 0;
        ApplyFrame();
    }

    public void SetFrozen(bool value)
    {
        frozen = value;

        if (frozen)
        {
            ApplyFrame();
            ResetOffset();
        }
    }

    public void SetExternalBaseLocalPosition(Vector3 baseLocalPos)
    {
        hasExternalBase = true;
        externalBaseOverridesRuntimeOffset = false;
        externalBaseLocalPos = baseLocalPos;
        ApplyFrame();
    }

    void NextFrameInternal()
    {
        if (idle)
        {
            ApplyFrame();
            return;
        }

        if (animationSprite == null || animationSprite.Length == 0)
            return;

        if (!pingPong)
        {
            animationFrame++;

            if (loop && animationFrame >= animationSprite.Length)
            {
                animationFrame = animationSprite.Length - 1;
                loopRestartTimer = Mathf.Max(0f, loopRestartDelay);

                if (loopRestartTimer <= 0f)
                    animationFrame = Mathf.Clamp(loopStartFrame, 0, animationSprite.Length - 1);
            }
            else if (!loop && animationFrame >= animationSprite.Length) animationFrame = animationSprite.Length - 1;
        }
        else
        {
            animationFrame += direction;

            if (animationFrame >= animationSprite.Length)
            {
                if (animationSprite.Length == 1) animationFrame = 0;
                else
                {
                    animationFrame = animationSprite.Length - 2;
                    direction = -1;
                }
            }
            else if (animationFrame < 0)
            {
                if (animationSprite.Length == 1) animationFrame = 0;
                else
                {
                    animationFrame = 1;
                    direction = 1;
                }
            }
        }

        ApplyFrame();
    }

    // ApplyFrame has already resolved the targets for this update.
    void SetSprite(Sprite s)
    {
        if (spriteRenderer != null)
        {
            if (!ReferenceEquals(spriteRenderer.sprite, s))
                spriteRenderer.sprite = s;
            return;
        }

        if (uiImage != null)
            uiImage.sprite = s;
    }

    void ApplyFrame()
    {
        EnsureTargets();
        if (spriteRenderer == null && uiImage == null) return;

        int frameToUse = animationFrame;

        if (idle)
        {
            SetSprite(idleSprite);
        }
        else
        {
            if (animationSprite == null || animationSprite.Length == 0) return;
            if (animationFrame < 0 || animationFrame >= animationSprite.Length) return;

            SetSprite(animationSprite[animationFrame]);
        }

        ApplyOffset(frameToUse);
    }

    void ApplyOffset(int frame)
    {
        if (!canMoveVisualLocal || visualTransform == null) return;

        Vector3 basePos = hasExternalBase ? externalBaseLocalPos : initialVisualLocalPosition;
        Vector3 pos = basePos + (hasExternalBase && externalBaseOverridesRuntimeOffset ? Vector3.zero : runtimeBaseOffset);

        if (frameOffsets != null && frameOffsets.Length > 0)
        {
            int idx = Mathf.Clamp(frame, 0, frameOffsets.Length - 1);
            Vector2 offset = frameOffsets[idx];

            if (spriteRenderer != null && spriteRenderer.flipX)
                offset.x = -offset.x;

            pos += (Vector3)offset;
        }

        if (runtimeLockX && !(hasExternalBase && externalBaseOverridesRuntimeOffset))
            pos.x = runtimeLockedLocalX;

        if (!visualTransform.localPosition.Equals(pos))
            visualTransform.localPosition = pos;
    }

    void ResetOffset()
    {
        if (visualTransform == null) return;
        if (!canMoveVisualLocal) return;

        Vector3 basePos = hasExternalBase ? externalBaseLocalPos : initialVisualLocalPosition;
        Vector3 pos = basePos + (hasExternalBase && externalBaseOverridesRuntimeOffset ? Vector3.zero : runtimeBaseOffset);

        if (runtimeLockX && !(hasExternalBase && externalBaseOverridesRuntimeOffset))
            pos.x = runtimeLockedLocalX;

        if (!visualTransform.localPosition.Equals(pos))
            visualTransform.localPosition = pos;
    }

    public void SetRuntimeBaseLocalY(float desiredLocalY)
    {
        EnsureTargets();
        if (visualTransform == null) return;

        runtimeBaseOffset = new Vector3(runtimeBaseOffset.x, desiredLocalY - initialVisualLocalPosition.y, 0f);
        ApplyFrame();
    }

    public void SetRuntimeBaseLocalX(float desiredLocalX)
    {
        EnsureTargets();
        if (visualTransform == null) return;

        runtimeLockX = true;
        runtimeLockedLocalX = desiredLocalX;
        ApplyFrame();
    }

    public void ClearRuntimeBaseLocalX()
    {
        runtimeLockX = false;
        hasSavedRuntimeLockXState = false;
        ApplyFrame();
    }

    public void ClearRuntimeBaseOffset()
    {
        runtimeBaseOffset = Vector3.zero;
        runtimeLockX = false;
        hasSavedRuntimeLockXState = false;
        ApplyFrame();
    }

    /// <summary>Applies an additive local offset while preserving any externally assigned base position.</summary>
    public void SetRuntimeBaseLocalOffset(Vector3 localOffset)
    {
        runtimeBaseOffset = localOffset;
        ApplyFrame();
    }

    public IEnumerator PlayCycles(int cycles)
    {
        EnsureTargets();

        if (animationSprite == null || animationSprite.Length == 0 || cycles <= 0)
            yield break;

        if (!gameObject.activeInHierarchy)
            yield break;

        bool prevIdle = idle;
        bool prevLoop = loop;

        idle = false;
        loop = false;

        direction = 1;
        CurrentFrame = 0;

        SetupTiming();

        for (int c = 0; c < cycles; c++)
        {
            if (!pingPong || animationSprite.Length <= 1)
            {
                for (int i = 0; i < animationSprite.Length; i++)
                {
                    CurrentFrame = i;
                    RefreshFrame();
                    yield return new WaitForSecondsRealtime(GetCurrentFrameDuration());
                }
            }
            else
            {
                int frame = 0;
                int dir = 1;

                int framesInCycle = animationSprite.Length * 2 - 2;

                for (int i = 0; i < framesInCycle; i++)
                {
                    CurrentFrame = frame;
                    RefreshFrame();
                    yield return new WaitForSecondsRealtime(GetCurrentFrameDuration());

                    frame += dir;

                    if (frame >= animationSprite.Length)
                    {
                        frame = animationSprite.Length - 2;
                        dir = -1;
                    }
                    else if (frame < 0)
                    {
                        frame = 1;
                        dir = 1;
                    }
                }
            }
        }

        idle = prevIdle;
        loop = prevLoop;

        CurrentFrame = 0;
        RefreshFrame();

        frameTimer = 0f;
    }

    bool externalBaseOverridesRuntimeOffset;

    public void SetExternalBaseOffsetFromInitial(Vector3 offsetFromInitial, bool overrideRuntimeOffset = false)
    {
        EnsureTargets();

        hasExternalBase = true;
        externalBaseOverridesRuntimeOffset = overrideRuntimeOffset;
        externalBaseLocalPos = initialVisualLocalPosition + offsetFromInitial;

        if (runtimeLockX)
        {
            if (!hasSavedRuntimeLockXState)
            {
                savedRuntimeLockX = runtimeLockX;
                savedRuntimeLockedLocalX = runtimeLockedLocalX;
                hasSavedRuntimeLockXState = true;
            }

            runtimeLockX = false;
        }

        ApplyFrame();
    }

    public void ClearExternalBase()
    {
        hasExternalBase = false;
        externalBaseOverridesRuntimeOffset = false;
        externalBaseLocalPos = Vector3.zero;

        if (hasSavedRuntimeLockXState)
        {
            runtimeLockX = savedRuntimeLockX;
            runtimeLockedLocalX = savedRuntimeLockedLocalX;
            hasSavedRuntimeLockXState = false;
        }

        ApplyFrame();
    }
}
