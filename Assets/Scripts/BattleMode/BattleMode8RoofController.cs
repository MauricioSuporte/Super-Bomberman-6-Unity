using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using Assets.Scripts.Netcode;

[DisallowMultipleComponent]
public sealed partial class BattleMode8RoofController : MonoBehaviour
{
    const string BattleMode8SceneName = "BattleMode_8";

    [System.Serializable]
    public struct RoofTileSwap
    {
        public TileBase closedTile;
        public TileBase openTile;
    }

    [Header("Tilemap")]
    [SerializeField] private Tilemap roofTilemap;

    [Header("Tiles")]
    [SerializeField] private RoofTileSwap[] roofTiles;

    internal void ConfigureArena(int variant, Vector3Int origin)
    {
        ResolveReferences();
        if (!roofTilemap || roofTiles == null || roofTiles.Length != 9) return;

        roofTilemap.ClearAllTiles();
        networkRoofCells.Clear();
        for (int y = 1; y < 10; y++)
        for (int x = 1; x < 12; x++)
        {
            if (!BattleArenaLayout.IsBushCenter(variant, x, y)) continue;
            bool open = BattleArenaLayout.HasBushOpening(variant, x, y);
            for (int i = 0; i < roofTiles.Length; i++)
            {
                var cell = origin + new Vector3Int(x + i % 3 - 1, 1 - y - i / 3, 0);
                roofTilemap.SetTile(cell, open ? roofTiles[i].openTile : roofTiles[i].closedTile);
            }
        }
    }

    void Update()
    {
        if (NetSync.Mode == NetSync.NetMode.Client)
            PresentNetworkRoof();
        else if (NetSync.IsServer)
            PublishNetworkRoof();
    }

    void ResolveReferences()
    {
        if (roofTilemap != null)
            return;

        roofTilemap = FindTilemapByName("Roof");
    }

    static bool IsBattleMode8Active()
        => string.Equals(SceneManager.GetActiveScene().name, BattleMode8SceneName, System.StringComparison.Ordinal);

    static Tilemap FindTilemapByName(string tilemapName)
    {
        var tilemaps = FindObjectsByType<Tilemap>(FindObjectsInactive.Include);
        for (int i = 0; i < tilemaps.Length; i++)
        {
            if (tilemaps[i] != null && string.Equals(tilemaps[i].name, tilemapName, System.StringComparison.OrdinalIgnoreCase))
                return tilemaps[i];
        }

        return null;
    }
}
