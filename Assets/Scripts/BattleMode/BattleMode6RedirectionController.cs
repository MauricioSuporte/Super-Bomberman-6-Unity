using System.Collections.Generic;
using Assets.Scripts.Netcode;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(GroundTileResolver))]
public sealed class BattleMode6RedirectionController : MonoBehaviour, IGroundTileHandler, IGroundTileBombAtHandler, IGroundTileExplosionHitHandler
{
    public enum ArrowDirection
    {
        Up,
        Down,
        Left,
        Right
    }

    [System.Serializable]
    public struct ArrowCell
    {
        public Vector2Int position;
        public ArrowDirection direction;
    }

    [Header("Tilemaps")]
    [SerializeField] private Tilemap groundTilemap;
    [SerializeField] private Tilemap indestructibleTilemap;
    [SerializeField] private GroundTileResolver groundTileResolver;

    [Header("Arrow Tiles")]
    [SerializeField] private TileBase upTile;
    [SerializeField] private TileBase downTile;
    [SerializeField] private TileBase leftTile;
    [SerializeField] private TileBase rightTile;

    [Header("Arrow Shadow Tiles")]
    [SerializeField] private TileBase upShadowTile;
    [SerializeField] private TileBase downShadowTile;
    [SerializeField] private TileBase leftShadowTile;
    [SerializeField] private TileBase rightShadowTile;

    readonly Dictionary<Vector3Int, ArrowDirection> arrowDirectionsByCell = new();
    readonly List<Vector3Int> turningCells = new();
    readonly HashSet<TileBase> registeredTiles = new();
    int arenaVariant = -1;
    uint revision;
    float nextStateTime;

    public struct ArrowState : NetworkMessage
    {
        public int seed, variant;
        public uint revision, directions;
    }

    void OnEnable()
    {
        ResolveReferences();
        ConfigureArena(BattleArenaLayout.Current(gameObject.scene.name));
        RegisterResolverTiles();
    }

    void OnDisable() => UnregisterResolverTiles();

    internal void ConfigureArena(int variant)
    {
        if (arenaVariant != variant)
        {
            arenaVariant = variant;
            arrowDirectionsByCell.Clear();
            turningCells.Clear();
            revision = 0;
            for (int y = 0; y < 11; y++)
            for (int x = 0; x < 13; x++)
            {
                char tile = BattleArenaLayout.ArrowCell(variant, x, y, BattleArenaLayout.Stage(gameObject.scene.name));
                ArrowDirection direction;
                switch (BattleArenaLayout.ArrowHeading(tile))
                {
                    case '^': direction = ArrowDirection.Up; break;
                    case '>': direction = ArrowDirection.Right; break;
                    case 'v': direction = ArrowDirection.Down; break;
                    case '<': direction = ArrowDirection.Left; break;
                    default: continue;
                }
                var cell = new Vector3Int(x - 7, 4 - y, 0);
                arrowDirectionsByCell.Add(cell, direction);
                if (BattleArenaLayout.TurnsOnBlast(tile)) turningCells.Add(cell);
            }
        }
        foreach (var cell in arrowDirectionsByCell.Keys)
            RefreshArrowTileAt(cell);
    }

    internal static ArrowDirection Clockwise(ArrowDirection direction) => direction switch
    {
        ArrowDirection.Up => ArrowDirection.Right,
        ArrowDirection.Right => ArrowDirection.Down,
        ArrowDirection.Down => ArrowDirection.Left,
        _ => ArrowDirection.Up
    };

    public void OnExplosionHit(BombController source, Vector2 worldPos, Vector3Int cell, TileBase groundTile)
    {
        if (!NetSync.ShouldSimulateLocally || !turningCells.Contains(cell)) return;
        arrowDirectionsByCell[cell] = Clockwise(arrowDirectionsByCell[cell]);
        RefreshArrowTileAt(cell);
        revision++;
        PublishState();
    }

