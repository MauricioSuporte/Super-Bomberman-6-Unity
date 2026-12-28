using UnityEngine;

// The sounds of the mode. Those of the menus are the same ones as in the other menus, the rest comes from Tools/Roguelike/make_sounds.py.
public sealed class RogueSounds : ScriptableObject
{
    public AudioClip move, select, back, denied, prize;
    public AudioClip[] doors, enter; // World 1, 2, 3 and the rivals.
    // A fanfare for every artefact.
    public AudioClip[] relic;
    public AudioClip armor, danger, fusion, lost, won, coin, levelUp, revive, reroll;
    // The ones of the items of the game: the voice of a special item, and the two of the Skull.
    public AudioClip special, skull, skullVoice;
    // What the elites and the rivals throw. Everybody hears them from the arena.
    public AudioClip bombSet, iceWarning, ice;

    static RogueSounds all;
    public static RogueSounds All => all ? all : all = Resources.Load<RogueSounds>("Roguelike/Sounds");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all = null;
}
