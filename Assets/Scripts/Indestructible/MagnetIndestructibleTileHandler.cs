using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Assets.Scripts.Netcode;

public sealed partial class MagnetIndestructibleTileHandler : MonoBehaviour, IIndestructibleTileHandler
{
    public readonly struct BombPullPrediction
    {
        public BombPullPrediction(
            Vector2Int sourceTile,
            Vector2Int destinationTile,
            Vector2Int magnetTile,
            Vector2Int facingDirection)
        {
            SourceTile = sourceTile;
            DestinationTile = destinationTile;
            MagnetTile = magnetTile;
            FacingDirection = facingDirection;
        }

        public Vector2Int SourceTile { get; }
        public Vector2Int DestinationTile { get; }
        public Vector2Int MagnetTile { get; }
        public Vector2Int FacingDirection { get; }
    }

    [Header("References")]
    [SerializeField] private Tilemap indestructibleTilemap;
    [SerializeField] private Tilemap destructibleTilemap;

    [Header("Magnet Tiles By Direction")]
    [SerializeField] private TileBase magnetLeft;
    [SerializeField] private TileBase magnetUp;
    [SerializeField] private TileBase magnetRight;
    [SerializeField] private TileBase magnetDown;

    [Header("Pull Settings")]
    [SerializeField] private float scanEverySeconds = 0.10f;
    [SerializeField] private int maxPullDistance = 12;
    [SerializeField] private float tileSize = 1f;
    [SerializeField] private LayerMask obstacleMask;

    [Header("Speed")]
    [SerializeField, Min(0.01f)] private float magnetPullSpeedMultiplier = 1f;

    [Header("What can be pulled")]
    [SerializeField] private LayerMask pullableMask;

    private readonly Dictionary<Vector3Int, int> _dirIndexByCell = new();
    private readonly List<Vector3Int> _magnetCells = new();
    private Coroutine _scanRoutine;

    // COM danger checks ask for the same source tile many times a frame, each walk doing
    // tile reads and physics queries. The world they read only changes with a new frame,
    // a new bomb or a magnet turning, so the answer is kept until one of those happens.
    private readonly Dictionary<Vector2Int, (bool found, BombPullPrediction prediction)> _pullPredictions = new();
    private int _pullPredictionFrame = -1;
    private int _pullPredictionBombs = -1;
    private int _magnetStateVersion;
    private static readonly Collider2D[] OverlapHits = new Collider2D[16];
    private static int s_bombMask = -1;

    public bool TryPredictBombPull(
        Vector2Int sourceTile,
        out BombPullPrediction prediction)
    {
        prediction = default;
        if (!isActiveAndEnabled || indestructibleTilemap == null ||
            (NetSync.Mode == NetSync.NetMode.Client && !networkFieldReady))
            return false;

        int bombs = Bomb.ActiveBombs.Count;
        if (_pullPredictionFrame != Time.frameCount || _pullPredictionBombs != bombs ||
            _pullPredictionVersion != _magnetStateVersion)
        {
            _pullPredictions.Clear();
            _pullPredictionFrame = Time.frameCount;
            _pullPredictionBombs = bombs;
            _pullPredictionVersion = _magnetStateVersion;
        }
        else if (_pullPredictions.TryGetValue(sourceTile, out var cached))
        {
            prediction = cached.prediction;
            return cached.found;
        }

        bool found = PredictBombPull(sourceTile, out prediction);
        _pullPredictions[sourceTile] = (found, prediction);
        return found;
    }

    private int _pullPredictionVersion = -1;

