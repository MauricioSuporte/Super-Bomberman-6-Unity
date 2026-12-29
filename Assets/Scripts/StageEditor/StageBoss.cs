using System;
using UnityEngine;

// The rival that waits at the end of an adventure: a bomber with its own things, or one of the giants.
public static class StageBoss
{
    public enum Kind { None, Bomber, ClownMask, SunMask, FreezerVenus }
    public const int Kinds = 5, MaxLife = 6;
    // A bomber rival takes a player number that an adventure never uses. Rooms hold four players.
    public const int PlayerId = 5;

    public static readonly MountedType[] Mounts =
    {
        MountedType.None, MountedType.Blue, MountedType.Black, MountedType.Purple, MountedType.Green,
        MountedType.Yellow, MountedType.Pink, MountedType.Red, MountedType.Mole, MountedType.Tank
    };

    // What the bomber rival carries, in the order of bossItems.
    public static readonly ItemType[] Items =
    {
        ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.SpeedIncrese, ItemType.BombKick, ItemType.BombPunch,
        ItemType.PowerGlove, ItemType.LineBomb, ItemType.FullFire, ItemType.DestructiblePass, ItemType.BombPass,
        ItemType.PierceBomb, ItemType.ControlBomb, ItemType.PowerBomb, ItemType.RubberBomb, ItemType.MagnetBomb, ItemType.SearchBomb,
        ItemType.CherryBomb
    };
    static readonly int[] usual = { 2, 2, 2, 1 };
    const int Kick = 3, BombPass = 9, FirstBomb = 10;

    public static int Most(int item) => item < 3 ? 8 : 1;
    public static bool Exists(int character) => BomberSkinResourceCatalog.IsAvailableCharacter((BomberCharacter)character);
    public static bool IsGiant(int kind) => kind > (int)Kind.Bomber;

    public static int[] FitItems(int[] items, bool used)
    {
        if (!used) return Array.Empty<int>();
        bool fresh = items == null || items.Length == 0;
        var result = new int[Items.Length];
        bool bomb = false;
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = Mathf.Clamp(fresh ? i < usual.Length ? usual[i] : 0 : i < items.Length ? items[i] : 0, 0, Most(i));
            // Bombs have one power at a time, and nobody kicks what they walk through.
            if (i == BombPass && result[Kick] > 0) result[i] = 0;
            if (i < FirstBomb || result[i] == 0) continue;
            if (bomb) result[i] = 0;
            bomb = true;
        }
        return result;
    }

    // Adds one. After the most of an item comes none.
    public static void Give(int[] items, int item, int step)
    {
        items[item] = (items[item] + step + Most(item) + 1) % (Most(item) + 1);
        if (items[item] == 0) return;
        if (item == Kick) items[BombPass] = 0;
        if (item == BombPass) items[Kick] = 0;
        if (item >= FirstBomb) for (int i = FirstBomb; i < items.Length; i++) if (i != item) items[i] = 0;
    }

    // The rivals the player may choose: everybody on the character screen.
    public static BomberCharacter[] Bombers() =>
        Array.FindAll(BomberSkinResourceCatalog.GetAvailableCharacters(), UnlockProgress.IsCharacterUnlocked);

    static readonly System.Collections.Generic.Dictionary<BomberCharacter, string> names = new();

    // The tag above the rival asks for it on every frame.
    public static string Name(BomberCharacter character)
    {
        if (!names.TryGetValue(character, out var name))
            names[character] = name = System.Text.RegularExpressions.Regex.Replace(BomberSkinResourceCatalog.GetCharacterFolderName(character), "([a-z])([A-Z])", "$1 $2").ToUpperInvariant();
        return name;
    }

    public static int NextSkin(int character, int skin, int step)
    {
        const int all = BomberSkinResourceCatalog.CossackPalettesPerForm;
        for (int i = 0; i < all; i++)
        {
            skin = (skin - 1 + step + all) % all + 1;
            if (BomberSkinResourceCatalog.IsGeneratedSkin((BomberCharacter)character, (BomberSkin)skin)) return skin;
        }
        return 1;
    }

    public static Sprite Picture(CustomStage stage)
    {
        if (stage.boss == (int)Kind.Bomber)
        {
            var character = (BomberCharacter)stage.bossCharacter;
            return HudCharacterPortraitCatalog.LoadSelection(character, BomberSkinResourceCatalog.NormalizeGeneratedSkin(character, (BomberSkin)stage.bossSkin), 0);
        }
        int giant = stage.boss - (int)Kind.ClownMask;
        return StageFoes.All && giant >= 0 && giant < StageFoes.All.giants.Length ? StageFoes.All.giants[giant] : null;
    }

    public static void Equip(PlayerPersistentStats.PlayerState state, CustomStage stage)
    {
        var items = FitItems(stage.bossItems, true);
        bool Has(ItemType item) => items[Array.IndexOf(Items, item)] > 0;
        state.Character = (BomberCharacter)stage.bossCharacter;
        state.Skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(state.Character, (BomberSkin)stage.bossSkin);
        state.Life = stage.bossLife;
        state.BombAmount = 1 + items[0];
        state.ExplosionRadius = 1 + items[1];
        state.SpeedInternal = PlayerPersistentStats.BaseSpeedNormal + PlayerPersistentStats.SpeedStep * items[2];
        state.CanKickBombs = Has(ItemType.BombKick);
        state.CanPunchBombs = Has(ItemType.BombPunch);
        state.HasPowerGlove = Has(ItemType.PowerGlove);
        state.HasLineBomb = Has(ItemType.LineBomb);
        state.HasFullFire = Has(ItemType.FullFire);
        state.CanPassDestructibles = Has(ItemType.DestructiblePass);
        state.CanPassBombs = Has(ItemType.BombPass);
        state.HasPierceBombs = Has(ItemType.PierceBomb);
        state.HasControlBombs = Has(ItemType.ControlBomb);
        state.HasPowerBomb = Has(ItemType.PowerBomb);
        state.HasRubberBombs = Has(ItemType.RubberBomb);
        state.HasMagnetBomb = Has(ItemType.MagnetBomb);
        state.HasSearchBomb = Has(ItemType.SearchBomb);
        state.HasCherryBomb = Has(ItemType.CherryBomb);
        state.MountedLouie = Mounts[stage.bossMount];
        state.QueuedEggs.Clear();
    }
}
