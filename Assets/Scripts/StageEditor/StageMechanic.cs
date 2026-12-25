using UnityEngine;
using UnityEngine.Tilemaps;

// Root of a gimmick prefab. Holds the tiles that the original arena kept in its scene.
public sealed class StageMechanic : MonoBehaviour
{
    public TileBase[] tiles;
    public Sprite[] sprites;
}
