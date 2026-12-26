using System;
using UnityEngine;

// What the players carry when a stage begins. The maker chooses it, or leaves it to the game.
public static class StageStart
{
    public const int MaxLife = 5; // Extra hearts.
    static readonly int LineBomb = Array.IndexOf(StageBoss.Items, ItemType.LineBomb), Glove = Array.IndexOf(StageBoss.Items, ItemType.PowerGlove);

    public static int[] Fit(int[] items, bool used)
    {
        if (!used) return Array.Empty<int>();
        // An empty list is a choice here: everybody begins with nothing.
        var result = StageBoss.FitItems(items is { Length: > 0 } ? items : new int[StageBoss.Items.Length], true);
        if (result[LineBomb] > 0) result[Glove] = 0; // One button cannot do both.
        return result;
    }

    // Adds one. After the most of an item comes none.
    public static void Give(int[] items, int item, int step)
    {
        StageBoss.Give(items, item, step);
        if (items[item] == 0) return;
        if (item == LineBomb) items[Glove] = 0;
        if (item == Glove) items[LineBomb] = 0;
    }

    // Everybody picks the things up, with the same rules as during the game.
    static void Give(PlayerPersistentStats.PlayerState state, CustomStage stage)
    {
        for (int i = 0; i < stage.startItems.Length; i++)
            for (int count = 0; count < stage.startItems[i]; count++) PlayerPersistentStats.Take(state, StageBoss.Items[i]);
        state.Life = Mathf.Max(1, state.Life) + stage.startLife;
        if (stage.startMount > 0) state.MountedLouie = StageBoss.Mounts[stage.startMount];
    }

    // Adventures begin from empty pockets, whatever was found before.
    public static void Equip(CustomStage stage)
    {
        if (stage is not { customStart: true }) return;
        for (int id = 1; id <= CustomStage.BossStart; id++)
        {
            var state = PlayerPersistentStats.Get(id);
            PlayerPersistentStats.ResetGameplayStateKeepingSkin(state);
            state.ExplosionRadius = 2; // What a run always begins with.
            Give(state, stage);
        }
    }

    // Battles add them to the handicap that each player chose.
    public static void AddToBattle(PlayerPersistentStats.PlayerState state)
    {
        if (AdventureSession.Active || !CustomArena.Active(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name)) return;
        if (CustomArena.Stage is { customStart: true } stage) Give(state, stage);
    }
}
