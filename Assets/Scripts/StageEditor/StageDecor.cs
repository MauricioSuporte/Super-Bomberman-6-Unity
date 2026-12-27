using System;
using System.Collections.Generic;
using UnityEngine;

// What stands around an arena only to be looked at. Every group is one way to dress the same frame.
public sealed class StageDecor : ScriptableObject
{
    [Serializable]
    public struct Piece
    {
        public GameObject prefab;
        public int group;
        public Vector2 place;
        public bool mirrored;
    }

    public Piece[] pieces;

    // The rooms of the Roguelike and Endless modes wear them. The arenas of the other modes keep their old frames.
    public static void Place(CustomStage stage, int seed, Transform parent)
    {
        if (!QuickRooms.Active || !StageTiles.HasFrame(stage.frame)) return;
        var decor = Resources.Load<StageDecor>("StageEditor/Frames/Decor " + stage.frame);
        if (!decor) return;
        var groups = new HashSet<int>();
        foreach (var piece in decor.pieces) groups.Add(piece.group);
        int chosen = RogueRooms.Dice(seed, 0, 12).Next(groups.Count);
        foreach (var piece in decor.pieces)
        {
            if (piece.group != chosen) continue;
            var item = Instantiate(piece.prefab, piece.place, Quaternion.identity, parent);
            item.name = piece.prefab.name;
            if (piece.mirrored) foreach (var picture in item.GetComponentsInChildren<SpriteRenderer>(true)) picture.flipX = true;
        }
    }
}