    // Send absolute directions so a late observer never needs to replay explosions.
    void Update()
    {
        if (NetSync.IsServer && revision != 0 && Time.unscaledTime >= nextStateTime)
            PublishState();
    }

    internal uint PackDirections()
    {
        uint bits = 0;
        for (int i = 0; i < turningCells.Count; i++)
            bits |= (uint)arrowDirectionsByCell[turningCells[i]] << (2 * i);
        return bits;
    }

    void PublishState()
    {
        if (!NetSync.IsServer || !NetworkServer.active || NetworkServer.isLoadingScene) return;
        nextStateTime = Time.unscaledTime + 1f;
        NetworkServer.SendToReady(new ArrowState
        {
            seed = SaveSystem.BattleConfigurationData.battleLayoutSeed,
            variant = arenaVariant,
            revision = revision,
            directions = PackDirections()
        });
    }

    internal void ReceiveState(ArrowState state)
    {
        if (NetSync.Mode != NetSync.NetMode.Client || NetworkServer.active ||
            state.variant != arenaVariant || state.seed != SaveSystem.BattleConfigurationData.battleLayoutSeed ||
            !NetworkInputHistory.IsNewer(state.revision, revision)) return;
        revision = state.revision;
        for (int i = 0; i < turningCells.Count; i++)
        {
            var cell = turningCells[i];
            var direction = (ArrowDirection)((state.directions >> (2 * i)) & 3u);
            if (arrowDirectionsByCell[cell] == direction) continue;
            arrowDirectionsByCell[cell] = direction;
            RefreshArrowTileAt(cell);
        }
    }

    public bool TryModifyExplosion(
        BombController source,
        Vector2 worldPos,
        TileBase groundTile,
        ref int radius,
        ref bool pierce)
        => false;

    public bool TryGetRedirection(
        Vector2Int tile,
        out Vector2Int direction)
    {
        if (!arrowDirectionsByCell.TryGetValue(
                ToCell(tile),
                out ArrowDirection arrowDirection))
        {
            direction = Vector2Int.zero;
            return false;
        }

        direction = ToVectorInt(arrowDirection);
        return direction != Vector2Int.zero;
    }

    public void CopyArrowCells(List<ArrowCell> destination)
    {
        if (destination == null)
            return;

        destination.Clear();
        foreach (var pair in arrowDirectionsByCell)
            destination.Add(new ArrowCell { position = (Vector2Int)pair.Key, direction = pair.Value });
    }

    public void OnBombAt(
        BombController source,
        Vector2 worldPos,
        Vector3Int cell,
        TileBase groundTile,
        GameObject bombGo)
    {
        if (!NetSync.ShouldSimulateLocally || !IsBattleMode6Active() || bombGo == null)
            return;

        if (!arrowDirectionsByCell.TryGetValue(cell, out ArrowDirection direction))
            return;

        if (!bombGo.TryGetComponent(out Bomb bomb) || bomb == null || !bomb.IsBeingKicked)
            return;

        bomb.TryRedirectKick(ToVector(direction));
    }

    public void OnIndestructiblePlaced(Vector3Int cell)
    {
        if (!IsBattleMode6Active())
            return;

        Vector3Int below = cell + Vector3Int.down;
        RefreshArrowTileAt(below);
    }

    void RefreshArrowTileAt(Vector3Int cell)
    {
        if (groundTilemap == null || !arrowDirectionsByCell.TryGetValue(cell, out var direction)) return;
        var tile = GetArrowTile(direction, HasIndestructibleAbove(cell));
        if (tile == null) return;
        if (groundTilemap.GetTile(cell) != tile) groundTilemap.SetTile(cell, tile);
        // Tint the full animated tile, including its shadow and every pulse frame.
        groundTilemap.SetColor(cell, turningCells.Contains(cell) ? new Color32(255, 211, 48, 255) : new Color32(255, 255, 255, 255));
    }

