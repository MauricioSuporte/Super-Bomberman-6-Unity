using UnityEngine;
using UnityEngine.U2D;
using UnityEngine.Rendering;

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
    private MeshFilter outputFilter;
    private Mesh shadowMesh;
    private bool drawingSpans;
    private bool clippedSpans;
    private readonly System.Collections.Generic.List<Color32> spanColors = new();
    private readonly System.Collections.Generic.List<Vector3> spanVertices = new();
    private readonly System.Collections.Generic.List<int> spanIndices = new();
    private readonly Vector2Int[] rowIntervals = new Vector2Int[22];
    private readonly Vector4[] spanCircles = new Vector4[22];
    // Each row has at most one more shadow interval than light intervals.
    private Vector3Int[] previousSpans = new Vector3Int[23];
    private Vector3Int[] currentSpans = new Vector3Int[23];
    private int spanCount = -1;
    private Bounds spanBounds;
    private float spanPpu;
    private MeshRenderer overlayRenderer;
    private readonly System.Collections.Generic.List<SpriteRenderer> coveredSources = new();
    private Camera maskCamera;
    private bool canOcclude;
    private int occlusionSpots;
    private bool hidingSources;
    private bool visible;
    private Vector4[] approvedRoomLights;
    private bool approvedRoomActive;
    private readonly System.Collections.Generic.List<Vector4> networkRoomLightBuffer = new(16);

    // The same light savings of the handheld build, for every stage with this darkness.
    private bool HandheldRoom => MobileControlsAutoBootstrap.IsPortMaster &&
        (gameObject.scene.name == "Stage_3-4" || CustomArena.Active(gameObject.scene.name));

    internal void UseLights(Transform[] lights) => roomLights = lights;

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
        if (runtimeMaterial != material)
        {
            drawingSpans = false;
            if (outputFilter) outputFilter.sharedMesh = mesh;
        }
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
        outputFilter = overlay.AddComponent<MeshFilter>();
        outputFilter.sharedMesh = mesh;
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

    private void OnEnable()
    {
        if (!HandheldRoom) return;
        RenderPipelineManager.beginCameraRendering += HideCoveredSources;
        RenderPipelineManager.endCameraRendering += RestoreCoveredSources;
    }

    // Skip artwork only if the opaque room hides it from every light and blast.
    // The independently sorted eyes and other reveals are still submitted.
    internal void CheckCoveredSprite(SpriteRenderer source, Bounds area)
    {
        if (!canOcclude || source.sortingLayerID != overlayRenderer.sortingLayerID ||
            source.sortingOrder >= sortingOrder || source.maskInteraction != SpriteMaskInteraction.None) return;
        // Include a full source pixel of slack for rounding at light and room edges.
        area.Expand(2f / spanPpu);
        if (area.min.x < spanBounds.min.x || area.min.y < spanBounds.min.y ||
            area.max.x > spanBounds.max.x || area.max.y > spanBounds.max.y) return;
        Vector3 center = area.center;
        Vector3 extents = area.extents;
        for (int i = 0; i < spanCount; i++)
        {
            Vector4 light = spanCircles[i];
            float dx = Mathf.Max(0, Mathf.Abs(center.x - light.x) - extents.x);
            float dy = Mathf.Max(0, Mathf.Abs(center.y - light.y) - extents.y);
            if (dx * dx + dy * dy <= light.z * light.z) return;
        }
        for (int i = 0; i < occlusionSpots; i++)
        {
            Vector4 c = explosionCenters[i], h = explosionHalfSizes[i];
            if (Mathf.Abs(center.x - c.x) <= extents.x + h.x &&
                Mathf.Abs(center.y - c.y) <= extents.y + h.y) return;
        }
        coveredSources.Add(source);
    }

    private void HideCoveredSources(ScriptableRenderContext context, Camera camera)
    {
        if (!canOcclude || camera != maskCamera || hidingSources || !overlayRenderer.enabled ||
            (camera.cullingMask & (1 << overlayRenderer.gameObject.layer)) == 0) return;
        hidingSources = true;
        for (int i = 0; i < coveredSources.Count; i++)
        {
            var source = coveredSources[i];
            if (!source || source.forceRenderingOff) coveredSources[i] = null;
            else source.forceRenderingOff = true;
        }
    }

    private void RestoreCoveredSources(ScriptableRenderContext context, Camera camera)
    {
        if (!hidingSources || camera != maskCamera) return;
        foreach (var source in coveredSources)
            if (source) source.forceRenderingOff = false;
        hidingSources = false;
    }

    private void LateUpdate()
    {
        RestoreCoveredSources(default, maskCamera);
        coveredSources.Clear();
        canOcclude = false;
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
        runtimeMaterial.SetInteger(PlayerCountId, count);
        runtimeMaterial.SetVectorArray(PlayerCirclesId, playerCircles);
        runtimeMaterial.SetFloat(PixelsPerUnitId, pixelsPerUnit);
        int lights = UpdateRoomLights(pixelsPerUnit);
        if (HandheldRoom)
        {
            occlusionSpots = runtimeMaterial.GetInteger("_SpotlightCount");
            bool analytic = false;
#if SB6_PORTMASTER_FPS
            analytic = PortMasterSceneFps.AnalyticDarkness;
#endif
            bool validCoverage = roomBounds.transform.rotation == Quaternion.identity &&
                roomBounds.transform.lossyScale.x > 0 && roomBounds.transform.lossyScale.y > 0 &&
                BuildShadowSpans(pixelsPerUnit, count, lights, !analytic);
            bool useSpans = validCoverage && !analytic;
#if SB6_PORTMASTER_FPS
            if (occlusionSpots > 0) PortMasterSceneFps.LastBlastFrame = Time.frameCount;
#endif
            maskCamera = camera;
            canOcclude = validCoverage &&
                camera && camera.orthographic && !Mirror.NetworkServer.active &&
                !Mirror.NetworkClient.active && runtimeMaterial.GetColor("_Color").a >= 1f;
            if (useSpans != drawingSpans)
            {
                drawingSpans = useSpans;
                outputFilter.sharedMesh = useSpans ? shadowMesh : mesh;
                if (useSpans)
                {
                    runtimeMaterial.DisableKeyword("ROOM_COVERAGE_ONLY");
                    runtimeMaterial.EnableKeyword("ROOM_SHADOW_SPANS");
                }
                else runtimeMaterial.DisableKeyword("ROOM_SHADOW_SPANS");
            }
            if (analytic)
            {
                runtimeMaterial.DisableKeyword("ROOM_COVERAGE_ONLY");
                runtimeMaterial.SetVector(MaskRectId, Vector4.zero);
            }
            else if (!useSpans) UpdateLightMask(pixelsPerUnit, count, lights);
#if SB6_PORTMASTER_FPS
            // Experiment only: keep all CPU work and occlusion, skip the darkness draw.
            overlayRenderer.forceRenderingOff = PortMasterSceneFps.HideDarknessMesh;
            if (overlayRenderer.isVisible)
            {
                PortMasterSceneFps.ObservedEffects |= PortMasterSceneFps.Effect.Darkness;
                if (useSpans) PortMasterSceneFps.ObservedEffects |= PortMasterSceneFps.Effect.ShadowSpans;
            }
#endif
        }
    }

    // Merge the lit intervals on each source-pixel row. Only the gaps draw
    // darkness. Clip partial edge cells to the collider.
    private bool BuildShadowSpans(float ppu, int players, int lights, bool geometry = true)
    {
        Bounds bounds = RoomWorldBounds;
        Vector2 min = (Vector2)bounds.min * ppu;
        Vector2 max = (Vector2)bounds.max * ppu;
        Vector2Int origin = Vector2Int.FloorToInt(min);
        Vector2Int end = Vector2Int.CeilToInt(max);
        float height = max.y - min.y;
        float width = max.x - min.x;
        int count = players + lights;
        if (width <= 0 || height <= 0 || end.y - origin.y > 16000 / (count + 1)) return false;
        bool rebuild = clippedSpans || occlusionSpots > 0 || !shadowMesh || count != spanCount || !bounds.Equals(spanBounds) || ppu != spanPpu;
        for (int i = 0; i < count; i++)
        {
            Vector4 circle = i < players ? playerCircles[i] : roomLightCircles[i - players];
            rebuild |= !circle.Equals(spanCircles[i]);
            spanCircles[i] = circle;
        }
        if (!rebuild) return true;
        spanCount = count;
        spanBounds = bounds;
        spanPpu = ppu;
        if (!geometry)
        {
            clippedSpans = false;
            return true;
        }
        if (!shadowMesh)
        {
            shadowMesh = new Mesh { name = "World 3 darkness spans" };
            shadowMesh.MarkDynamic();
        }
        spanVertices.Clear();
        spanIndices.Clear();
        int previousCount = 0;
        for (int y = origin.y; y < end.y; y++)
        {
            int used = 0;
            for (int i = 0; i < count; i++)
            {
                Vector4 circle = spanCircles[i];
                float dy = y + .5f - circle.y * ppu;
                float radius = circle.z * ppu;
                if (Mathf.Abs(dy) > radius) continue;
                float dx = Mathf.Sqrt(Mathf.Max(0, radius * radius - dy * dy));
                float cx = circle.x * ppu - .5f;
                int left = Mathf.Max(origin.x, Mathf.CeilToInt(cx - dx));
                int right = Mathf.Min(end.x, Mathf.FloorToInt(cx + dx) + 1);
                if (left >= right) continue;
                int j = used++;
                while (j > 0 && rowIntervals[j - 1].x > left)
                {
                    rowIntervals[j] = rowIntervals[j - 1];
                    j--;
                }
                rowIntervals[j] = new Vector2Int(left, right);
            }
            int cursor = origin.x;
            int currentCount = 0;
            int previousIndex = 0;
            for (int i = 0; i <= used; i++)
            {
                int next = i < used ? rowIntervals[i].x : end.x;
                if (cursor < next)
                {
                    // Sorted, non-overlapping spans allow a linear merge with the previous row.
                    while (previousIndex < previousCount && previousSpans[previousIndex].x < cursor)
                        previousIndex++;
                    float y1 = Mathf.Min(height, y + 1 - min.y) / height - .5f;
                    int v;
                    if (previousIndex < previousCount && previousSpans[previousIndex].x == cursor &&
                        previousSpans[previousIndex].y == next)
                    {
                        v = previousSpans[previousIndex].z;
                        spanVertices[v + 1] = new Vector3(spanVertices[v].x, y1);
                        spanVertices[v + 2] = new Vector3(spanVertices[v + 3].x, y1);
                    }
                    else
                    {
                        float x0 = Mathf.Max(0, cursor - min.x) / width - .5f;
                        float x1 = Mathf.Min(width, next - min.x) / width - .5f;
                        float y0 = Mathf.Max(0, y - min.y) / height - .5f;
                        v = spanVertices.Count;
                        spanVertices.Add(new Vector3(x0, y0));
                        spanVertices.Add(new Vector3(x0, y1));
                        spanVertices.Add(new Vector3(x1, y1));
                        spanVertices.Add(new Vector3(x1, y0));
                        spanIndices.Add(v); spanIndices.Add(v + 1); spanIndices.Add(v + 2);
                        spanIndices.Add(v); spanIndices.Add(v + 2); spanIndices.Add(v + 3);
                    }
                    currentSpans[currentCount++] = new Vector3Int(cursor, next, v);
                }
                if (i < used) cursor = Mathf.Max(cursor, rowIntervals[i].y);
            }
            (previousSpans, currentSpans) = (currentSpans, previousSpans);
            previousCount = currentCount;
        }
        // Restore unclipped geometry on the first frame after the blast, even
        // when every circle is stationary. Keep the R8 fallback for dense chains.
        clippedSpans = occlusionSpots > 0;
        spanColors.Clear();
        for (int i = 0; i < spanVertices.Count; i++) spanColors.Add(new Color32(255, 255, 255, 255));
        if (clippedSpans && !ClipBlastSpans(min, width, height, ppu)) return false;
        UploadShadowSpans();
        return true;
    }

    // The span count changes as players move. Resizing the mesh reallocated its GL
    // buffers every frame, which the RK3326 driver serialized on the render thread.
    // Keep a power-of-two capacity and only rewrite the used range.
    private int spanCapacity;
    private const MeshUpdateFlags SpanUpdate = MeshUpdateFlags.DontValidateIndices |
        MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

    private void UploadShadowSpans()
    {
        int vertices = spanVertices.Count;
        if (vertices > spanCapacity)
        {
            spanCapacity = Mathf.Max(256, Mathf.NextPowerOfTwo(vertices));
            shadowMesh.Clear(false);
            shadowMesh.SetVertexBufferParams(spanCapacity,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, 1));
            // spanIndices holds ints, so the buffer uses 32-bit indices.
            shadowMesh.SetIndexBufferParams(spanCapacity / 4 * 6, IndexFormat.UInt32);
            shadowMesh.subMeshCount = 1;
        }
        shadowMesh.SetVertexBufferData(spanVertices, 0, 0, vertices, 0, SpanUpdate);
        shadowMesh.SetVertexBufferData(spanColors, 0, 0, vertices, 1, SpanUpdate);
        shadowMesh.SetIndexBufferData(spanIndices, 0, 0, spanIndices.Count, SpanUpdate);
        shadowMesh.SetSubMesh(0, new SubMeshDescriptor(0, spanIndices.Count)
        {
            firstVertex = 0,
            vertexCount = vertices,
            bounds = mesh.bounds
        }, SpanUpdate);
        shadowMesh.bounds = mesh.bounds;
    }

    // A span is an axis-aligned quad. Split only intersecting quads, keeping
    // the minimum remaining opacity when two partially faded blasts overlap.
    private bool ClipBlastSpans(Vector2 min, float width, float height, float ppu)
    {
        if (explosionCenters == null || occlusionSpots > 12 ||
            occlusionSpots > explosionCenters.Length || occlusionSpots > explosionHalfSizes.Length ||
            occlusionSpots > explosionIntensities.Length) return false;
        for (int i = 0; i < occlusionSpots; i++)
        {
            Vector4 c = explosionCenters[i], h = explosionHalfSizes[i];
            float left = (Mathf.Ceil((c.x - h.x) * ppu - .5f) - min.x) / width - .5f;
            float right = (Mathf.Floor((c.x + h.x) * ppu - .5f) + 1 - min.x) / width - .5f;
            float bottom = (Mathf.Ceil((c.y - h.y) * ppu - .5f) - min.y) / height - .5f;
            float top = (Mathf.Floor((c.y + h.y) * ppu - .5f) + 1 - min.y) / height - .5f;
            byte opacity = (byte)(255 - Mathf.RoundToInt(255 * Mathf.Clamp01(explosionIntensities[i])));
            int limit = spanVertices.Count;
            for (int v = 0; v < limit; v += 4)
            {
                Color32 original = spanColors[v];
                if (original.a <= opacity) continue;
                Vector3 lo = spanVertices[v], hi = spanVertices[v + 2];
                float x0 = Mathf.Max(left, lo.x), x1 = Mathf.Min(right, hi.x);
                float y0 = Mathf.Max(bottom, lo.y), y1 = Mathf.Min(top, hi.y);
                if (x1 <= x0 || y1 <= y0) continue;
                if (spanVertices.Count > 65512) return false;
                AddShadowPiece(lo.x, lo.y, x0, hi.y, original);
                AddShadowPiece(x1, lo.y, hi.x, hi.y, original);
                AddShadowPiece(x0, lo.y, x1, y0, original);
                AddShadowPiece(x0, y1, x1, hi.y, original);
                spanVertices[v] = new Vector3(x0, y0);
                spanVertices[v + 1] = new Vector3(x0, y1);
                spanVertices[v + 2] = new Vector3(x1, y1);
                spanVertices[v + 3] = new Vector3(x1, y0);
                original.a = opacity;
                for (int j = 0; j < 4; j++) spanColors[v + j] = original;
            }
        }
        return true;
    }

    private void AddShadowPiece(float x0, float y0, float x1, float y1, Color32 color)
    {
        if (x1 <= x0 || y1 <= y0) return;
        int v = spanVertices.Count;
        spanVertices.Add(new Vector3(x0, y0));
        spanVertices.Add(new Vector3(x0, y1));
        spanVertices.Add(new Vector3(x1, y1));
        spanVertices.Add(new Vector3(x1, y0));
        for (int i = 0; i < 4; i++) spanColors.Add(color);
        spanIndices.Add(v); spanIndices.Add(v + 1); spanIndices.Add(v + 2);
        spanIndices.Add(v); spanIndices.Add(v + 2); spanIndices.Add(v + 3);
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
            runtimeMaterial.SetInteger(RoomLightCountId, length);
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
        runtimeMaterial.SetInteger(RoomLightCountId, count);
        runtimeMaterial.SetVectorArray(RoomLightCirclesId, roomLightCircles);
        return count;
    }

    // WorldBlackout evaluates each circle at the center of a 1/PPU cell.
    // Rasterize those same cells once instead of repeating all circle tests
    // for every display pixel. This is also the fallback for dense blast chains.
    private Texture2D lightMask;
    private byte[] coverage;
    private static readonly int MaskId = Shader.PropertyToID("_RoomCoverage");
    private static readonly int MaskRectId = Shader.PropertyToID("_CoverageRect");

    private Vector4[] explosionCenters, explosionHalfSizes;
    private float[] explosionIntensities;

    // StageBlackout owns these buffers and refreshes them before LateUpdate.
    internal void SetExplosionCoverage(Vector4[] centers, Vector4[] halfSizes, float[] intensities)
    {
        explosionCenters = centers;
        explosionHalfSizes = halfSizes;
        explosionIntensities = intensities;
    }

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
        int spots = runtimeMaterial.GetInteger("_SpotlightCount");
        bool paint = spots == 0 || (explosionCenters != null && spots <= explosionCenters.Length &&
            spots <= explosionHalfSizes.Length && spots <= explosionIntensities.Length);
        if (paint)
        {
            // Match the shader's inclusive pixel-center test and maximum light on overlap.
            for (int i = 0; i < spots; i++)
            {
                Vector4 c = explosionCenters[i], h = explosionHalfSizes[i];
                int x0 = Mathf.Max(0, Mathf.CeilToInt((c.x - h.x) * ppu - left - .5f));
                int x1 = Mathf.Min(width - 1, Mathf.FloorToInt((c.x + h.x) * ppu - left - .5f));
                if (x1 < x0) continue;
                int y0 = Mathf.Max(0, Mathf.CeilToInt((c.y - h.y) * ppu - bottom - .5f));
                int y1 = Mathf.Min(height - 1, Mathf.FloorToInt((c.y + h.y) * ppu - bottom - .5f));
                byte light = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(explosionIntensities[i]));
                for (int y = y0; y <= y1; y++)
                {
                    int start = y * width + x0;
                    if (light == 255) System.Array.Fill(coverage, light, start, x1 - x0 + 1);
                    else for (int j = start; j <= y * width + x1; j++)
                        if (coverage[j] < light) coverage[j] = light;
                }
            }
            runtimeMaterial.EnableKeyword("ROOM_COVERAGE_ONLY");
        }
        else runtimeMaterial.DisableKeyword("ROOM_COVERAGE_ONLY");
        lightMask.LoadRawTextureData(coverage);
        lightMask.Apply(false, false);
        runtimeMaterial.SetTexture(MaskId, lightMask);
        runtimeMaterial.SetVector(MaskRectId, new Vector4(left, bottom, 1f / width, 1f / height));
    }

    private void UpdateGeometry()
    {
        Transform output = overlayRenderer.transform;
        // Follow the authored collider, including its offset, without relying on the active camera.
        if (output.parent != roomBounds.transform) output.SetParent(roomBounds.transform, false);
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
        RenderPipelineManager.beginCameraRendering -= HideCoveredSources;
        RenderPipelineManager.endCameraRendering -= RestoreCoveredSources;
        RestoreCoveredSources(default, maskCamera);
        canOcclude = false;
        System.Array.Clear(lightOwners, 0, lightOwners.Length);
        if (overlayRenderer != null) overlayRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        if (overlayRenderer != null) Destroy(overlayRenderer.gameObject);
        if (lightMask) Destroy(lightMask);
        if (shadowMesh) Destroy(shadowMesh);
        if (mesh != null) Destroy(mesh);
    }
}
