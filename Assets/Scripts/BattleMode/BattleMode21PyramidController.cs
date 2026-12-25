using System.Collections.Generic;
using StageAssets;
using UnityEngine;
using UnityEngine.Tilemaps;

// Builds the 3-4 pyramids, their worms and the quicksand from the shared layout.
// The authority picks and applies every bite. Clients only show it.
public sealed class BattleMode21PyramidController : MonoBehaviour
{
    internal const byte Bite = 16;

    [SerializeField] TileBase pillar;
    [SerializeField] TileBase pillarShadow;
    [SerializeField] TileBase[] pyramid;
    [SerializeField] TileBase[] pyramidShadows;
    [SerializeField] TileBase[] edges; // Top, top right corner, right.
    [SerializeField] TileBase[] quicksand; // Same order as BattleArenaLayout.ReefFlows.
    [SerializeField] BattleMode5ConveyorController belts;

    // Custom stages move the sand with the same motor as their belts.
    internal void UseBelts(BattleMode5ConveyorController shared)
    {
        belts = shared;
        if (belts) belts.UseQuicksand(quicksand);
    }

    readonly List<Stage34BigWormHazard> worms = new();
    Vector3Int origin;
    Tilemap walls;
    int variant;

    internal BattleMode5ConveyorController Belts => belts;

    internal void Configure(int layout, Vector3Int corner, Tilemap wallMap, Tilemap blocks, Tilemap floor)
    {
        variant = layout;
        origin = corner;
        walls = wallMap;
        foreach (var worm in worms) if (worm) Destroy(worm.gameObject);
        worms.Clear();

        // Custom stages paint their own floor and pillars.
        bool custom = variant == BattleArenaLayout.Custom;
        for (int y = 0; y < 11 && !custom; y++)
        for (int x = 0; x < 13; x++)
        {
            var cell = origin + new Vector3Int(x, -y, 0);
            if (y == 0) floor.SetTile(cell, edges[x == 12 ? 1 : 0]);
            else if (x == 12) floor.SetTile(cell, edges[2]);
            if (BattleArenaLayout.IsWall(variant, x, y, 21))
            {
                walls.SetTile(cell, pillar);
                if (y < 10 && !BattleArenaLayout.IsWall(variant, x, y + 1, 21))
                    floor.SetTile(cell + Vector3Int.down, pillarShadow);
            }
        }

        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            var cell = origin + new Vector3Int(x, -y, 0);
            int flow = BattleArenaLayout.ReefFlows.IndexOf(BattleArenaLayout.PyramidField[variant][y][x]);
            if (flow >= 0) floor.SetTile(cell, quicksand[flow]);
            if (BattleArenaLayout.PyramidField[variant][y][x] != 'W') continue;

            for (int i = 0; i < pyramid.Length; i++)
                walls.SetTile(cell + new Vector3Int(i % 3 - 1, 1 - i / 3, 0), pyramid[i]);
            for (int i = 0; i < pyramidShadows.Length && !custom; i++)
                if (y < 9 && BattleArenaLayout.PyramidFlow(variant, x + i - 1, y + 2) == '.')
                    floor.SetTile(cell + new Vector3Int(i - 1, -2, 0), pyramidShadows[i]);

            var worm = new GameObject($"Pyramid Worm {worms.Count}");
            worm.SetActive(false);
            worm.transform.SetParent(transform, false);
            var hazard = worm.AddComponent<Stage34BigWormHazard>();
            hazard.ConfigureArena(worms.Count, floor.GetCellCenterWorld(cell), walls, blocks);
            worms.Add(hazard);
            worm.SetActive(true);
        }

        if (!custom) belts.ConfigureArenaTiles(floor, blocks, walls);
    }

    // '.' means floor that does not move. Sand under a fallen wall no longer flows.
    internal char Flow(Vector2Int tile)
    {
        if (!walls) return '.';
        var cell = walls.WorldToCell((Vector2)tile);
        char symbol = BattleArenaLayout.PyramidFlow(variant, cell.x - origin.x, origin.y - cell.y);
        return symbol != '.' && walls.HasTile(cell) ? '.' : symbol;
    }

    internal void Present(int worm, int point)
    {
        if (worm >= 0 && worm < worms.Count && worms[worm].isActiveAndEnabled) worms[worm].PresentArena(point);
    }
}
