using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>
/// Applies the World 3 water treatment to the player's animated body sprites.
/// The surface is kept in player-local space, so it follows the player while
/// the lower body remains visibly underwater.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
public sealed class PlayerWaterSubmersionEffect : MonoBehaviour
{
    private const string WaterMaterialResourcePath = "Materials/PlayerWaterSubmersion";

    private const float DefaultSurfaceLineHeight = 0.15f;

    [Header("CoreMechanisms Water Surface")]
    [Tooltip("World-space offset applied only when this effect is attached to a CoreMechanisms destructible. More negative values lower the waterline.")]
    private readonly float coreMechanismsWaterSurfaceYOffset = -0.125f;

    [Header("CoreMechanisms Scene Restriction")]
    [Tooltip("When this effect is attached to a CoreMechanisms destructible, it only runs in this scene. Other uses of the effect are unaffected.")]
    [SerializeField] private bool limitCoreMechanismsToScene = true;
    [SerializeField] private string coreMechanismsSceneName = "Stage_3-1";

    [Header("Water Appearance")]
    [Tooltip("World-space offset from this object's pivot to the water surface.")]
    [SerializeField] private float waterSurfaceYOffset;
    [Tooltip("Keeps the brighter blue line at the water surface.")]
    [SerializeField] private bool showSurfaceLine = true;
    [Tooltip("Makes the underwater tint fade with its alpha instead of remaining fully bright.")]
    [SerializeField] private bool premultiplyUnderwaterOpacity;

    private static readonly int WaterSurfaceY = Shader.PropertyToID("_WaterSurfaceY");
    private static readonly int SurfaceLineHeight = Shader.PropertyToID("_SurfaceLineHeight");
    private static readonly int UseSurfaceLine = Shader.PropertyToID("_UseSurfaceLine");
    private static readonly int PremultiplyUnderwaterOpacity = Shader.PropertyToID("_PremultiplyUnderwaterOpacity");

    private readonly List<SpriteRenderer> bodyRenderers = new();
    private readonly Dictionary<SpriteRenderer, Material> originalMaterials = new();
    private MaterialPropertyBlock propertyBlock;

    private Material waterMaterial;
    private bool targetTileSuppressed;
    private bool mountedPlayerSuppressed;
    private bool terrainOrBombSuppressed;
    private bool bridgeSuppressed;
    private bool attachedCoreSuppressed;
    private Tilemap destructibleTilemap;
    private int bombLayerMask;
    private CoreMechanismsDestructible coreMechanisms;

    /// <summary>
    /// Temporarily restores the original player materials, for example while
    /// walking over a World 3 gate tile that is no longer underwater.
    /// </summary>
    public void SetEffectSuppressed(bool suppressed)
    {
        if (targetTileSuppressed == suppressed)
            return;

        targetTileSuppressed = suppressed;
        ApplyMaterial();
    }

    /// <summary>
    /// Sets the local vertical position of the water surface for this body.
    /// </summary>
    public void SetWaterSurfaceYOffset(float offset)
    {
        waterSurfaceYOffset = offset;
    }

    // What a part of the body wears out of the water.
    public Material DryMaterial(SpriteRenderer part) => originalMaterials.TryGetValue(part, out var material) ? material : part.sharedMaterial;

    private void Awake()
    {
        if (QuickRooms.Swamp && waterSurfaceYOffset == 0f) waterSurfaceYOffset = QuickRooms.Knees;
        bombLayerMask = LayerMask.GetMask("Bomb");
        TryGetComponent(out coreMechanisms);

        if (coreMechanisms != null &&
            limitCoreMechanismsToScene &&
            !string.Equals(
                SceneManager.GetActiveScene().name,
                coreMechanismsSceneName,
                System.StringComparison.OrdinalIgnoreCase))
        {
            enabled = false;
            return;
        }

        ResolveDestructibleTilemap();

        Material waterMaterialTemplate = Resources.Load<Material>(WaterMaterialResourcePath);
        if (waterMaterialTemplate == null)
        {
            Debug.LogWarning($"[WaterSubmerge] Material Resources/{WaterMaterialResourcePath}.mat was not found; effect disabled on '{name}'.", this);
            enabled = false;
            return;
        }

        waterMaterial = new Material(waterMaterialTemplate)
        {
            name = "Player Water Submersion (Runtime)"
        };

        CacheBodyRenderers();
        ApplyMaterial();
    }

