using UnityEngine;
using UnityEngine.Tilemaps;

// The tiles one stage lends to the editor. Loaded from Resources only when a
// custom stage uses them, so a match never pays for the whole palette.
public sealed class StageTheme : ScriptableObject
{
    public TileBase ground, wall, block;
    public TileBase otherWall; // Takes turns with the first one.
    public TileBase wallFoot, otherWallFoot; // This floor just below each wall.
    public Destructible breakEffect;
}
