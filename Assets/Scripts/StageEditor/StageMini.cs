using System.Collections.Generic;
using UnityEngine;

// Signs of eight by eight pixels for the lines with numbers, drawn as text. One screen pixel of the game each.
public static class StageMini
{
    static readonly Dictionary<char, Color32> inks = new()
    {
        ['o'] = new(20, 24, 48, 255), ['r'] = new(232, 56, 64, 255), ['p'] = new(255, 168, 168, 255), ['g'] = new(72, 200, 88, 255), ['y'] = new(255, 216, 72, 255),
        ['w'] = new(248, 248, 240, 255), ['b'] = new(88, 160, 248, 255), ['d'] = new(120, 136, 184, 255), ['n'] = new(56, 88, 200, 255)
    };

    static readonly Dictionary<string, string> drawings = new()
    {
        ["heart"] = ".rr..rr./rpprrrrr/rprrrrrr/rrrrrrrr/.rrrrrr./..rrrr../...rr.../........",
        ["heartOff"] = ".dd..dd./d..dd..d/d......d/d......d/.d....d./..d..d../...dd.../........",
        ["play"] = ".gg...../.gggg.../.gggggg./.ggggggg/.gggggg./.gggg.../.gg...../........",
        ["flag"] = ".wyyy.../.wyyyyy./.wyyyyyy/.wyyyyy./.wyyy.../.w....../.w....../www.....",
        ["clock"] = "..wwww../.w.o..w./w..o...w/w..ooo.w/w......w/.w....w./..wwww../........".Replace("o", "y"),
        ["maker"] = "..wwww../.wwwwww./.wyoyow./.wyyyyw./..wwww../.bbbbbb./bbbbbbbb/bb....bb",
        ["date"] = ".w....w./wwwwwwww/rrrrrrrr/w.w.w.ww/wwwwwwww/w.w.w.ww/wwwwwwww/........",
        ["stages"] = "bbbbbb../b....b../b.yyyyyy/b.y....y/bby.gg.y/..y.gg.y/..y....y/..yyyyyy",
        ["bomb"] = ".....yr./....w.y./..nnn.../.nwnnn../.nnnnn../.nnnnn../..nnn.../........",
        ["globe"] = "..bbbb../.bggbbb./bgggbggb/bbggbbgb/bbbgbggb/bbbbbggb/.bbbbbb./..bbbb..",
        ["search"] = "..www.../.w...w../w.....w./w.....w./.w...w../..wwwww./......ww/.......w",
        ["done"] = "......gg/.....ggg/gg..ggg./gggggg../.gggg.../..gg..../......../........"
    };

    public static IEnumerable<string> Names => drawings.Keys;
    static readonly Dictionary<string, Sprite> sprites = new();

    public static Sprite Get(string name)
    {
        if (sprites.TryGetValue(name, out var sprite) && sprite) return sprite;
        var rows = drawings[name].Split('/');
        var pixels = new Color32[64];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
                if (inks.TryGetValue(rows[y][x], out var ink)) pixels[(7 - y) * 8 + x] = ink;
        var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
        sprite.hideFlags = HideFlags.DontSave;
        return sprites[name] = sprite;
    }
}
