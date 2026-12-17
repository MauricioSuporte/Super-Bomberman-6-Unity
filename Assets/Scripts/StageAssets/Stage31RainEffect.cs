using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace StageAssets
{
    /// <summary>
    /// Cosmetic, peer-local rain for Stage 3-1. Pixel-perfect streaks fall
    /// diagonally (top-right to bottom-left) inside the visible room, and a
    /// small ripple plays when a drop lands on a free water ground tile.
    /// It owns no gameplay state, uses its own RNG (never UnityEngine.Random)
    /// and is disabled on headless/dedicated servers, so offline, host and
    /// clients all render it independently from their presented world.
    /// Every sprite comes from one runtime atlas and a fixed renderer pool,
    /// keeping the per-frame cost flat for weaker devices.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Stage31RainEffect : MonoBehaviour
    {
        private const float PixelsPerUnit = 16f;

        // Drop streak, 4x8, slope 1:2. Head is the bottom-left pixel ('#').
        private static readonly string[] DropArt =
        {
            "...:",
            "...+",
            "..+.",
            "..#.",
            ".#..",
            ".#..",
            "#...",
            "#...",
        };

        // Water ripple, 7x5 per frame. Impact pixel is column 3, row 1 from the bottom.
        private static readonly string[][] SplashArt =
        {
            new[] { ".......", ".......", "...#...", "..#.#..", "......." },
            new[] { "..#.#..", ".......", ".#...#.", "..###..", "......." },
            new[] { ".......", ".......", "..+++..", ".+...+.", "..+++.." },
            new[] { ".......", ".......", ".::.::.", ":.....:", ".::.::." },
        };

        [Header("Area (rooms 1-3)")]
        [Tooltip("Rain only spawns while the active camera is inside one of these bounds, clipped to it.")]
        [SerializeField] private Collider2D[] rainAreas = System.Array.Empty<Collider2D>();

        [Header("Water splash")]
        [SerializeField] private Tilemap groundTilemap;
        [SerializeField] private TileBase waterGroundTile;
        [Tooltip("A tile in any of these tilemaps covers the water (destructibles, indestructibles, walls, roof).")]
        [SerializeField] private Tilemap[] coveringTilemaps = System.Array.Empty<Tilemap>();
        [Tooltip("Sprites under these roots (e.g. the bridge) cover the water below them.")]
        [SerializeField] private Transform[] coveringRoots = System.Array.Empty<Transform>();
        [Tooltip("Colliders on these layers occupy a tile. Stage-layer triggers and tilemap colliders are ignored.")]
        [SerializeField] private LayerMask occupantLayers;

        [Header("Rendering")]
        [SerializeField] private string sortingLayerName = "Default";
        [SerializeField] private int dropSortingOrder = 20;
        [SerializeField] private int splashSortingOrder = 0;
        [SerializeField] private Color dropColor = new(0.90f, 0.96f, 1f, 0.95f);
        [SerializeField] private Color splashColor = new(0.88f, 0.96f, 1f, 0.9f);

        [Header("Rain")]
        [SerializeField, Min(0f)] private float dropsPerSecond = 36f;
        [SerializeField, Min(1)] private int maxDrops = 48;
        [SerializeField, Min(1)] private int maxSplashes = 12;
        [SerializeField, Min(1f)] private float fallPixelsPerSecond = 240f;
        [SerializeField] private Vector2Int fallPixelRange = new(40, 120);
        [SerializeField, Min(0.01f)] private float splashFrameSeconds = 0.06f;

        private struct Drop
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public int StartX, StartY, FallPixels;
            public float Age;
            public bool Active;
        }

        private struct Splash
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public float Age;
            public int Frame;
            public bool Active;
        }

        private readonly System.Random random = new();
        private readonly Collider2D[] overlapBuffer = new Collider2D[8];
        private readonly List<SpriteRenderer> coveringRenderers = new();
        private Drop[] drops;
        private Splash[] splashes;
        private Sprite dropSprite;
        private Sprite[] splashSprites;
        private Texture2D atlas;
        private Camera[] cameras = System.Array.Empty<Camera>();
        private ContactFilter2D occupantFilter;
        private int stageLayer;
        private float spawnBudget;
        private bool initialized;

        private void Reset()
        {
            occupantLayers = LayerMask.GetMask("Player", "Bomb", "Explosion", "Item", "Enemy", "Projectile", "Louie", "Stage");
        }

        private void Start()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                enabled = false;
                return;
            }

            BuildSprites();
            BuildPools();
            CacheSceneReferences();
            initialized = true;
        }

        private void OnDisable()
        {
            if (!initialized)
                return;

            for (int i = 0; i < drops.Length; i++)
                Deactivate(ref drops[i]);
            for (int i = 0; i < splashes.Length; i++)
                Deactivate(ref splashes[i]);
        }

        private void OnDestroy()
        {
            if (atlas != null)
                Destroy(atlas);
        }

        private void Update()
        {
            if (!initialized)
                return;

            // Unscaled on purpose: the rain is ambient and keeps falling during the
            // stage intro and the pause menu, which both set Time.timeScale to 0.
            // Clamped so a hitch or a focus loss does not teleport every drop.
            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (deltaTime <= 0f)
                return;

            UpdateDrops(deltaTime);
            UpdateSplashes(deltaTime);

            if (TryGetRainRect(out RectInt pixelRect))
            {
                spawnBudget = Mathf.Min(spawnBudget + dropsPerSecond * deltaTime, maxDrops);
                while (spawnBudget >= 1f)
                {
                    spawnBudget -= 1f;
                    if (!TrySpawnDrop(pixelRect))
                    {
                        spawnBudget = 0f;
                        break;
                    }
                }
            }
            else
            {
                spawnBudget = 0f;
            }
        }

        private void UpdateDrops(float deltaTime)
        {
            for (int i = 0; i < drops.Length; i++)
            {
                ref Drop drop = ref drops[i];
                if (!drop.Active)
                    continue;

                drop.Age += deltaTime;
                int fallen = Mathf.Min(drop.FallPixels, Mathf.FloorToInt(drop.Age * fallPixelsPerSecond));
                int x = drop.StartX - fallen / 2;
                int y = drop.StartY - fallen;
                drop.Transform.position = PixelToWorld(x, y);

                if (fallen < drop.FallPixels)
                    continue;

                Deactivate(ref drop);
                Vector2 landing = new((x + 0.5f) / PixelsPerUnit, (y + 0.5f) / PixelsPerUnit);
                if (CanSplashAt(landing))
                    SpawnSplash(x, y);
            }
        }

        private void UpdateSplashes(float deltaTime)
        {
            for (int i = 0; i < splashes.Length; i++)
            {
                ref Splash splash = ref splashes[i];
                if (!splash.Active)
                    continue;

                splash.Age += deltaTime;
                int frame = Mathf.FloorToInt(splash.Age / splashFrameSeconds);
                if (frame >= splashSprites.Length)
                {
                    Deactivate(ref splash);
                    continue;
                }

                if (frame != splash.Frame)
                {
                    splash.Frame = frame;
                    splash.Renderer.sprite = splashSprites[frame];
                }
            }
        }

        private bool TrySpawnDrop(RectInt pixelRect)
        {
            for (int i = 0; i < drops.Length; i++)
            {
                ref Drop drop = ref drops[i];
                if (drop.Active)
                    continue;

                int min = Mathf.Max(2, fallPixelRange.x);
                int max = Mathf.Max(min, fallPixelRange.y);
                int fall = random.Next(min, max + 1) & ~1; // even, so the 1:2 path ends on a whole pixel
                int landX = random.Next(pixelRect.xMin, pixelRect.xMax);
                int landY = random.Next(pixelRect.yMin, pixelRect.yMax);

                drop.StartX = landX + fall / 2;
                drop.StartY = landY + fall;
                drop.FallPixels = fall;
                drop.Age = 0f;
                drop.Active = true;
                drop.Transform.position = PixelToWorld(drop.StartX, drop.StartY);
                drop.Renderer.forceRenderingOff = false;
                drop.Renderer.enabled = true;
#if SB6_PORTMASTER_FPS
                PortMasterSceneFps.ObservedEffects |= PortMasterSceneFps.Effect.Rain;
#endif
                return true;
            }

            return false;
        }

        private void SpawnSplash(int x, int y)
        {
            for (int i = 0; i < splashes.Length; i++)
            {
                ref Splash splash = ref splashes[i];
                if (splash.Active)
                    continue;

                splash.Age = 0f;
                splash.Frame = 0;
                splash.Active = true;
                splash.Renderer.sprite = splashSprites[0];
                splash.Transform.position = PixelToWorld(x, y);
                splash.Renderer.forceRenderingOff = false;
                splash.Renderer.enabled = true;
                return;
            }
        }

        private bool CanSplashAt(Vector2 world)
        {
            if (groundTilemap == null || waterGroundTile == null)
                return false;

            Vector3Int cell = groundTilemap.WorldToCell(world);
            if (groundTilemap.GetTile(cell) != waterGroundTile)
                return false;

            Vector3 center = groundTilemap.GetCellCenterWorld(cell);
            for (int i = 0; i < coveringTilemaps.Length; i++)
            {
                Tilemap tilemap = coveringTilemaps[i];
                if (tilemap != null && tilemap.isActiveAndEnabled && tilemap.HasTile(tilemap.WorldToCell(center)))
                    return false;
            }

            for (int i = 0; i < coveringRenderers.Count; i++)
            {
                SpriteRenderer renderer = coveringRenderers[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    continue;

                Bounds bounds = renderer.bounds;
                if (center.x >= bounds.min.x && center.x <= bounds.max.x && center.y >= bounds.min.y && center.y <= bounds.max.y)
                    return false;
            }

            Vector2 size = (Vector2)groundTilemap.layoutGrid.cellSize * 0.9f;
            int count = Physics2D.OverlapBox(center, size, 0f, occupantFilter, overlapBuffer);
            for (int i = 0; i < count; i++)
            {
                Collider2D hit = overlapBuffer[i];
                if (hit == null)
                    continue;
                if (hit.gameObject.layer == stageLayer &&
                    (hit.isTrigger || hit is TilemapCollider2D || hit is CompositeCollider2D))
                    continue;
                return false;
            }

            return true;
        }

        private bool TryGetRainRect(out RectInt pixelRect)
        {
            pixelRect = default;
            Camera camera = FindActiveCamera();
            if (camera == null)
                return false;

            float halfHeight = camera.orthographicSize;
            float halfWidth = halfHeight * camera.aspect;
            Vector2 center = camera.transform.position;
            Rect view = Rect.MinMaxRect(center.x - halfWidth, center.y - halfHeight, center.x + halfWidth, center.y + halfHeight);

            if (rainAreas != null && rainAreas.Length > 0)
            {
                Bounds bounds = default;
                bool found = false;
                for (int i = 0; i < rainAreas.Length; i++)
                {
                    var area = rainAreas[i];
                    if (area == null || !area.gameObject.activeInHierarchy) continue;
                    // Pure clients disable scene physics, including the rain rectangles.
                    bounds = CameraFollowClamp2D.ReadFollowBounds(area);
                    if (area.enabled ? area.OverlapPoint(center) :
                        area is BoxCollider2D && bounds.Contains(new Vector3(center.x, center.y, bounds.center.z)))
                    {
                        found = true;
                        break;
                    }
                }

                if (!found)
                    return false;

                view = Rect.MinMaxRect(
                    Mathf.Max(view.xMin, bounds.min.x), Mathf.Max(view.yMin, bounds.min.y),
                    Mathf.Min(view.xMax, bounds.max.x), Mathf.Min(view.yMax, bounds.max.y));
            }

            int xMin = Mathf.CeilToInt(view.xMin * PixelsPerUnit);
            int yMin = Mathf.CeilToInt(view.yMin * PixelsPerUnit);
            int xMax = Mathf.FloorToInt(view.xMax * PixelsPerUnit);
            int yMax = Mathf.FloorToInt(view.yMax * PixelsPerUnit);
            if (xMax <= xMin || yMax <= yMin)
                return false;

            pixelRect = new RectInt(xMin, yMin, xMax - xMin, yMax - yMin);
            return true;
        }

        private Camera FindActiveCamera()
        {
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < cameras.Length; i++)
                {
                    Camera camera = cameras[i];
                    if (camera != null && camera.isActiveAndEnabled && camera.orthographic &&
                        camera.targetTexture == null && (camera.cullingMask & (1 << gameObject.layer)) != 0)
                        return camera;
                }

                if (pass == 0)
                    cameras = FindObjectsByType<Camera>();
            }

            return null;
        }

        private void CacheSceneReferences()
        {
            stageLayer = LayerMask.NameToLayer("Stage");
            occupantFilter = new ContactFilter2D { useTriggers = true };
            occupantFilter.SetLayerMask(occupantLayers);
            cameras = FindObjectsByType<Camera>();

            coveringRenderers.Clear();
            for (int i = 0; i < coveringRoots.Length; i++)
                if (coveringRoots[i] != null)
                    coveringRoots[i].GetComponentsInChildren(true, coveringRenderers);
        }

        private void BuildPools()
        {
            drops = new Drop[maxDrops];
            for (int i = 0; i < drops.Length; i++)
            {
                SpriteRenderer renderer = CreateRenderer($"Rain Drop {i:00}", dropSprite, dropSortingOrder);
                drops[i] = new Drop { Transform = renderer.transform, Renderer = renderer };
            }

            splashes = new Splash[maxSplashes];
            for (int i = 0; i < splashes.Length; i++)
            {
                SpriteRenderer renderer = CreateRenderer($"Rain Splash {i:00}", splashSprites[0], splashSortingOrder);
                splashes[i] = new Splash { Transform = renderer.transform, Renderer = renderer };
            }
        }

        private SpriteRenderer CreateRenderer(string objectName, Sprite sprite, int sortingOrder)
        {
            GameObject child = new(objectName);
            child.layer = gameObject.layer;
            child.transform.SetParent(transform, false);
            SpriteRenderer renderer = child.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingLayerName = sortingLayerName;
            renderer.sortingOrder = sortingOrder;
            renderer.enabled = false;
            return renderer;
        }

        private void BuildSprites()
        {
            // One shared atlas so every drop and splash batches together.
            const int splashWidth = 7, splashHeight = 5, dropWidth = 4, dropHeight = 8;
            int width = dropWidth + 1 + SplashArt.Length * (splashWidth + 1);
            int height = dropHeight;

            atlas = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "Stage31RainAtlas",
            };
            atlas.SetPixels32(new Color32[width * height]);

            Paint(DropArt, 0, dropColor);
            dropSprite = Sprite.Create(atlas, new Rect(0, 0, dropWidth, dropHeight), Vector2.zero,
                PixelsPerUnit, 0, SpriteMeshType.FullRect);

            splashSprites = new Sprite[SplashArt.Length];
            for (int i = 0; i < SplashArt.Length; i++)
            {
                int x = dropWidth + 1 + i * (splashWidth + 1);
                Paint(SplashArt[i], x, splashColor);
                splashSprites[i] = Sprite.Create(atlas, new Rect(x, 0, splashWidth, splashHeight),
                    new Vector2(3f / splashWidth, 1f / splashHeight), PixelsPerUnit, 0, SpriteMeshType.FullRect);
            }

            atlas.Apply(false, true);
        }

        private void Paint(string[] art, int originX, Color color)
        {
            int rows = art.Length;
            for (int row = 0; row < rows; row++)
            {
                string line = art[row];
                for (int column = 0; column < line.Length; column++)
                {
                    float alpha = line[column] switch { '#' => 1f, '+' => 0.7f, ':' => 0.4f, _ => 0f };
                    if (alpha <= 0f)
                        continue;

                    Color pixel = color;
                    pixel.a *= alpha;
                    atlas.SetPixel(originX + column, rows - 1 - row, pixel);
                }
            }
        }

        private static Vector3 PixelToWorld(int x, int y) => new(x / PixelsPerUnit, y / PixelsPerUnit, 0f);

        private static void Deactivate(ref Drop drop)
        {
            drop.Active = false;
            if (drop.Renderer != null)
                drop.Renderer.enabled = false;
        }

        private static void Deactivate(ref Splash splash)
        {
            splash.Active = false;
            if (splash.Renderer != null)
                splash.Renderer.enabled = false;
        }
    }
}
