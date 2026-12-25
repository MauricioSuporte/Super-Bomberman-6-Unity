using UnityEngine;

// A song the player may choose for the stage creator. Every asset holds one song,
// so only the chosen one is loaded.
public sealed class StageSong : ScriptableObject
{
    public AudioClip intro, loop;
    [Range(0f, 1f)] public float volume = 0.5f;
}
