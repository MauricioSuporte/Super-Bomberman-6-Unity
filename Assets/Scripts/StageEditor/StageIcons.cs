using UnityEngine;

// Small pictures for the buttons of the stage creator. One sheet, sixteen per row.
public enum StageIcon
{
    Brush, Eraser, Bucket, Rectangle, Select, Pick, Swap, Turn,
    FlipX, FlipY, Undo, Redo, Play, Menu, Eye, EyeOff,
    Grid, MirrorNone, MirrorSideways, MirrorUpright, MirrorBoth, Save, Plus, Copy,
    Trash, Rename, Share, Up, Down, Left, Right, Check,
    Cross, Warn, Music, Settings, Item, Ground, Wall, Block,
    Gimmick, Start, Rain, Snow, Heat, Sandstorm, Darkness, Underwater,
    Fish, FallingBombs, Tractors, Regrow, WallJump, Dice, Clear, Help,
    Star, Random, Exit, Start1, Start2, Start3, Start4, Start5,
    Start6, Night, Thunder, Wind, Quake, FireGrows, Farewell, ItemRain,
    Enemy, Portal, Boss, Adventure, Bomb, Heart
}

public static class StageIcons
{
    static Sprite[] sprites;

    public static Sprite Get(StageIcon icon)
    {
        if (sprites == null || !sprites[0])
        {
            var sheet = Resources.Load<Texture2D>("StageEditor/Icons");
            sprites = new Sprite[System.Enum.GetValues(typeof(StageIcon)).Length];
            for (int i = 0; i < sprites.Length; i++)
                sprites[i] = Sprite.Create(sheet, new Rect(i % 16 * 16, sheet.height - 16 - i / 16 * 16, 16, 16), Vector2.one * 0.5f, 16, 0, SpriteMeshType.FullRect);
        }
        return sprites[(int)icon];
    }
}
