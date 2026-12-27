using UnityEngine;

// The sounds of the mode. Those of the menus are the same ones as in the other menus, the rest comes from Tools/Roguelike/make_sounds.py.
public sealed class RogueSounds : ScriptableObject
{
    public AudioClip move, select, back, denied, prize;
    // Five for each world, in the key of its song. Every clear sounds one step higher than the one before.
    public AudioClip[] clear;
    public AudioClip[] doors, enter; // World 1, 2, 3 and the rivals.
    public AudioClip bossClear, armor, danger, fusion, lost, won;
}
