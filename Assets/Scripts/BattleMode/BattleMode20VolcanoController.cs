using StageAssets;
using UnityEngine;
using UnityEngine.Tilemaps;

public sealed class BattleMode20VolcanoController : MonoBehaviour
{
    internal const byte Wake = 14, Launch = 15;
    [SerializeField] TileBase[] mountain;
    [SerializeField] Stage32VolcanoEyesAnimator[] vents;

    internal void Configure(int variant, Vector3Int origin, Tilemap walls, Tilemap floor)
    {
        int index = 0;
        var layout = BattleArenaLayout.VolcanoField[variant];
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            if (layout[y][x] != 'O') continue;
            var center = origin + new Vector3Int(x, -y, 0);
            for (int j = 0; j < mountain.Length; j++)
                walls.SetTile(center + new Vector3Int(j % 3 - 1, 1 - j / 3, 0), mountain[j]);

            var vent = vents[index];
            vent.ConfigureArena(index, floor, center);
            vent.gameObject.SetActive(true);
            index++;
        }
        while (index < vents.Length) vents[index++].gameObject.SetActive(false);
    }

    internal void Present(int index, byte kind, Vector3Int target)
    {
        if (index >= 0 && index < vents.Length && vents[index].isActiveAndEnabled)
            vents[index].PresentArena(kind, target);
    }
}