    private bool PredictBombPull(Vector2Int sourceTile, out BombPullPrediction prediction)
    {
        prediction = default;
        Vector3Int sourceCell = new(sourceTile.x, sourceTile.y, 0);
        for (int i = 0; i < _magnetCells.Count; i++)
        {
            Vector3Int magnetCell = _magnetCells[i];
            if (!IsAnyMagnetTile(indestructibleTilemap.GetTile(magnetCell)))
                continue;

            _dirIndexByCell.TryGetValue(magnetCell, out int idx);
            Vector3Int dir = DirFromIndex(idx);
            Vector3Int delta = sourceCell - magnetCell;
            bool aligned =
                (dir.x != 0 && delta.y == 0 && delta.x * dir.x > 0) ||
                (dir.y != 0 && delta.x == 0 && delta.y * dir.y > 0);
            if (!aligned)
                continue;

            int distance = Mathf.Abs(delta.x) + Mathf.Abs(delta.y);
            if (distance < 2 || distance > maxPullDistance)
                continue;

            if (HasIndestructibleBetweenOrAt(magnetCell, sourceCell, dir) ||
                HasDestructibleBetweenOrAt(magnetCell, sourceCell, dir) ||
                HasBombBetween(magnetCell, sourceCell, dir))
            {
                continue;
            }

            prediction = new BombPullPrediction(
                sourceTile,
                new Vector2Int(magnetCell.x + dir.x, magnetCell.y + dir.y),
                new Vector2Int(magnetCell.x, magnetCell.y),
                new Vector2Int(dir.x, dir.y));
            return true;
        }

        return false;
    }

    public bool IsMagnetCell(Vector2Int tile)
    {
        if (indestructibleTilemap == null)
            return false;

        return IsAnyMagnetTile(
            indestructibleTilemap.GetTile(new Vector3Int(tile.x, tile.y, 0)));
    }

    internal void UseMaps(Tilemap walls, Tilemap blocks)
    {
        indestructibleTilemap = walls;
        destructibleTilemap = blocks;
    }

    void Awake()
    {
        if (indestructibleTilemap == null)
            indestructibleTilemap = GetComponentInParent<Tilemap>();

        if (pullableMask.value == 0)
            pullableMask = LayerMask.GetMask("Bomb", "Enemy");

        BuildMagnetListAndResetDirection();
    }

    void OnEnable()
    {
        BuildMagnetListAndResetDirection();

        if (_scanRoutine != null)
            StopCoroutine(_scanRoutine);

        if (NetSync.Mode != NetSync.NetMode.Client) _scanRoutine = StartCoroutine(ScanRoutine());
    }

    void OnDisable()
    {
        if (_scanRoutine != null)
            StopCoroutine(_scanRoutine);

        _scanRoutine = null;
        networkFieldHistory.Clear(); networkFieldReady = false;
    }

    public bool HandleExplosionHit(BombController source, Vector2 hitWorldPos, Vector3Int cell, TileBase tile)
    {
        if (NetSync.Mode == NetSync.NetMode.Client || !IsAnyMagnetTile(tile))
            return false;

        _dirIndexByCell.TryGetValue(cell, out int idx);

        idx = (idx + 1) % 4;
        _dirIndexByCell[cell] = idx;
        _magnetStateVersion++;

        ApplyDirectionTile(cell, idx);
        PublishNetworkField(force: true);
        return true;
    }

    private IEnumerator ScanRoutine()
    {
        if (NetSync.Mode == NetSync.NetMode.Client) yield break;
        var wait = new WaitForSeconds(scanEverySeconds);

        while (true)
        {
            PullPullables();
            yield return wait;
        }
    }