    void RegisterResolverTiles()
    {
        ResolveReferences();
        if (groundTileResolver == null)
            return;

        RegisterTile(upTile);
        RegisterTile(downTile);
        RegisterTile(leftTile);
        RegisterTile(rightTile);
        RegisterTile(upShadowTile);
        RegisterTile(downShadowTile);
        RegisterTile(leftShadowTile);
        RegisterTile(rightShadowTile);
    }

    void RegisterTile(TileBase tile)
    {
        if (tile == null || registeredTiles.Contains(tile))
            return;

        groundTileResolver.RegisterRuntimeHandler(tile, this);
        registeredTiles.Add(tile);
    }

    void UnregisterResolverTiles()
    {
        if (groundTileResolver == null)
            return;

        foreach (TileBase tile in registeredTiles)
            groundTileResolver.UnregisterRuntimeHandler(tile, this);

        registeredTiles.Clear();
    }

    void ResolveReferences()
    {
        if (groundTileResolver == null)
            groundTileResolver = GetComponent<GroundTileResolver>();

        if (groundTilemap == null)
        {
            var gm = FrameObjectCache<GameManager>.Any();
            if (gm != null)
            {
                groundTilemap = gm.groundTilemap;
                if (indestructibleTilemap == null)
                    indestructibleTilemap = gm.indestructibleTilemap;
            }
        }

        if (indestructibleTilemap == null)
        {
            var gm = FrameObjectCache<GameManager>.Any();
            if (gm != null)
                indestructibleTilemap = gm.indestructibleTilemap;
        }

        if (groundTilemap == null)
            groundTilemap = FindTilemapByName("ground");

        if (indestructibleTilemap == null)
            indestructibleTilemap = FindTilemapByName("indestruct");
    }

    Tilemap FindTilemapByName(string namePart)
    {
        var tilemaps = FindObjectsByType<Tilemap>(FindObjectsInactive.Exclude);
        for (int i = 0; i < tilemaps.Length; i++)
        {
            Tilemap tm = tilemaps[i];
            if (tm != null && tm.name.ToLowerInvariant().Contains(namePart))
                return tm;
        }

        return null;
    }

    bool HasIndestructibleAbove(Vector3Int cell)
    {
        if (indestructibleTilemap == null)
            return false;

        Vector3Int above = cell + Vector3Int.up;
        return indestructibleTilemap.GetTile(above) != null;
    }

    TileBase GetArrowTile(ArrowDirection direction, bool shadow)
    {
        TileBase shadowTile = direction switch
        {
            ArrowDirection.Up => upShadowTile,
            ArrowDirection.Down => downShadowTile,
            ArrowDirection.Left => leftShadowTile,
            ArrowDirection.Right => rightShadowTile,
            _ => null,
        };

        if (shadow && shadowTile != null)
            return shadowTile;

        return direction switch
        {
            ArrowDirection.Up => upTile,
            ArrowDirection.Down => downTile,
            ArrowDirection.Left => leftTile,
            ArrowDirection.Right => rightTile,
            _ => null,
        };
    }

    static Vector3Int ToCell(Vector2Int position)
        => new(position.x, position.y, 0);

    static Vector2 ToVector(ArrowDirection direction)
    {
        return direction switch
        {
            ArrowDirection.Up => Vector2.up,
            ArrowDirection.Down => Vector2.down,
            ArrowDirection.Left => Vector2.left,
            ArrowDirection.Right => Vector2.right,
            _ => Vector2.zero,
        };
    }

    static Vector2Int ToVectorInt(ArrowDirection direction)
    {
        return direction switch
        {
            ArrowDirection.Up => Vector2Int.up,
            ArrowDirection.Down => Vector2Int.down,
            ArrowDirection.Left => Vector2Int.left,
            ArrowDirection.Right => Vector2Int.right,
            _ => Vector2Int.zero,
        };
    }

    static bool IsBattleMode6Active()
        => BattleArenaLayout.ActiveMechanic(SceneManager.GetActiveScene().name) == 6;
}
