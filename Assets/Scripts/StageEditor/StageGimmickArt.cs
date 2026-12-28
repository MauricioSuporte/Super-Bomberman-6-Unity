using UnityEngine;
using UnityEngine.Tilemaps;

// How every gimmick looks in the editor. The arrays keep the order of the arena palettes.
public sealed class StageGimmickArt : ScriptableObject
{
    public TileBase[] belts, sands, powder, ice, arrows, portals, bushOpen, bushClosed, rails, lights, magnets;
    public TileBase[] boiler, fuse, volcano, coral, wheels, pyramid, barrel, igloo;
    public TileBase beltReverse, beltSpeed, spring, dynamite, powerGround, grate, socket, tunnel, fragile, push, hole, pole, explosive, rocketBlock;
    public Sprite geyser, cart, shock, torch, penguin, roof, snowball, springboard;
    public Material eyes; // What still shows of an enemy in the dark.
    public Sprite[] currents, spinners;
    public Sprite[] drawings, miniatures; // Larger art, and the same art in one cell for small pictures.

    static StageGimmickArt instance;
    public static StageGimmickArt Get() => instance ? instance : instance = Resources.Load<StageGimmickArt>("StageEditor/Gimmick Art");
}