    private void PullPullables()
    {
        if (NetSync.Mode == NetSync.NetMode.Client || GamePauseController.IsPaused) return;
        for (int i = 0; i < _magnetCells.Count; i++)
        {
            Vector3Int magnetCell = _magnetCells[i];

            var currentTile = indestructibleTilemap.GetTile(magnetCell);
            if (!IsAnyMagnetTile(currentTile))
                continue;

            _dirIndexByCell.TryGetValue(magnetCell, out int idx);
            Vector3Int dir = DirFromIndex(idx);

            for (int dist = 2; dist <= maxPullDistance; dist++)
            {
                Vector3Int targetCell = magnetCell + dir * dist;

                if (HasIndestructibleBetweenOrAt(magnetCell, targetCell, dir))
                    break;

                if (HasDestructibleBetweenOrAt(magnetCell, targetCell, dir))
                    break;

                if (HasBombBetween(magnetCell, targetCell, dir))
                    break;

                if (!TryGetPullableAtExactCell(targetCell, out var pullable))
                    continue;

                if (pullable == null || !pullable.CanBeMagnetPulled || pullable.IsBeingMagnetPulled)
                    break;

                int steps = dist - 1;
                Vector2 pullDir = new(-dir.x, -dir.y);

                pullable.StartMagnetPull(
                    pullDir,
                    tileSize,
                    steps,
                    obstacleMask,
                    destructibleTilemap,
                    magnetPullSpeedMultiplier);

                break;
            }
        }
    }

    private bool HasIndestructibleBetweenOrAt(Vector3Int magnetCell, Vector3Int targetCell, Vector3Int dir)
    {
        int distance = Mathf.Abs(targetCell.x - magnetCell.x) + Mathf.Abs(targetCell.y - magnetCell.y);

        for (int step = 1; step <= distance; step++)
        {
            Vector3Int checkCell = magnetCell + dir * step;

            if (HasAnyIndestructibleAt(checkCell))
                return true;
        }

        return false;
    }

    private bool HasDestructibleBetweenOrAt(Vector3Int magnetCell, Vector3Int targetCell, Vector3Int dir)
    {
        if (destructibleTilemap == null)
            return false;

        int distance = Mathf.Abs(targetCell.x - magnetCell.x) + Mathf.Abs(targetCell.y - magnetCell.y);

        for (int step = 1; step <= distance; step++)
        {
            Vector3Int checkCell = magnetCell + dir * step;

            if (destructibleTilemap.GetTile(checkCell) != null)
                return true;
        }

        return false;
    }

    private bool HasBombBetween(Vector3Int magnetCell, Vector3Int targetCell, Vector3Int dir)
    {
        int distance = Mathf.Abs(targetCell.x - magnetCell.x) + Mathf.Abs(targetCell.y - magnetCell.y);

        for (int step = 1; step < distance; step++)
        {
            Vector3Int middleCell = magnetCell + dir * step;

            if (HasBombAtCell(middleCell))
                return true;
        }

        return false;
    }

    private bool HasBombAtCell(Vector3Int cell)
    {
        if (indestructibleTilemap == null)
            return false;

        if (s_bombMask < 0)
            s_bombMask = LayerMask.GetMask("Bomb");
        int bombMask = s_bombMask;
        if (bombMask == 0)
            return false;

        Vector2 world = indestructibleTilemap.GetCellCenterWorld(cell);
        Collider2D[] hits = OverlapCell(world, bombMask, out int hitCount);

        for (int i = 0; i < hitCount; i++)
        {
            var hit = hits[i];
            if (hit == null)
                continue;

            GameObject go = hit.attachedRigidbody != null ? hit.attachedRigidbody.gameObject : hit.gameObject;
            if (go == null)
                continue;

            Vector3Int occupiedCell = GetOccupiedCell(go.transform.position);
            if (occupiedCell == cell)
                return true;

            if (go.TryGetComponent<Bomb>(out var bomb))
            {
                Vector3Int logicalCell = GetOccupiedCell(bomb.GetLogicalPosition());
                if (logicalCell == cell)
                    return true;
            }
        }

        return false;
    }

