using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// Builds the 3-3 water cycles, geysers and coral from the shared layout. Every
// peer spawns the same objects. Only the authority moves players with them.
public sealed class BattleMode20ReefController : MonoBehaviour
{
    [SerializeField] TileBase[] pillars;
    [SerializeField] TileBase[] pillarShadows;
    [SerializeField] TileBase[] coral;
    [SerializeField] TileBase wheelCounterClockwise;
    [SerializeField] TileBase wheelClockwise;
    [SerializeField] GameObject[] currents; // Same order as BattleArenaLayout.ReefFlows.
    [SerializeField] GameObject geyser;
    [SerializeField] BoxCollider2D launchBounds;

    readonly List<GameObject> spawned = new();
    readonly List<Vector2Int> devices = new();
    Vector3Int origin;
    Tilemap walls;
    int variant;

    internal void Configure(int layout, Vector3Int corner, Tilemap wallMap, Tilemap floor, TileBase sand)
    {
        variant = layout;
        origin = corner;
        walls = wallMap;
        foreach (var item in spawned) if (item) Destroy(item);
        spawned.Clear();
        devices.Clear();

        var map = BattleArenaLayout.ReefField[variant];
        // Custom stages paint their own floor and pillars.
        for (int y = 0; y < 11 && sand; y++)
        for (int x = 0; x < 13; x++)
        {
            var cell = origin + new Vector3Int(x, -y, 0);
            if (map[y][x] == '#')
            {
                int kind = (x + y) / 2 % 2;
                walls.SetTile(cell, pillars[kind]);
                if (y < 10 && !BattleArenaLayout.IsWall(variant, x, y + 1, 20))
                    floor.SetTile(cell + Vector3Int.down, pillarShadows[kind]);
            }
        }

        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            char symbol = map[y][x];
            var cell = origin + new Vector3Int(x, -y, 0);
            if (symbol == 'C')
                for (int i = 0; i < coral.Length; i++)
                {
                    var part = cell + new Vector3Int(i % 3 - 1, 1 - i / 3, 0);
                    walls.SetTile(part, coral[i]);
                    if (i >= 6 && y < 9 && sand) floor.SetTile(part + Vector3Int.down, sand);
                }

            int flow = BattleArenaLayout.ReefFlows.IndexOf(symbol);
            if (flow < 0 && symbol != 'G') continue;
            var device = Instantiate(flow < 0 ? geyser : currents[flow], floor.GetCellCenterWorld(cell),
                Quaternion.identity, transform);
            device.SetActive(true);
            spawned.Add(device);
            devices.Add(Vector2Int.RoundToInt(device.transform.position));
            if (flow < 0)
            {
                device.GetComponent<SpringLauncher>().ConfigureArena(launchBounds);
                // Above the sand and below the tiles that land in Sudden Death.
                device.GetComponent<SpriteRenderer>().sortingOrder = -1;
                continue;
            }

            // The wheel on the left of the flow turns counterclockwise.
            var step = BattleArenaLayout.ReefStep(symbol);
            var left = new Vector3Int(-step.y, step.x, 0);
            walls.SetTile(cell + left, wheelCounterClockwise);
            walls.SetTile(cell - left, wheelClockwise);
            foreach (var wheel in new[] { cell + left, cell - left })
                if (sand && floor.HasTile(wheel + Vector3Int.down)) floor.SetTile(wheel + Vector3Int.down, sand);
        }
    }

    // '.' means ordinary floor. A device under a fallen wall no longer works.
    internal char Device(Vector2Int tile)
    {
        if (!walls) return '.';
        var cell = walls.WorldToCell((Vector2)tile);
        char symbol = BattleArenaLayout.ReefDevice(variant, cell.x - origin.x, origin.y - cell.y);
        return symbol != '.' && walls.HasTile(cell) ? '.' : symbol;
    }

    internal bool HasDeviceWithin(Vector2Int tile, int steps)
    {
        foreach (var device in devices)
            if (Mathf.Abs(device.x - tile.x) + Mathf.Abs(device.y - tile.y) <= steps) return true;
        return false;
    }

    internal static Vector2Int GeyserLanding(Vector2Int geyser, Vector2Int direction, Vector4 room) =>
        Vector2Int.RoundToInt(PlayerLaunchArc.Wrap(geyser + direction * GeyserLauncherBootstrap.LaunchTiles, true, room, 1f));

    internal Vector4 LaunchRoom => PlayerLaunchArc.Room(launchBounds);
}