    private void LateUpdate()
    {
        propertyBlock ??= new MaterialPropertyBlock();

        bool suppressAttachedCore = TryGetComponent<AttachedCoreMechanismsController>(out var attachment) && !attachment.IsGrounded;
        if (attachedCoreSuppressed != suppressAttachedCore)
        {
            attachedCoreSuppressed = suppressAttachedCore;
            ApplyMaterial();
        }

        bool shouldSuppressPlayerVisual =
            TryGetComponent(out PlayerMountCompanion companion) &&
            companion.HasMountedLouie();

        if (mountedPlayerSuppressed != shouldSuppressPlayerVisual)
        {
            mountedPlayerSuppressed = shouldSuppressPlayerVisual;
            ApplyMaterial();
        }

        PlayerMountCompanion parent = GetComponentInParent<PlayerMountCompanion>();
        Vector3 waterPosition = parent ? parent.transform.position : transform.position;
        bool shouldSuppressForTerrainOrBomb = parent && IsOnDestructibleOrBomb(waterPosition);
        if (terrainOrBombSuppressed != shouldSuppressForTerrainOrBomb)
        {
            terrainOrBombSuppressed = shouldSuppressForTerrainOrBomb;
            ApplyMaterial();
        }

        bool shouldSuppressForBridge = StageAssets.World3BridgeWaterTiles.IsBridgeAtWorldPosition(waterPosition);
        if (bridgeSuppressed != shouldSuppressForBridge)
        {
            bridgeSuppressed = shouldSuppressForBridge;
            ApplyMaterial();
        }

        float waterSurfaceY = transform.position.y + waterSurfaceYOffset +
                              (coreMechanisms != null ? coreMechanismsWaterSurfaceYOffset : 0f);

        for (int i = bodyRenderers.Count - 1; i >= 0; i--)
        {
            SpriteRenderer renderer = bodyRenderers[i];
            if (renderer == null)
            {
                bodyRenderers.RemoveAt(i);
                continue;
            }

            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
                continue;
            renderer.GetPropertyBlock(propertyBlock);
            bool isShadow = IsAttachedCoreShadow(renderer);
            propertyBlock.SetFloat(WaterSurfaceY, isShadow ? renderer.bounds.max.y + 1f / 16f : waterSurfaceY);
            propertyBlock.SetFloat(SurfaceLineHeight, DefaultSurfaceLineHeight);
            propertyBlock.SetFloat(UseSurfaceLine, showSurfaceLine && !isShadow ? 1f : 0f);
            propertyBlock.SetFloat(PremultiplyUnderwaterOpacity, premultiplyUnderwaterOpacity ? 1f : 0f);
            renderer.SetPropertyBlock(propertyBlock);
        }
    }

    private void OnTransformChildrenChanged()
    {
        if (waterMaterial == null)
            return;

        CacheBodyRenderers();
        ApplyMaterial();
    }

    private void OnDestroy()
    {
        foreach (KeyValuePair<SpriteRenderer, Material> entry in originalMaterials)
        {
            if (entry.Key != null)
                entry.Key.sharedMaterial = entry.Value;
        }

        if (waterMaterial != null)
            Destroy(waterMaterial);
    }

    private void CacheBodyRenderers()
    {
        bodyRenderers.Clear();

        AnimatedSpriteRenderer[] animatedRenderers = GetComponentsInChildren<AnimatedSpriteRenderer>(true);
        for (int i = 0; i < animatedRenderers.Length; i++)
        {
            AnimatedSpriteRenderer animated = animatedRenderers[i];
            if (animated == null ||
                (animated.transform != transform && animated.transform.parent != transform))
                continue;

            if (!animated.TryGetComponent(out SpriteRenderer spriteRenderer) || spriteRenderer == null)
                continue;

            if (!originalMaterials.ContainsKey(spriteRenderer))
                originalMaterials.Add(spriteRenderer, spriteRenderer.sharedMaterial);

            bodyRenderers.Add(spriteRenderer);
        }

        // The attached core's wake-up renderer is driven by its controller,
        // rather than AnimatedSpriteRenderer, but uses the same water treatment.
        if (coreMechanisms != null && TryGetComponent<AttachedCoreMechanismsController>(out var attachment) &&
            attachment.attachedRenderer != null && !bodyRenderers.Contains(attachment.attachedRenderer))
        {
            SpriteRenderer renderer = attachment.attachedRenderer;
            if (!originalMaterials.ContainsKey(renderer))
                originalMaterials.Add(renderer, renderer.sharedMaterial);
            bodyRenderers.Add(renderer);
        }

        if (coreMechanisms != null && TryGetComponent<AttachedCoreMechanismsController>(out var shadowAttachment) &&
            shadowAttachment.shadowRenderer != null && !bodyRenderers.Contains(shadowAttachment.shadowRenderer))
        {
            SpriteRenderer renderer = shadowAttachment.shadowRenderer;
            if (!originalMaterials.ContainsKey(renderer))
                originalMaterials.Add(renderer, renderer.sharedMaterial);
            bodyRenderers.Add(renderer);
        }

        if (bodyRenderers.Count == 0)
            Debug.LogWarning($"[WaterSubmerge] No direct-child AnimatedSpriteRenderer/SpriteRenderer was found on '{name}'.", this);
    }

    private bool IsOnDestructibleOrBomb(Vector3 worldPosition)
    {

        if (destructibleTilemap == null)
            ResolveDestructibleTilemap();

        if (destructibleTilemap != null &&
            destructibleTilemap.GetTile(destructibleTilemap.WorldToCell(worldPosition)) != null)
        {
            return true;
        }

        return bombLayerMask != 0 &&
               Physics2D.OverlapCircle(worldPosition, 0.2f, bombLayerMask) != null;
    }

    private void ResolveDestructibleTilemap()
    {
        if (GameManager.Instance != null)
            destructibleTilemap = GameManager.Instance.destructibleTilemap;
    }

    private void ApplyMaterial()
    {
        bool suppressed = IsSuppressed();

        for (int i = 0; i < bodyRenderers.Count; i++)
        {
            SpriteRenderer renderer = bodyRenderers[i];
            if (renderer == null)
                continue;

            if (suppressed && !IsAttachedCoreShadow(renderer) &&
                originalMaterials.TryGetValue(renderer, out Material originalMaterial))
                renderer.sharedMaterial = originalMaterial;
            else
                renderer.sharedMaterial = waterMaterial;
        }

    }

    private bool IsSuppressed()
    {
        return targetTileSuppressed || mountedPlayerSuppressed || terrainOrBombSuppressed || bridgeSuppressed || attachedCoreSuppressed;
    }

    private bool IsAttachedCoreShadow(SpriteRenderer renderer)
    {
        return coreMechanisms != null && TryGetComponent<AttachedCoreMechanismsController>(out var attachment) &&
               renderer == attachment.shadowRenderer;
    }

}