    private bool TryGetPullableAtExactCell(Vector3Int cell, out IMagnetPullable pullable)
    {
        pullable = null;

        if (indestructibleTilemap == null)
            return false;

        Vector2 world = indestructibleTilemap.GetCellCenterWorld(cell);
        Collider2D[] hits = OverlapCell(world, pullableMask, out int hitCount);

        for (int i = 0; i < hitCount; i++)
        {
            var hit = hits[i];
            if (hit == null)
                continue;

            GameObject go = hit.attachedRigidbody != null ? hit.attachedRigidbody.gameObject : hit.gameObject;
            if (go == null)
                continue;

            if (!go.TryGetComponent<IMagnetPullable>(out var p) || p == null)
                continue;

            Vector3Int occupiedCell = GetOccupiedCell(go.transform.position);

            if (go.TryGetComponent<Bomb>(out var bomb))
                occupiedCell = GetOccupiedCell(bomb.GetLogicalPosition());

            if (occupiedCell != cell)
                continue;

            pullable = p;
            return true;
        }

        return false;
    }

    private Vector3Int GetOccupiedCell(Vector2 worldPos)
    {
        return indestructibleTilemap.WorldToCell(worldPos);
    }

    internal void BuildMagnetListAndResetDirection()
    {
        bool usePaintedDirection = NetSync.Mode == NetSync.NetMode.Client ||
            BattleArenaLayout.Has(gameObject.scene.name, 14);
        _magnetCells.Clear();
        _dirIndexByCell.Clear();
        _magnetStateVersion++;

        if (indestructibleTilemap == null)
            return;

        indestructibleTilemap.CompressBounds();
        var b = indestructibleTilemap.cellBounds;

        for (int y = b.yMin; y < b.yMax; y++)
        {
            for (int x = b.xMin; x < b.xMax; x++)
            {
                var c = new Vector3Int(x, y, 0);
                var t = indestructibleTilemap.GetTile(c);

                if (!IsAnyMagnetTile(t))
                    continue;

                _magnetCells.Add(c);
                _dirIndexByCell[c] = usePaintedDirection ? DirectionIndex(t) : 0;
                if (!usePaintedDirection) ApplyDirectionTile(c, 0);
            }
        }
    }

    private void ApplyDirectionTile(Vector3Int cell, int idx)
    {
        if (indestructibleTilemap == null)
            return;

        indestructibleTilemap.SetTransformMatrix(cell, Matrix4x4.identity);
        indestructibleTilemap.SetTile(cell, GetTileForIndex(idx));
        indestructibleTilemap.RefreshTile(cell);
    }

    internal TileBase GetTileForIndex(int idx)
    {
        return idx switch
        {
            0 => magnetLeft,
            1 => magnetUp,
            2 => magnetRight,
            3 => magnetDown,
            _ => magnetLeft
        };
    }

    // Same colliders as OverlapBoxAll, without a new array per call. A full buffer falls
    // back to the allocating query so no collider is ever missed.
    private static Collider2D[] OverlapCell(Vector2 world, int mask, out int count)
    {
        var filter = new ContactFilter2D { useTriggers = Physics2D.queriesHitTriggers };
        filter.SetLayerMask(mask);
        count = Physics2D.OverlapBox(world, Vector2.one * 0.6f, 0f, filter, OverlapHits);
        if (count < OverlapHits.Length)
            return OverlapHits;
        Collider2D[] all = Physics2D.OverlapBoxAll(world, Vector2.one * 0.6f, 0f, mask);
        count = all.Length;
        return all;
    }

    private bool IsAnyMagnetTile(TileBase tile)
    {
        return tile != null &&
               (tile == magnetLeft || tile == magnetUp || tile == magnetRight || tile == magnetDown);
    }

    private bool HasAnyIndestructibleAt(Vector3Int cell)
    {
        if (indestructibleTilemap == null)
            return false;

        return indestructibleTilemap.GetTile(cell) != null;
    }

    private static Vector3Int DirFromIndex(int idx)
    {
        return idx switch
        {
            0 => Vector3Int.left,
            1 => Vector3Int.up,
            2 => Vector3Int.right,
            3 => Vector3Int.down,
            _ => Vector3Int.left
        };
    }
}
