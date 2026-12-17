using UnityEngine;
using UnityEngine.U2D;

/// <summary>Sortable, room-bounded output for StageBlackout. Light coordinates are world units.</summary>
[DisallowMultipleComponent]
public sealed class WorldBlackoutRenderer : MonoBehaviour
{
    [SerializeField] private Material sourceMaterial;
    [SerializeField] private BoxCollider2D roomBounds;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder = 100;
    [Header("Player vision")]
    [Tooltip("Clear radius in tiles, projected by the gameplay camera along with the stage.")]
    [SerializeField, Min(0.01f)] private float playerRadius = 3f;
    [Tooltip("Circle center offset in tiles along the player's facing direction.")]
    [SerializeField, Min(0f)] private float playerForwardOffset = 1.5f;
    [Tooltip("Maximum time for the light to turn to the opposite direction. Movement still follows the player immediately.")]
    [SerializeField, Min(0.01f)] private float playerLightTurnSeconds = 0.1f;
    [Header("Room lights (world units; one tile = one unit)")]
    [SerializeField] private Transform[] roomLights = System.Array.Empty<Transform>();
    [SerializeField, Min(0.01f)] private float roomLightRadius = 1f;

    private static readonly int PlayerCountId = Shader.PropertyToID("_PlayerCount");
    private static readonly int PlayerCirclesId = Shader.PropertyToID("_PlayerCircles");
    private static readonly int PixelsPerUnitId = Shader.PropertyToID("_PixelsPerUnit");
    private readonly Vector4[] playerCircles = new Vector4[6];
    private readonly PlayerIdentity[] lightOwners = new PlayerIdentity[6];
    private readonly Vector2[] lightOffsets = new Vector2[6];
    private static readonly int RoomLightCountId = Shader.PropertyToID("_RoomLightCount");
    private static readonly int RoomLightCirclesId = Shader.PropertyToID("_RoomLightCircles");
    private readonly Vector4[] roomLightCircles = new Vector4[16];
    private Material runtimeMaterial;
    private Mesh mesh;
    private MeshRenderer overlayRenderer;
    private bool visible;
    private Vector4[] approvedRoomLights;
    private bool approvedRoomActive;
    private readonly System.Collections.Generic.List<Vector4> networkRoomLightBuffer = new(16);

