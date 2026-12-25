using System;
using UnityEngine;
using UnityEngine.Tilemaps;

// The border around a battle arena, outside the cells a player can edit.
public sealed class StageFrame : ScriptableObject
{
    public Part[] parts = Array.Empty<Part>();

    [Serializable]
    public struct Part
    {
        public byte layer; // 0 ground, 1 walls.
        public byte turn;  // See CustomArena.Turn.
        public TileBase tile;
        public Vector3Int[] cells;
    }
}
