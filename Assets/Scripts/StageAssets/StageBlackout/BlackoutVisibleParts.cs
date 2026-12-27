using System;
using UnityEngine;

/// <summary>Redraws selected sprite pixels above a world blackout, following animation and flips.</summary>
[DefaultExecutionOrder(1000)]
[DisallowMultipleComponent]
public sealed class BlackoutVisibleParts : MonoBehaviour
{
    [Serializable]
    private sealed class Part
    {
        public SpriteRenderer source;
        [Tooltip("Optional authored sprite drawn above darkness instead of copying the body. Match the source cell size, pivot and PPU for alignment.")]
        public Sprite overlaySprite = null;
        [Tooltip("Normalized sprite rectangle: (0,0) bottom-left, (1,1) top-right. Follows flips.")]
        public Rect region = new(0f, 0f, 1f, 1f);
        [Tooltip("Optional prefab palette. When assigned, its colors and tolerance replace the inline settings below.")]
        public BlackoutColorPalette palette;
        [Tooltip("These animation frames bypass the palette and reveal every opaque pixel inside the region.")]
        public Sprite[] fullyVisibleSprites = Array.Empty<Sprite>();
        [Tooltip("Empty selects every color in the region. Otherwise only these colors remain visible (up to 8).")]
        public Color[] colors = Array.Empty<Color>();
        [Range(0f, 0.25f)] public float colorTolerance = 0.01f;
        [NonSerialized] public SpriteRenderer overlay;
        [NonSerialized] public Material material;
        [NonSerialized] public Sprite lastSprite;
        [NonSerialized] public Bounds lastRoom;
        [NonSerialized] public Color[] lastColors;
        [NonSerialized] public float lastTolerance;
        [NonSerialized] public bool? barrelActive;
        public bool IsFullSprite => overlaySprite != null || source != null && source.sprite != null &&
            fullyVisibleSprites != null && Array.IndexOf(fullyVisibleSprites, source.sprite) >= 0;
        public bool CanReveal => IsFullSprite || palette == null || palette.CanReveal;
        public Color[] EffectiveColors => IsFullSprite ? Array.Empty<Color>() :
            palette != null ? palette.VisibleColors : colors;
        public float EffectiveTolerance => palette != null ? palette.ColorTolerance : colorTolerance;
    }

    [SerializeField] private Material maskMaterial;
    [SerializeField] private Part[] parts = Array.Empty<Part>();
    private readonly Vector4[] colorBuffer = new Vector4[8];

    /// <summary>Gives a mask to an enemy whose prefab has none: only these colors stay visible.</summary>
    public static void Reveal(GameObject body, Material mask, Color[] colors)
    {
        var sources = body.GetComponentsInChildren<SpriteRenderer>(true);
        var reveal = body.AddComponent<BlackoutVisibleParts>();
        reveal.maskMaterial = mask;
        reveal.parts = Array.ConvertAll(sources, source => new Part { source = source, colors = colors });
    }

    /// <summary>Adds a renderer created at runtime to this blackout mask.</summary>
    public void RegisterRuntimePart(SpriteRenderer source, BlackoutColorPalette palette)
    {
        if (source == null)
            return;

        foreach (Part part in parts)
            if (part != null && part.source == source)
                return;

        Array.Resize(ref parts, parts.Length + 1);
        parts[^1] = new Part { source = source, palette = palette };
    }

    // All masks run after the barrel animations, on the same late-update order.
    private static int frameLayer;
    private static int barrelFrame = -1;
    private static WorldBlackoutRenderer frameOverlay;
    private static Bounds frameRoom;
    private static Bounds cameraArea;
    private static bool restrictToCamera;
    private static readonly System.Collections.Generic.List<(SpriteRenderer renderer, Bounds bounds)> occluders = new();

