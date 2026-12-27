using UnityEngine;
using UnityEngine.Tilemaps;

[CreateAssetMenu(fileName = "New Animated Tile", menuName = "Tiles/Animated Tile")]
public class AnimatedTile : TileBase
{
    public Sprite[] m_AnimatedSprites;

    public float m_MinSpeed = 1f;
    public float m_MaxSpeed = 1f;

    public float m_AnimationStartTime;

    public bool UseSpecifiedTime = false;
    [Min(0.01f)]
    public float SpecifiedTime = 0.25f;

    public Tile.ColliderType m_TileColliderType = Tile.ColliderType.Sprite;

    [Tooltip("Above zero, the tile rests on its first sprite and moves at random moments. Tiles of the same group move together.")]
    [Min(0)] public int m_RestGroup;

    const int RestFrames = 240, ShortestRest = 35, LongestRest = 95;
    static readonly int restSalt = System.Environment.TickCount;
    [System.NonSerialized] Sprite[] rested;

    // The sprites after the opening rest are one movement. The loop repeats it a few times, never at a regular pace.
    // This is only art: it has its own generator, so gameplay rolls stay the same on every peer.
    internal static Sprite[] RestedSprites(Sprite[] sprites, int seed)
    {
        int first = 0;
        while (first < sprites.Length && sprites[first] == sprites[0]) first++;
        int length = sprites.Length - first;
        if (length == 0) return sprites;
        var result = new Sprite[RestFrames];
        System.Array.Fill(result, sprites[0]);
        var random = new System.Random(seed);
        for (int at = random.Next(ShortestRest / 2, LongestRest); at + length <= RestFrames; at += length + random.Next(ShortestRest, LongestRest))
            System.Array.Copy(sprites, first, result, at, length);
        return result;
    }

    // A scene keeps the animation it was saved with, so the tile asks for its own when the game starts.
    public override bool StartUp(Vector3Int position, ITilemap tilemap, GameObject go)
    {
        if (m_RestGroup > 0 && Application.isPlaying) tilemap.RefreshTile(position);
        return base.StartUp(position, tilemap, go);
    }

    public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData tileData)
    {
        tileData.sprite = (m_AnimatedSprites != null && m_AnimatedSprites.Length > 0)
            ? m_AnimatedSprites[0]
            : null;

        tileData.colliderType = m_TileColliderType;
    }

    public override bool GetTileAnimationData(Vector3Int position, ITilemap tilemap, ref TileAnimationData tileAnimationData)
    {
        if (m_AnimatedSprites == null || m_AnimatedSprites.Length == 0)
            return false;

        tileAnimationData.animatedSprites = m_RestGroup > 0 && Application.isPlaying
            ? rested ??= RestedSprites(m_AnimatedSprites, unchecked(restSalt + m_RestGroup * 7919))
            : m_AnimatedSprites;

        if (UseSpecifiedTime && SpecifiedTime > 0f)
        {
            float speed = m_AnimatedSprites.Length / SpecifiedTime;
            tileAnimationData.animationSpeed = speed;
        }
        else
        {
            // Pure clients present approved frames; querying a tile must not draw gameplay RNG.
            tileAnimationData.animationSpeed = m_RestGroup > 0 || Assets.Scripts.Netcode.NetSync.Mode == Assets.Scripts.Netcode.NetSync.NetMode.Client
                ? m_MinSpeed : Random.Range(m_MinSpeed, m_MaxSpeed);
        }

        tileAnimationData.animationStartTime = m_AnimationStartTime;

        return true;
    }
}