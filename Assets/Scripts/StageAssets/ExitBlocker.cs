using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace StageAssets
{
    [RequireComponent(typeof(BoxCollider2D))]
    [DisallowMultipleComponent]
    [MovedFrom(true, sourceNamespace: "StageAssets", sourceClassName: "World3BambooExitBlocker")]
    public sealed class ExitBlocker : MonoBehaviour
    {
        private sealed class OpeningBubble
        {
            public GameObject gameObject;
            public SpriteRenderer renderer;
            public Sprite[] animationSprites;
            public Vector2 position;
            public Vector2 velocity;
            public float animationTimer;
            public int animationFrame;
        }

        private sealed class OpeningSandGrain
        {
            public GameObject gameObject;
            public SpriteRenderer renderer;
            public Vector2 position;
            public Vector2 velocity;
            public float age;
            public float lifetime;
            public float baseAlpha;
        }

        private static readonly Color[] OpeningSandColors =
        {
            new(0.94f, 0.76f, 0.42f, 1f),
            new(0.82f, 0.58f, 0.27f, 1f),
            new(0.69f, 0.43f, 0.19f, 1f),
            new(0.98f, 0.86f, 0.58f, 1f),
            new(0.74f, 0.52f, 0.33f, 1f)
        };

        private static Texture2D openingSandTexture;
        private static Sprite openingSandSprite;

        [Header("Opening Movement")]
        [SerializeField, Min(0f)] private float riseDistanceTiles = 3f;
        [SerializeField, Min(0.01f)] private float riseDurationSeconds = 1f;
        [SerializeField] private Vector2 openingDirection = Vector2.down;
        [SerializeField, Min(1)] private int pixelsPerUnit = 16;

        [Header("Sand Sink")]
        [Tooltip("When enabled, the blocker sinks into the sand instead of rising.")]
        [SerializeField] private bool sinkIntoGround = true;
        [SerializeField, Min(0f)] private float sinkDistanceTiles = 0.5f;
        [SerializeField, Min(0f)] private float sinkHorizontalShakeTiles = 0.125f;
        [SerializeField, Min(0f)] private float sinkHorizontalShakeCycles = 4f;

        [Header("Optional Gate Sprite Sequence")]
        [SerializeField] private SpriteRenderer gateRenderer;
        [Tooltip("Optional authored frames. When assigned, they take precedence over the legacy sprite sheet.")]
        [SerializeField] private Sprite[] gateOpeningSprites;
        [Tooltip("How long each authored gate frame remains visible while opening.")]
        [SerializeField, Min(0.01f)] private float gateFrameDurationSeconds = 0.5f;
        [SerializeField] private Texture2D gateSpriteSheet;
        [SerializeField, Min(1)] private int gatePixelsPerUnit = 16;
        [SerializeField, Min(0.01f)] private float gateOpeningSeconds = 0.5f;

        [Header("Blocking")]
        [SerializeField] private BoxCollider2D blockingCollider;
        [SerializeField] private Vector2 blockingColliderSize = Vector2.one;
        [SerializeField] private bool openFromLegacyAllCoresEvent;

        [Header("Opening Bubble Effect")]
        [SerializeField] private bool spawnBubblesWhileOpening;
        [SerializeField, Min(1)] private int openingBubbleCount = 20;
        [SerializeField, Min(0.01f)] private float openingBubbleFramesPerSecond = 10f;
        [SerializeField, Min(0f)] private float openingBubbleUpwardSpeed = 0.75f;
        [SerializeField, Min(0f)] private float openingBubbleHorizontalSpeed = 0.2f;
        [SerializeField] private string openingBubbleSortingLayerName = "Default";
        [SerializeField] private int openingBubbleSortingOrder = 50;

        [Header("Opening Sand Effect")]
        [Tooltip("Throws sand grains upward from the sand line while the blocker sinks.")]
        [SerializeField] private bool spawnSandWhileOpening;
        [SerializeField, Min(0)] private int openingSandInitialBurst = 14;
        [SerializeField, Min(0)] private int openingSandGrainCount = 60;
        [SerializeField, Min(0f)] private float openingSandUpwardSpeedMin = 2f;
        [SerializeField, Min(0f)] private float openingSandUpwardSpeedMax = 4.5f;
        [SerializeField, Min(0f)] private float openingSandHorizontalSpeed = 1.25f;
        [SerializeField, Min(0f)] private float openingSandGravity = 12f;
        [SerializeField, Min(0.05f)] private float openingSandLifetimeMin = 0.35f;
        [SerializeField, Min(0.05f)] private float openingSandLifetimeMax = 0.7f;
        [SerializeField, Range(0f, 1f)] private float openingSandLargeGrainChance = 0.3f;
        [SerializeField] private string openingSandSortingLayerName = "Default";
        [SerializeField] private int openingSandSortingOrder = 50;

        private bool openingStarted;
        private Sprite[] runtimeGateSprites;
        private SpriteRenderer blockerRenderer;
        private SpriteMask sinkMask;
        private Vector2 openingBubbleSpawnLeft;
        private Vector2 openingBubbleSpawnRight;
        private readonly List<OpeningBubble> activeOpeningBubbles = new();
        private readonly List<OpeningSandGrain> activeOpeningSandGrains = new();
        private Stage33BubbleAnimationCatalog bubbleAnimationCatalog;

        public bool IsOpeningStarted => openingStarted;
        public bool IsExitOpen => openingStarted && blockingCollider != null && !blockingCollider.enabled;

        public void BeginOpening() => OpenExit();

        private void Awake()
        {
            if (blockingCollider == null)
                blockingCollider = GetComponent<BoxCollider2D>();

            blockerRenderer = GetComponent<SpriteRenderer>();
            if (spawnBubblesWhileOpening)
                bubbleAnimationCatalog = Resources.Load<Stage33BubbleAnimationCatalog>("StageAssets/Stage33BubbleAnimations");

            blockingCollider.isTrigger = false;
            blockingCollider.size = blockingColliderSize;
            blockingCollider.enabled = true;

            if (UsesGateSpriteSequence())
                SetGateSprite(0);
        }

        private void OnEnable()
        {
            if (openFromLegacyAllCoresEvent)
                CoreMechanismsDestructible.AllCoreMechanismsDestroyed += OpenExit;
        }

        private void OnDisable()
        {
            if (openFromLegacyAllCoresEvent)
                CoreMechanismsDestructible.AllCoreMechanismsDestroyed -= OpenExit;

            ClearOpeningBubbles();
            ClearOpeningSand();
        }

        private void Update()
        {
            UpdateOpeningBubbles();
            UpdateOpeningSand();
        }

        private void OpenExit()
        {
            if (openingStarted)
                return;

            StartOpening();
        }

        private void StartOpening()
        {
            if (openingStarted)
                return;

            openingStarted = true;
            StartCoroutine(UsesGateSpriteSequence() ? GateOpeningRoutine() : OpenRoutine());
        }

        private bool UsesGateSpriteSequence()
        {
            return gateRenderer != null &&
                   (HasAuthoredGateSprites() ||
                    (gateSpriteSheet != null &&
                     gateSpriteSheet.width >= 4 &&
                     gateSpriteSheet.height > 0));
        }

        private IEnumerator GateOpeningRoutine()
        {
            int frameCount = GetGateFrameCount();
            if (frameCount == 0)
            {
                yield return OpenRoutine();
                yield break;
            }

            float frameDuration = HasAuthoredGateSprites()
                ? Mathf.Max(0.01f, gateFrameDurationSeconds)
                : Mathf.Max(0.01f, gateOpeningSeconds) / Mathf.Max(1, frameCount - 1);

            for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
            {
                SetGateSprite(frameIndex);
                if (frameIndex < frameCount - 1)
                    yield return new WaitForSeconds(frameDuration);
            }

            // The final frame is the permanently open gate; only its collider
            // changes state after the opening sequence completes.
            blockingCollider.enabled = false;
        }

        private void SetGateSprite(int frameIndex)
        {
            if (gateRenderer == null || frameIndex < 0)
                return;

            if (HasAuthoredGateSprites())
            {
                if (frameIndex < gateOpeningSprites.Length)
                    gateRenderer.sprite = gateOpeningSprites[frameIndex];
                return;
            }

            EnsureGateSprites();
            if (runtimeGateSprites != null && frameIndex < runtimeGateSprites.Length)
                gateRenderer.sprite = runtimeGateSprites[frameIndex];
        }

        private bool HasAuthoredGateSprites()
        {
            if (gateOpeningSprites == null || gateOpeningSprites.Length == 0)
                return false;

            for (int i = 0; i < gateOpeningSprites.Length; i++)
                if (gateOpeningSprites[i] == null)
                    return false;

            return true;
        }

        private int GetGateFrameCount()
        {
            if (HasAuthoredGateSprites())
                return gateOpeningSprites.Length;

            EnsureGateSprites();
            return runtimeGateSprites?.Length ?? 0;
        }

        private void EnsureGateSprites()
        {
            if (runtimeGateSprites != null || gateSpriteSheet == null)
                return;

            int frameWidth = gateSpriteSheet.width / 4;
            int frameHeight = gateSpriteSheet.height;
            if (frameWidth <= 0 || frameHeight <= 0)
                return;

            runtimeGateSprites = new Sprite[4];
            for (int i = 0; i < runtimeGateSprites.Length; i++)
            {
                runtimeGateSprites[i] = Sprite.Create(
                    gateSpriteSheet,
                    new Rect(i * frameWidth, 0f, frameWidth, frameHeight),
                    new Vector2(0.5f, 0.5f),
                    Mathf.Max(1, gatePixelsPerUnit));
                runtimeGateSprites[i].name = $"{gateSpriteSheet.name}_{i}";
            }
        }

        private IEnumerator OpenRoutine()
        {
            Vector3 startPosition = transform.position;
            Vector2 direction = openingDirection.sqrMagnitude > 0.0001f
                ? openingDirection.normalized
                : Vector2.down;
            float distance = sinkIntoGround
                ? GetSinkDistanceToFullyHide(direction)
                : riseDistanceTiles;
            Vector3 endPosition = startPosition + (Vector3)direction * distance;
            float duration = Mathf.Max(0.01f, riseDurationSeconds);
            float elapsed = 0f;
            int spawnedBubbleCount = 0;
            int spawnedSandCount = 0;
            CaptureOpeningBubbleSpawnArea();

            if (sinkIntoGround)
                CreateSinkMask();

            SpawnOpeningBubble();
            spawnedBubbleCount++;
            for (int i = 0; i < openingSandInitialBurst; i++)
                SpawnOpeningSandGrain();

            while (elapsed < duration)
            {
                float deltaTime = Time.deltaTime;
                elapsed += deltaTime;
                float progress = Mathf.Clamp01(elapsed / duration);
                int targetBubbleCount = Mathf.FloorToInt(progress * openingBubbleCount);
                while (spawnedBubbleCount < targetBubbleCount)
                {
                    SpawnOpeningBubble();
                    spawnedBubbleCount++;
                }

                int targetSandCount = Mathf.FloorToInt(progress * openingSandGrainCount);
                while (spawnedSandCount < targetSandCount)
                {
                    SpawnOpeningSandGrain();
                    spawnedSandCount++;
                }

                Vector3 position = Vector3.Lerp(startPosition, endPosition, progress);
                if (sinkIntoGround)
                    position.x += GetSinkHorizontalShake(progress);

                transform.position = SnapPixelPerfect(position);

                yield return null;
            }

            transform.position = SnapPixelPerfect(endPosition);
            if (sinkIntoGround && blockerRenderer != null)
                blockerRenderer.enabled = false;

            if (sinkMask != null)
                sinkMask.gameObject.SetActive(false);

            blockingCollider.enabled = false;
        }

        private void SpawnOpeningBubble()
        {
            if (!spawnBubblesWhileOpening || bubbleAnimationCatalog == null)
                return;

            Sprite[] sprites = GetRandomBubbleAnimation();
            if (sprites == null || sprites.Length == 0 || sprites[0] == null)
                return;

            Vector2 position = new(
                Random.Range(openingBubbleSpawnLeft.x, openingBubbleSpawnRight.x),
                openingBubbleSpawnLeft.y);
            GameObject bubbleObject = new("Ship Opening Bubble");
            bubbleObject.transform.position = SnapPixelPerfect(position);
            bubbleObject.transform.localScale = Vector3.one;

            SpriteRenderer renderer = bubbleObject.AddComponent<SpriteRenderer>();
            renderer.sprite = sprites[0];
            renderer.sortingLayerName = openingBubbleSortingLayerName;
            renderer.sortingOrder = openingBubbleSortingOrder;

            activeOpeningBubbles.Add(new OpeningBubble
            {
                gameObject = bubbleObject,
                renderer = renderer,
                animationSprites = sprites,
                position = position,
                velocity = new Vector2(
                    Random.Range(-openingBubbleHorizontalSpeed, openingBubbleHorizontalSpeed),
                    openingBubbleUpwardSpeed)
            });
        }

        private void CaptureOpeningBubbleSpawnArea()
        {
            if (blockerRenderer == null)
            {
                openingBubbleSpawnLeft = transform.position;
                openingBubbleSpawnRight = transform.position;
                return;
            }

            // Captured before the blocker moves: the bottom edge is the stationary
            // sand line where the sink mask hides the sprite.
            Bounds bounds = blockerRenderer.bounds;
            openingBubbleSpawnLeft = new Vector2(bounds.min.x, bounds.min.y);
            openingBubbleSpawnRight = new Vector2(bounds.max.x, bounds.min.y);
        }

        private Sprite[] GetRandomBubbleAnimation()
        {
            Stage33BubbleAnimation[] animations = bubbleAnimationCatalog.animations;
            int validAnimationCount = 0;
            for (int i = 0; animations != null && i < animations.Length; i++)
            {
                if (animations[i]?.sprites?.Length > 0 && animations[i].sprites[0] != null)
                    validAnimationCount++;
            }

            if (validAnimationCount == 0)
                return null;

            int selection = Random.Range(0, validAnimationCount);
            for (int i = 0; i < animations.Length; i++)
            {
                Sprite[] sprites = animations[i]?.sprites;
                if (sprites == null || sprites.Length == 0 || sprites[0] == null)
                    continue;

                if (selection-- == 0)
                    return sprites;
            }

            return null;
        }

        private void UpdateOpeningBubbles()
        {
            float deltaTime = Time.unscaledDeltaTime;
            for (int i = activeOpeningBubbles.Count - 1; i >= 0; i--)
            {
                OpeningBubble bubble = activeOpeningBubbles[i];
                if (bubble.gameObject == null)
                {
                    activeOpeningBubbles.RemoveAt(i);
                    continue;
                }

                bubble.position += bubble.velocity * deltaTime;
                bubble.gameObject.transform.position = SnapPixelPerfect(bubble.position);

                if (!AdvanceOpeningBubbleAnimation(bubble, deltaTime))
                    continue;

                Destroy(bubble.gameObject);
                activeOpeningBubbles.RemoveAt(i);
            }
        }

        private bool AdvanceOpeningBubbleAnimation(OpeningBubble bubble, float deltaTime)
        {
            bubble.animationTimer += deltaTime;
            float frameDuration = 1f / Mathf.Max(0.01f, openingBubbleFramesPerSecond);
            while (bubble.animationTimer >= frameDuration)
            {
                bubble.animationTimer -= frameDuration;
                bubble.animationFrame++;
                if (bubble.animationFrame >= bubble.animationSprites.Length)
                {
                    SetOpeningBubbleOpacity(bubble, 0f);
                    return true;
                }

                bubble.renderer.sprite = bubble.animationSprites[bubble.animationFrame];
                int fadeStartFrame = bubble.animationSprites.Length / 2;
                float fadeProgress = Mathf.Clamp01(
                    (bubble.animationFrame - fadeStartFrame) /
                    (float)(bubble.animationSprites.Length - fadeStartFrame));
                SetOpeningBubbleOpacity(bubble, 1f - fadeProgress);
            }

            return false;
        }

        private static void SetOpeningBubbleOpacity(OpeningBubble bubble, float opacity)
        {
            Color color = bubble.renderer.color;
            color.a = opacity;
            bubble.renderer.color = color;
        }

        private void ClearOpeningBubbles()
        {
            for (int i = 0; i < activeOpeningBubbles.Count; i++)
            {
                if (activeOpeningBubbles[i].gameObject != null)
                    Destroy(activeOpeningBubbles[i].gameObject);
            }

            activeOpeningBubbles.Clear();
        }

        private void SpawnOpeningSandGrain()
        {
            // Presentation is server-owned online: clients receive the grains
            // through the co-op renderer stream instead of simulating them.
            if (!spawnSandWhileOpening || !Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
                return;

            Sprite sprite = GetOpeningSandSprite();
            if (sprite == null)
                return;

            Vector2 position = new(
                Random.Range(openingBubbleSpawnLeft.x, openingBubbleSpawnRight.x),
                openingBubbleSpawnLeft.y);
            GameObject grainObject = new("Sink Opening Sand");
            grainObject.transform.position = SnapPixelPerfect(position);
            float size = Random.value < openingSandLargeGrainChance ? 2f : 1f;
            grainObject.transform.localScale = new Vector3(size, size, 1f);

            SpriteRenderer renderer = grainObject.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = OpeningSandColors[Random.Range(0, OpeningSandColors.Length)];
            renderer.sortingLayerName = openingSandSortingLayerName;
            renderer.sortingOrder = openingSandSortingOrder;
            Assets.Scripts.Netcode.BombermanNetworkManager.CoopTrackRenderer(renderer);

            // Grains near the edges lean outward so the spray opens like a fan.
            float span = openingBubbleSpawnRight.x - openingBubbleSpawnLeft.x;
            float edgeBias = span > 0.0001f
                ? ((position.x - openingBubbleSpawnLeft.x) / span) * 2f - 1f
                : 0f;
            float horizontal = Mathf.Clamp(
                edgeBias * openingSandHorizontalSpeed * 0.6f +
                Random.Range(-openingSandHorizontalSpeed, openingSandHorizontalSpeed) * 0.6f,
                -openingSandHorizontalSpeed,
                openingSandHorizontalSpeed);

            activeOpeningSandGrains.Add(new OpeningSandGrain
            {
                gameObject = grainObject,
                renderer = renderer,
                position = position,
                velocity = new Vector2(
                    horizontal,
                    Random.Range(
                        Mathf.Min(openingSandUpwardSpeedMin, openingSandUpwardSpeedMax),
                        Mathf.Max(openingSandUpwardSpeedMin, openingSandUpwardSpeedMax))),
                lifetime = Random.Range(
                    Mathf.Min(openingSandLifetimeMin, openingSandLifetimeMax),
                    Mathf.Max(openingSandLifetimeMin, openingSandLifetimeMax)),
                baseAlpha = renderer.color.a
            });
        }

        private Sprite GetOpeningSandSprite()
        {
            if (openingSandSprite != null)
                return openingSandSprite;

            openingSandTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "ExitBlockerSandGrain",
                hideFlags = HideFlags.DontSave
            };
            openingSandTexture.SetPixel(0, 0, Color.white);
            // Keep the pixel readable: online clients rebuild this runtime
            // sprite from its pixels through the co-op sprite definition.
            openingSandTexture.Apply(false, false);
            openingSandSprite = Sprite.Create(
                openingSandTexture,
                new Rect(0f, 0f, 1f, 1f),
                new Vector2(0.5f, 0.5f),
                Mathf.Max(1, pixelsPerUnit));
            openingSandSprite.name = "ExitBlockerSandGrain";
            openingSandSprite.hideFlags = HideFlags.DontSave;
            return openingSandSprite;
        }

        private void UpdateOpeningSand()
        {
            float deltaTime = Time.unscaledDeltaTime;
            for (int i = activeOpeningSandGrains.Count - 1; i >= 0; i--)
            {
                OpeningSandGrain grain = activeOpeningSandGrains[i];
                if (grain.gameObject == null)
                {
                    activeOpeningSandGrains.RemoveAt(i);
                    continue;
                }

                grain.age += deltaTime;
                if (grain.age >= grain.lifetime)
                {
                    Destroy(grain.gameObject);
                    activeOpeningSandGrains.RemoveAt(i);
                    continue;
                }

                grain.velocity.y -= openingSandGravity * deltaTime;
                grain.position += grain.velocity * deltaTime;
                grain.gameObject.transform.position = SnapPixelPerfect(grain.position);

                float progress = grain.age / grain.lifetime;
                float fade = progress < 0.6f ? 1f : 1f - (progress - 0.6f) / 0.4f;
                Color color = grain.renderer.color;
                color.a = grain.baseAlpha * Mathf.Clamp01(fade);
                grain.renderer.color = color;
            }
        }

        private void ClearOpeningSand()
        {
            for (int i = 0; i < activeOpeningSandGrains.Count; i++)
            {
                if (activeOpeningSandGrains[i].gameObject != null)
                    Destroy(activeOpeningSandGrains[i].gameObject);
            }

            activeOpeningSandGrains.Clear();
        }

        private void CreateSinkMask()
        {
            if (blockerRenderer == null || blockerRenderer.sprite == null)
                return;

            blockerRenderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;

            GameObject maskObject = new("Sand Sink Mask")
            {
                hideFlags = HideFlags.DontSave
            };
            // The mask is deliberately not parented to the ship. It represents
            // the stationary sand line: the ship moves down through it.
            maskObject.transform.SetPositionAndRotation(
                blockerRenderer.transform.position,
                blockerRenderer.transform.rotation);
            maskObject.transform.localScale = blockerRenderer.transform.lossyScale;

            sinkMask = maskObject.AddComponent<SpriteMask>();
            sinkMask.sprite = blockerRenderer.sprite;
            sinkMask.alphaCutoff = 0.01f;
            sinkMask.backSortingLayerID = blockerRenderer.sortingLayerID;
            sinkMask.frontSortingLayerID = blockerRenderer.sortingLayerID;
            sinkMask.backSortingOrder = blockerRenderer.sortingOrder;
            sinkMask.frontSortingOrder = blockerRenderer.sortingOrder;
        }

        private float GetSinkDistanceToFullyHide(Vector2 direction)
        {
            if (blockerRenderer == null || blockerRenderer.sprite == null)
                return sinkDistanceTiles;

            // Move at least one sprite height along the vertical axis so every
            // pixel crosses the stationary sand mask before the collider opens.
            float verticalTravel = blockerRenderer.bounds.size.y /
                Mathf.Max(0.001f, Mathf.Abs(direction.y));
            return Mathf.Max(sinkDistanceTiles, verticalTravel);
        }

        private float GetSinkHorizontalShake(float progress)
        {
            // The envelope keeps the ship aligned with its blocker at the start
            // and end, while the middle of the sink has a brief side-to-side wobble.
            float envelope = Mathf.Sin(Mathf.PI * progress);
            float phase = progress * sinkHorizontalShakeCycles * Mathf.PI * 2f;
            return Mathf.Sin(phase) * sinkHorizontalShakeTiles * envelope;
        }

        private Vector3 SnapPixelPerfect(Vector3 position)
        {
            float ppu = Mathf.Max(1, pixelsPerUnit);
            position.x = Mathf.Round(position.x * ppu) / ppu;
            position.y = Mathf.Round(position.y * ppu) / ppu;
            return position;
        }
    }
}
