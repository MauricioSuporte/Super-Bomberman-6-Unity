using Assets.Scripts.Explosions;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using Kind = Assets.Scripts.Explosions.BoilerPowderTrailIgniterPrefab.PowderTileKind;
using Entry = Assets.Scripts.Explosions.BoilerPowderTrailIgniterPrefab.PowderTileEntry;

public sealed class BattleMode18BoilerController : MonoBehaviour
{
    internal const byte Doors = 11, Warning = 12, Fire = 13;
    [SerializeField] TileBase[] body;
    [SerializeField] TileBase[] rails;
    [SerializeField] TileBase socket;

    internal static Kind Segment(int variant, int x, int y)
    {
        var map = BattleArenaLayout.BoilerRoom[variant];
        char cell = map[y][x];
        bool Joins(int a, int b) => a >= 0 && b >= 0 && a < 13 && b < 11 &&
            Mathf.Abs(map[b][a] - cell) == 1;
        bool left = Joins(x - 1, y), right = Joins(x + 1, y);
        bool up = Joins(x, y - 1), down = Joins(x, y + 1);
        // A vertical endpoint turns into the adjacent boiler casing.
        if (!left && !right && up != down)
        {
            left = BattleArenaLayout.IsWall(variant, x - 1, y, 18);
            right = BattleArenaLayout.IsWall(variant, x + 1, y, 18);
        }
        if (!left && !right) return Kind.Vertical;
        if (up) return left ? Kind.CurveUpLeft : Kind.CurveUpRight;
        if (down) return left ? Kind.CurveDownLeft : Kind.CurveDownRight;
        return Kind.Horizontal;
    }

    internal static int Preview(int variant, int x, int y) => Segment(variant, x, y) switch
    {
        Kind.Horizontal => 0,
        Kind.Vertical => 2,
        Kind.CurveDownLeft => 5,
        Kind.CurveDownRight => 4,
        Kind.CurveUpLeft => 6,
        _ => 7
    };

    internal void Configure(int variant, Vector3Int origin, Tilemap walls, Tilemap floor)
    {
        var vents = new List<Vector3Int>(2);
        var route = new List<Entry>();
        var map = BattleArenaLayout.BoilerRoom[variant];
        var custom = variant == BattleArenaLayout.Custom ? CustomArena.Layout : null;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            var cell = origin + new Vector3Int(x, -y, 0);
            char marker = map[y][x];
            if (marker == 'O')
            {
                vents.Add(cell + Vector3Int.up * 3);
                for (int j = 0; j < 9; j++)
                    walls.SetTile(cell + new Vector3Int(j % 3 - 1, 2 - j / 3, 0), body[j]);
            }
            else if (marker == '!') floor.SetTile(cell, socket);
            else if (custom != null) continue;
            else if (marker is >= 'a' and <= 'z')
            {
                var kind = Segment(variant, x, y);
                floor.SetTile(cell, rails[(int)kind]);
                int index = marker - 'a';
                while (route.Count <= index) route.Add(default);
                route[index] = new Entry { x = cell.x, y = cell.y, kind = kind };
            }
        }
        int[] steps = null;
        if (custom != null)
        {
            // A created stage may have one fuse for each boiler. All of them start together.
            var order = new List<int>();
            for (int step = 0; step < 26; step++)
                foreach (var fuse in custom.Fuses)
                {
                    if (step >= fuse.Count) continue;
                    var at = fuse[step];
                    var cell = origin + new Vector3Int(at.x, -at.y, 0);
                    var kind = StagePainter.Fuse(custom, at.x, at.y);
                    floor.SetTile(cell, rails[(int)kind]);
                    route.Add(new Entry { x = cell.x, y = cell.y, kind = kind });
                    order.Add(step);
                }
            steps = order.ToArray();
        }
        GetComponent<BoilerPowderTrailIgniterPrefab>().ConfigureArena(route, vents, steps);
    }

    // Draw just the open mouth above bombs and blasts. Leave the wall collider
    // and the rest of the arena in their original layers.
    internal void CoverDoor(Tilemap walls, Vector3Int cell, Tile tile)
    {
        // Bombs and blasts use order 3, riders start at 4. The renderer sorts
        // equal orders by Y, so offset only the group pivot towards the camera.
        var group = new GameObject("Boiler opening").AddComponent<UnityEngine.Rendering.SortingGroup>();
        group.transform.SetParent(walls.transform, false);
        group.transform.position = walls.GetCellCenterWorld(cell) + Vector3.down;
        group.sortingLayerID = walls.GetComponent<TilemapRenderer>().sortingLayerID;
        group.sortingOrder = 3;
        var cover = new GameObject("Door sprite").AddComponent<SpriteRenderer>();
        cover.transform.SetParent(group.transform, false);
        cover.transform.localPosition = Vector3.up;
        cover.sprite = tile.sprite;
        StartCoroutine(RemoveWhenReplaced());

        System.Collections.IEnumerator RemoveWhenReplaced()
        {
            while (walls && walls.GetTile(cell) == tile)
                yield return null;
            if (group) Destroy(group.gameObject);
        }
    }

    internal void Alarm() => GetComponent<BoilerPowderTrailIgniterPrefab>().Flash();

    internal void Present(byte kind, Vector3Int[] smothered)
    {
        if (kind == Doors) GetComponent<BoilerTriggerGroundTileHandler>().PresentDoors();
        else GetComponent<BoilerPowderTrailIgniterPrefab>().PresentArena(kind, smothered);
    }
}