    public Material SourceMaterial => sourceMaterial;
    public string SortingLayerName => sortingLayerName;
    public int SortingOrder => sortingOrder;
    public Bounds RoomWorldBounds
    {
        get
        {
            if (roomBounds == null) return default;
            if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally || roomBounds.enabled && roomBounds.gameObject.activeInHierarchy) return roomBounds.bounds;
            Vector2 half = roomBounds.size * .5f;
            Bounds result = new(roomBounds.transform.TransformPoint(roomBounds.offset - half), Vector3.zero);
            result.Encapsulate(roomBounds.transform.TransformPoint(roomBounds.offset + half));
            result.Encapsulate(roomBounds.transform.TransformPoint(roomBounds.offset + new Vector2(half.x, -half.y)));
            result.Encapsulate(roomBounds.transform.TransformPoint(roomBounds.offset + new Vector2(-half.x, half.y)));
            return result;
        }
    }
    public bool IsVisible => visible && isActiveAndEnabled && roomBounds != null;

    private static bool HasVisibleSprite(AnimatedSpriteRenderer animation)
    {
        return animation != null && animation.gameObject.activeInHierarchy &&
            animation.TryGetComponent<SpriteRenderer>(out var sprite) && sprite.enabled && sprite.sprite != null;
    }

    private bool RoomContains(Vector2 position)
    {
        if (roomBounds == null) return false;
        if (Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return roomBounds.OverlapPoint(position);
        Vector2 local = roomBounds.transform.InverseTransformPoint(new Vector3(position.x, position.y, roomBounds.transform.position.z));
        Vector2 delta = local - roomBounds.offset, half = roomBounds.size * .5f;
        return Mathf.Abs(delta.x) <= half.x && Mathf.Abs(delta.y) <= half.y;
    }

    public Vector4[] CaptureNetworkRoomLights()
    {
        var values = networkRoomLightBuffer; values.Clear();
        foreach (var light in roomLights)
        {
            if (light == null || !light.gameObject.activeInHierarchy || !RoomContains(light.position)) continue;
            light.TryGetComponent<BlackoutTorch>(out var torch);
            if (torch != null && !torch.isActiveAndEnabled) continue;
            values.Add(new Vector4(light.position.x, light.position.y, torch != null ? torch.LightRadius : roomLightRadius, 0));
            if (values.Count == 16) break;
        }
        return values.ToArray();
    }

    public Vector3 NetworkVision => new(playerRadius, playerForwardOffset, playerLightTurnSeconds);
    public bool NetworkRoomActive => roomBounds != null && roomBounds.enabled && roomBounds.gameObject.activeInHierarchy;
    public void ApplyNetworkRoomLights(Vector4[] lights, Vector3 vision, bool roomActive)
    {
        if (Assets.Scripts.Netcode.NetSync.Mode != Assets.Scripts.Netcode.NetSync.NetMode.Client || !Mirror.NetworkClient.active || Mirror.NetworkServer.active) return;
        approvedRoomLights = lights;
        approvedRoomActive = roomActive;
        playerRadius = vision.x; playerForwardOffset = vision.y; playerLightTurnSeconds = vision.z;
    }

    public void Initialize(Material material)
    {
        runtimeMaterial = material;
        if (overlayRenderer != null || roomBounds == null || material == null) return;

        var overlay = new GameObject("WorldBlackoutOverlay");
        overlay.layer = gameObject.layer;
        overlay.transform.SetParent(transform, false);
        mesh = new Mesh { name = "Room blackout quad" };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f),
            new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f)
        };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();
        overlay.AddComponent<MeshFilter>().sharedMesh = mesh;
        overlayRenderer = overlay.AddComponent<MeshRenderer>();
        overlayRenderer.sharedMaterial = material;
        overlayRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        overlayRenderer.receiveShadows = false;
        overlayRenderer.enabled = false;
        UpdateGeometry();
    }

    public void SetVisible(bool value)
    {
        visible = value;
        if (!value) System.Array.Clear(lightOwners, 0, lightOwners.Length);
        if (overlayRenderer != null) overlayRenderer.enabled = value && isActiveAndEnabled;
    }

    private void LateUpdate()
    {
        if (overlayRenderer == null || runtimeMaterial == null) return;
        overlayRenderer.enabled = visible && roomBounds != null;
        if (!overlayRenderer.enabled) return;
        UpdateGeometry();

        int count = 0;
        int activeSlots = 0;
        float pixelsPerUnit = 16f;
        Camera camera = Camera.main;
        if (camera != null && camera.TryGetComponent<PixelPerfectCamera>(out var pixelCamera))
            pixelsPerUnit = Mathf.Max(1, pixelCamera.assetsPPU);
        foreach (PlayerIdentity player in PlayerIdentity.ActivePlayers)
        {
            if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally && !approvedRoomActive) continue;
            if (player == null || !player.CompareTag("Player")) continue;
            if (!player.TryGetComponent<MovementController>(out var movement)) continue;
            if (movement.isDead && !HasVisibleSprite(movement.spriteRendererDeath) &&
                !HasVisibleSprite(movement.spriteRendererDeathByExplosion) && !HasVisibleSprite(movement.spriteRendererFall)) continue;
            Vector2 position = BattleMode7PortalController.GetRoomPresencePosition(movement);
            if (!RoomContains(position)) continue;
            float tileSize = Mathf.Max(0.01f, movement.tileSize);
            Vector2 facing = movement.FacingDirection;
            if (facing.sqrMagnitude < 0.0001f) facing = Vector2.down;
            int slot = player.playerId - 1;
            if (slot < 0 || slot >= lightOwners.Length) continue;
            activeSlots |= 1 << slot;
            Vector2 targetOffset = facing.normalized * (playerForwardOffset * tileSize);
            if (lightOwners[slot] != player)
            {
                // Spawn, respawn and room entry start at the correct direction.
                lightOwners[slot] = player;
                lightOffsets[slot] = targetOffset;
            }
            else
            {
                float speed = 2f * playerForwardOffset * tileSize / Mathf.Max(0.01f, playerLightTurnSeconds);
                lightOffsets[slot] = Vector2.MoveTowards(lightOffsets[slot], targetOffset, speed * Time.deltaTime);
            }
            // Keep the accumulator continuous so rounding cannot stall a turn.
            // Only the submitted center moves in whole source-pixel increments.
            Vector2 center = position + lightOffsets[slot];
            center.x = Mathf.Round(center.x * pixelsPerUnit) / pixelsPerUnit;
            center.y = Mathf.Round(center.y * pixelsPerUnit) / pixelsPerUnit;
            center = ClampToRoom(center);
            // World-space distances naturally scale with camera projection and
            // the pixel-perfect safe frame, independently for every active player.
            playerCircles[count++] = new Vector4(center.x, center.y, playerRadius * tileSize, 0f);
            if (count == playerCircles.Length) break;
        }
        for (int slot = 0; slot < lightOwners.Length; slot++)
            if ((activeSlots & (1 << slot)) == 0) lightOwners[slot] = null;
        runtimeMaterial.SetInt(PlayerCountId, count);
        runtimeMaterial.SetVectorArray(PlayerCirclesId, playerCircles);
        runtimeMaterial.SetFloat(PixelsPerUnitId, pixelsPerUnit);
        int lights = UpdateRoomLights(pixelsPerUnit);
        if (MobileControlsAutoBootstrap.IsPortMaster && gameObject.scene.name == "Stage_3-4")
            UpdateLightMask(pixelsPerUnit, count, lights);
    }

    private int UpdateRoomLights(float pixelsPerUnit)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
        {
            int length = Mathf.Min(approvedRoomLights?.Length ?? 0, roomLightCircles.Length);
            for (int i = 0; i < length; i++)
            {
                var light = approvedRoomLights[i];
                Vector2 center = ClampToRoom(new Vector2(Mathf.Round(light.x * pixelsPerUnit) / pixelsPerUnit,
                    Mathf.Round(light.y * pixelsPerUnit) / pixelsPerUnit));
                roomLightCircles[i] = new Vector4(center.x, center.y, light.z, 0);
            }
            runtimeMaterial.SetInt(RoomLightCountId, length);
            runtimeMaterial.SetVectorArray(RoomLightCirclesId, roomLightCircles);
            return length;
        }
        int count = 0;
        foreach (Transform light in roomLights)
        {
            if (light == null || !light.gameObject.activeInHierarchy) continue;
            light.TryGetComponent<BlackoutTorch>(out var torch);
            if (torch != null && !torch.isActiveAndEnabled) continue;
            Vector2 center = light.position;
            if (!RoomContains(center))
            {
                continue;
            }
            if (count == roomLightCircles.Length)
            {
                continue;
            }
            center.x = Mathf.Round(center.x * pixelsPerUnit) / pixelsPerUnit;
            center.y = Mathf.Round(center.y * pixelsPerUnit) / pixelsPerUnit;
            center = ClampToRoom(center);
            roomLightCircles[count++] = new Vector4(center.x, center.y,
                torch != null ? torch.LightRadius : roomLightRadius, 0f);
        }
        runtimeMaterial.SetInt(RoomLightCountId, count);
        runtimeMaterial.SetVectorArray(RoomLightCirclesId, roomLightCircles);
        return count;
    }

    // WorldBlackout evaluates each circle at the center of a 1/PPU cell.
    // Rasterize those same cells once instead of repeating all circle tests
    // for every display pixel. Explosion rectangles still run in the shader.
    private Texture2D lightMask;
    private byte[] coverage;
    private static readonly int MaskId = Shader.PropertyToID("_RoomCoverage");
    private static readonly int MaskRectId = Shader.PropertyToID("_CoverageRect");

    private void UpdateLightMask(float ppu, int players, int lights)
    {
        var bounds = RoomWorldBounds;
        int left = Mathf.FloorToInt(bounds.min.x * ppu);
        int bottom = Mathf.FloorToInt(bounds.min.y * ppu);
        int width = Mathf.CeilToInt(bounds.max.x * ppu) - left;
        int height = Mathf.CeilToInt(bounds.max.y * ppu) - bottom;
        if (width < 1 || height < 1 || width > 2048 || height > 2048 ||
            !SystemInfo.SupportsTextureFormat(TextureFormat.R8))
        {
            runtimeMaterial.DisableKeyword("ROOM_COVERAGE_ONLY");
            runtimeMaterial.SetVector(MaskRectId, Vector4.zero);
            return;
        }
        if (!lightMask || lightMask.width != width || lightMask.height != height)
        {
            if (lightMask) Destroy(lightMask);
            lightMask = new Texture2D(width, height, TextureFormat.R8, false, true)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "World 3 room light coverage"
            };
            coverage = new byte[width * height];
        }
        System.Array.Clear(coverage, 0, coverage.Length);
        for (int i = 0; i < players + lights; i++)
        {
            Vector4 circle = i < players ? playerCircles[i] : roomLightCircles[i - players];
            float x = circle.x * ppu - left - .5f;
            float y = circle.y * ppu - bottom - .5f;
            float radius = circle.z * ppu;
            int first = Mathf.Max(0, Mathf.CeilToInt(y - radius));
            int last = Mathf.Min(height - 1, Mathf.FloorToInt(y + radius));
            for (int row = first; row <= last; row++)
            {
                float dy = row - y;
                float dx = Mathf.Sqrt(Mathf.Max(0, radius * radius - dy * dy));
                int start = Mathf.Max(0, Mathf.CeilToInt(x - dx));
                int end = Mathf.Min(width - 1, Mathf.FloorToInt(x + dx));
                if (end >= start) System.Array.Fill(coverage, (byte)255, row * width + start, end - start + 1);
            }
        }
        if (runtimeMaterial.GetInt("_SpotlightCount") == 0)
            runtimeMaterial.EnableKeyword("ROOM_COVERAGE_ONLY");
        else
            runtimeMaterial.DisableKeyword("ROOM_COVERAGE_ONLY");
        lightMask.LoadRawTextureData(coverage);
        lightMask.Apply(false, false);
        runtimeMaterial.SetTexture(MaskId, lightMask);
        runtimeMaterial.SetVector(MaskRectId, new Vector4(left, bottom, 1f / width, 1f / height));
    }

    private void UpdateGeometry()
    {
        Transform output = overlayRenderer.transform;
        // Follow the authored collider, including its offset, without relying on the active camera.
        output.SetParent(roomBounds.transform, false);
        output.localPosition = new Vector3(roomBounds.offset.x, roomBounds.offset.y, 0f);
        output.localRotation = Quaternion.identity;
        output.localScale = new Vector3(roomBounds.size.x, roomBounds.size.y, 1f);
        overlayRenderer.sortingLayerName = sortingLayerName;
        overlayRenderer.sortingOrder = sortingOrder;
    }

    private Vector2 ClampToRoom(Vector2 worldPosition)
    {
        // Clamp in collider-local space so offset, scale and rotation are respected.
        // The room mesh clips the circle and its soft edge at the same boundary.
        Vector3 local = roomBounds.transform.InverseTransformPoint(
            new Vector3(worldPosition.x, worldPosition.y, roomBounds.transform.position.z));
        Vector2 halfSize = roomBounds.size * 0.5f;
        local.x = Mathf.Clamp(local.x, roomBounds.offset.x - halfSize.x, roomBounds.offset.x + halfSize.x);
        local.y = Mathf.Clamp(local.y, roomBounds.offset.y - halfSize.y, roomBounds.offset.y + halfSize.y);
        local.z = 0f;
        return roomBounds.transform.TransformPoint(local);
    }

    private void OnDisable()
    {
        System.Array.Clear(lightOwners, 0, lightOwners.Length);
        if (overlayRenderer != null) overlayRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        if (overlayRenderer != null) Destroy(overlayRenderer.gameObject);
        if (lightMask) Destroy(lightMask);
        if (mesh != null) Destroy(mesh);
    }
}