    private void LateUpdate()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        WorldBlackoutRenderer darkness = StageBlackout.Instance != null
            ? StageBlackout.Instance.ActiveWorldOverlay : null;
        bool visible = darkness != null && darkness.IsVisible;
        if (visible && (barrelFrame != Time.frameCount || frameOverlay != darkness))
        {
            barrelFrame = Time.frameCount;
            frameOverlay = darkness;
            frameRoom = darkness.RoomWorldBounds;
            frameLayer = SortingLayer.NameToID(darkness.SortingLayerName);
            restrictToCamera = false;
            if (!Mirror.NetworkServer.active && MobileControlsAutoBootstrap.IsPortMaster &&
                darkness.gameObject.scene.name == "Stage_3-4")
            {
                Camera camera = Camera.main;
                if (camera && camera.orthographic && camera.transform.rotation == Quaternion.identity)
                {
                    // Allow for pixel snapping and camera movement after LateUpdate.
                    float height = camera.orthographicSize * 2;
                    cameraArea = new Bounds(camera.transform.position,
                        new Vector3(height * camera.aspect + 4, height + 4, camera.farClipPlane * 2));
                    restrictToCamera = true;
                }
            }
            occluders.Clear();
            foreach (var barrel in ComSceneObjects<StageAssets.BarrelPillarTrap>.Get())
                if (barrel && barrel.TryGetComponent<SpriteRenderer>(out var sprite) &&
                    sprite.enabled && !sprite.forceRenderingOff && sprite.sprite)
                    occluders.Add((sprite, sprite.bounds));
        }
        bool createdAhead = false;
        foreach (Part part in parts)
        {
            if (part == null) continue;
            SpriteRenderer source = part.source;
            if (!visible || !source || !source.enabled || source.forceRenderingOff ||
                !source.gameObject.activeInHierarchy || !source.sprite)
            {
                if (part.overlay && part.overlay.enabled) part.overlay.enabled = false;
                continue;
            }
            Bounds sourceBounds = source.bounds;
            bool show = part.region.width > 0f && part.region.height > 0f &&
                sourceBounds.Intersects(frameRoom) &&
                (!restrictToCamera || part.overlaySprite || sourceBounds.Intersects(cameraArea)) &&
                part.CanReveal;
            if (!show || maskMaterial == null)
            {
                if (part.overlay && part.overlay.enabled) part.overlay.enabled = false;
                // PortMaster: creating the copy took ~5 ms the frame an enemy walked into view.
                // Create, disabled, those in the room ahead of time, one a frame.
                if (restrictToCamera && !createdAhead && part.overlay == null && maskMaterial != null &&
                    part.region.width > 0f && part.region.height > 0f && sourceBounds.Intersects(frameRoom))
                {
                    CreateOverlay(part, source);
                    part.overlay.enabled = false;
                    createdAhead = true;
                }
                continue;
            }
            if (restrictToCamera) darkness.CheckCoveredSprite(source, sourceBounds);
            if (part.overlay == null)
                CreateOverlay(part, source);
            SpriteRenderer overlay = part.overlay;
            if (!overlay.enabled) overlay.enabled = true;
            Transform from = source.transform;
            Transform to = overlay.transform;
            from.GetPositionAndRotation(out var position, out var rotation);
            to.SetPositionAndRotation(position, rotation);
            Vector3 scale = from.lossyScale;
            if (!to.localScale.Equals(scale)) to.localScale = scale;
            Sprite spriteToShow = part.overlaySprite != null ? part.overlaySprite : source.sprite;
            if (overlay.sprite != spriteToShow) overlay.sprite = spriteToShow;
            if (overlay.flipX != source.flipX) overlay.flipX = source.flipX;
            if (overlay.flipY != source.flipY) overlay.flipY = source.flipY;
            if (!overlay.color.Equals(source.color)) overlay.color = source.color;
            if (overlay.sortingLayerID != frameLayer) overlay.sortingLayerID = frameLayer;
            int order = Mathf.Clamp(darkness.SortingOrder + 1 + Mathf.Max(0, source.sortingOrder), -32768, 32767);
            if (overlay.sortingOrder != order) overlay.sortingOrder = order;
            if (overlay.maskInteraction != source.maskInteraction) overlay.maskInteraction = source.maskInteraction;

            if (part.lastSprite != spriteToShow || !part.lastRoom.Equals(frameRoom) || !Application.isPlaying)
            {
                part.lastSprite = spriteToShow;
                part.lastRoom = frameRoom;
                Bounds bounds = part.lastSprite.bounds;
                part.material.SetVector("_SpriteBounds", new Vector4(bounds.min.x, bounds.min.y, bounds.size.x, bounds.size.y));
                Rect region = part.region;
                part.material.SetVector("_VisibleRegion", new Vector4(region.xMin, region.yMin, region.xMax, region.yMax));
                part.material.SetVector("_RoomBounds", new Vector4(frameRoom.min.x, frameRoom.min.y, frameRoom.max.x, frameRoom.max.y));
            }
            Color[] selectedColors = part.EffectiveColors;
            // These palettes are authored on the prefab. Full-frame overrides
            // switch the array reference when animation changes.
            if (selectedColors != part.lastColors || part.lastTolerance != part.EffectiveTolerance || !restrictToCamera)
            {
                int colorCount = Mathf.Min(selectedColors != null ? selectedColors.Length : 0, colorBuffer.Length);
                for (int i = 0; i < colorCount; i++)
                    colorBuffer[i] = QualitySettings.activeColorSpace == ColorSpace.Linear ? selectedColors[i].linear : selectedColors[i];
                part.material.SetInteger("_VisibleColorCount", colorCount);
                part.material.SetVectorArray("_VisibleColors", colorBuffer);
                part.material.SetFloat("_ColorTolerance", part.EffectiveTolerance);
                part.lastColors = selectedColors;
                part.lastTolerance = part.EffectiveTolerance;
            }
            var occluder = ApplyBarrelOcclusion(part, source, sourceBounds);
            if (!Mirror.NetworkServer.active) continue;
            Assets.Scripts.Netcode.BombermanNetworkManager.CoopRegisterBlackoutMask(overlay, maskMaterial, part.material, occluder,
                source.GetComponentInParent<EnemyMovementController>(true));
        }
    }

    private void CreateOverlay(Part part, SpriteRenderer source)
    {
        // Keep outside the source hierarchy so enemy animation/tint scans don't include the copy.
        var copy = new GameObject(source.name + " BlackoutVisibleParts");
        copy.layer = source.gameObject.layer;
        part.overlay = copy.AddComponent<SpriteRenderer>();
        part.material = new Material(maskMaterial);
        part.lastSprite = null;
        part.lastColors = null;
        part.barrelActive = null;
        part.overlay.sharedMaterial = part.material;
    }

    private static SpriteRenderer ApplyBarrelOcclusion(Part part, SpriteRenderer source, Bounds sourceBounds)
    {
        SpriteRenderer occluder = null;
        Material material = part.material;
        foreach (var (renderer, boundsAtFrame) in occluders)
        {
            if (!boundsAtFrame.Intersects(sourceBounds)) continue;
            int layer = SortingLayer.GetLayerValueFromID(renderer.sortingLayerID);
            int sourceLayer = SortingLayer.GetLayerValueFromID(source.sortingLayerID);
            if (layer < sourceLayer || (layer == sourceLayer && renderer.sortingOrder <= source.sortingOrder))
                continue;

            if (occluder == null || layer > SortingLayer.GetLayerValueFromID(occluder.sortingLayerID) ||
                (renderer.sortingLayerID == occluder.sortingLayerID && renderer.sortingOrder > occluder.sortingOrder))
                occluder = renderer;
        }

        bool active = occluder != null;
        if (part.barrelActive != active)
        {
            material.SetFloat("_BarrelOcclusion", active ? 1f : 0f);
            part.barrelActive = active;
        }
        if (occluder == null) return null;

        Sprite sprite = occluder.sprite;
        Bounds bounds = sprite.bounds;
        material.SetTexture("_BarrelTex", sprite.texture);
        material.SetMatrix("_BarrelWorldToLocal", occluder.transform.worldToLocalMatrix);
        material.SetVector("_BarrelBounds", new Vector4(bounds.min.x, bounds.min.y, bounds.size.x, bounds.size.y));
        material.SetVector("_BarrelUV", UnityEngine.Sprites.DataUtility.GetOuterUV(sprite));
        material.SetVector("_BarrelFlip", new Vector4(occluder.flipX ? -1f : 1f, occluder.flipY ? -1f : 1f, 0f, 0f));
        material.SetFloat("_BarrelAlpha", occluder.color.a);
        return occluder;
    }

    private void OnDisable()
    {
        foreach (Part part in parts)
            if (part?.overlay != null) part.overlay.enabled = false;
    }

    private void OnDestroy()
    {
        if (!frameOverlay || frameOverlay.gameObject.scene == gameObject.scene)
        {
            frameOverlay = null;
            occluders.Clear();
        }
        foreach (Part part in parts)
        {
            if (part == null) continue;
            if (part.overlay != null) Destroy(part.overlay.gameObject);
            if (part.material != null) Destroy(part.material);
        }
    }
}
