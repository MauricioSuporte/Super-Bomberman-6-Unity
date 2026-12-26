using System;
using NUnit.Framework;
using UnityEngine;
using Assets.Scripts.SaveSystem;

/// <summary>What the players of a made stage begin with, and the light of the water stages.</summary>
public sealed class StageStartEditModeTests
{
    static int At(ItemType type) => Array.IndexOf(StageBoss.Items, type);

    static CustomStage Stage(bool custom, params ItemType[] items)
    {
        var stage = CustomStage.Blank("x");
        stage.customStart = custom;
        stage.startItems = new int[StageBoss.Items.Length];
        foreach (var item in items) StageStart.Give(stage.startItems, At(item), 1);
        return stage;
    }

    [Test]
    public void TheChoiceSurvivesTheCodeAndBadNumbersAreFixed()
    {
        var stage = Stage(true, ItemType.ExtraBomb, ItemType.ExtraBomb, ItemType.PowerGlove);
        stage.startLife = 99;
        stage.startMount = 2;
        var copy = CustomStage.FromCode(stage.Normalize().ToCode());
        Assert.That(copy.customStart, Is.True);
        Assert.That(copy.startItems, Is.EqualTo(stage.startItems));
        Assert.That(copy.startItems[At(ItemType.ExtraBomb)], Is.EqualTo(2));
        Assert.That(copy.startLife, Is.EqualTo(StageStart.MaxLife));
        Assert.That(copy.startMount, Is.EqualTo(2));

        // Off means nothing of it is kept, and stages of earlier versions stay as they were.
        copy.customStart = false;
        copy.Normalize();
        Assert.That(copy.startItems, Is.Empty);
        Assert.That(copy.startLife + copy.startMount, Is.Zero);

        // Nothing at all is a choice too.
        var empty = Stage(true).Normalize();
        Assert.That(empty.startItems.Length, Is.EqualTo(StageBoss.Items.Length));
        Assert.That(empty.startItems, Is.All.Zero);
    }

    [Test]
    public void TheGloveAndTheLineOfBombsShareOneButton()
    {
        var items = new int[StageBoss.Items.Length];
        StageStart.Give(items, At(ItemType.LineBomb), 1);
        StageStart.Give(items, At(ItemType.PowerGlove), 1);
        Assert.That(items[At(ItemType.LineBomb)], Is.Zero);
        StageStart.Give(items, At(ItemType.LineBomb), 1);
        Assert.That(items[At(ItemType.PowerGlove)], Is.Zero);
        items[At(ItemType.PowerGlove)] = 1;
        Assert.That(StageStart.Fit(items, true)[At(ItemType.PowerGlove)], Is.Zero);
    }

    [Test]
    public void AnAdventureEquipsEverybodyFromEmptyPockets()
    {
        PlayerPersistentStats.EnsureSessionBooted();
        for (int id = 1; id <= 4; id++)
        {
            var state = PlayerPersistentStats.Get(id);
            state.CanPunchBombs = true;
            state.BombAmount = 7;
        }
        try
        {
            var stage = Stage(true, ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.BombKick);
            stage.startLife = 2;
            stage.startMount = 1;
            StageStart.Equip(stage.Normalize());
            for (int id = 1; id <= 4; id++)
            {
                var state = PlayerPersistentStats.Get(id);
                Assert.That(state.BombAmount, Is.EqualTo(2), "player " + id);
                Assert.That(state.ExplosionRadius, Is.EqualTo(3));
                Assert.That(state.CanKickBombs, Is.True);
                Assert.That(state.CanPunchBombs, Is.False);
                Assert.That(state.Life, Is.EqualTo(3));
                Assert.That(state.MountedLouie, Is.EqualTo(StageBoss.Mounts[1]));
            }

            // Left to the game: nothing changes.
            StageStart.Equip(Stage(false).Normalize());
            Assert.That(PlayerPersistentStats.Get(1).BombAmount, Is.EqualTo(2));
        }
        finally { PlayerPersistentStats.ResetGameplayPersistenceToBaseValues(); }
    }

    [Test]
    public void TheLastChoiceBeforeAStageCounts()
    {
        var adventure = CustomAdventure.Create("Ilha");
        adventure.stages.Add(Stage(false));
        adventure.stages.Add(Stage(true, ItemType.ExtraBomb));
        adventure.stages.Add(Stage(false));
        Assert.That(adventure.StartOf(0), Is.Null);
        Assert.That(adventure.StartOf(1), Is.SameAs(adventure.stages[1]));
        Assert.That(adventure.StartOf(2), Is.SameAs(adventure.stages[1]));
        Assert.That(adventure.StartOf(9), Is.SameAs(adventure.stages[1]));
    }

    [Test]
    public void ChangingTheStartAsksForANewProof()
    {
        var adventure = CustomAdventure.Create("Ilha");
        adventure.stages.Add(Stage(false).Normalize());
        string before = CommunityCode.Digest(adventure);
        adventure.stages[0].customStart = true;
        adventure.Normalize();
        Assert.That(CommunityCode.Digest(adventure), Is.Not.EqualTo(before));
    }

    [TestCase(1, NormalGameDifficulty.Normal, false)]
    [TestCase(1, NormalGameDifficulty.Easy, false)]
    [TestCase(1, NormalGameDifficulty.Hard, true)]
    [TestCase(1, NormalGameDifficulty.Hardcore, true)]
    [TestCase(2, NormalGameDifficulty.Normal, true)]
    public void BossesFollowTheDifficultyOfTheRun(int level, NormalGameDifficulty difficulty, bool hard)
    {
        try
        {
            foreach (var kind in new[] { StageBoss.Kind.Bomber, StageBoss.Kind.Bomber + 1 })
            {
                var adventure = CustomAdventure.Create("Chefe");
                adventure.stages.Add(StageTemplates.BossRoom((int)kind));
                adventure.stages[0].bossLevel = level;
                AdventureSession.Begin(adventure.Normalize(), 0, difficulty);
                Assert.That(AdventureSession.HardGiant, Is.EqualTo(hard && StageBoss.IsGiant((int)kind)));
                Assert.That(AdventureSession.BossLevel == BattleModeComputerLevel.Hard, Is.EqualTo(hard));
            }
        }
        finally { AdventureSession.End(); CustomArena.Testing = false; }
    }

    [Test]
    public void TheLightLiesOnTheStageInWholePixels()
    {
        // The camera of the arenas: 256 x 224 pixels of the original resolution.
        var area = BlueCameraEdgeOverlay.LightArea(new Vector2(-1f, -0.5f), 7f, 256f / 224f, 0f, 128);
        Assert.That(area.width * 128f, Is.EqualTo(256f).Within(0.01f));
        Assert.That(area.height * 128f, Is.EqualTo(224f).Within(0.01f));
        // One tile to the right is sixteen pixels of the picture, and the picture repeats.
        var moved = BlueCameraEdgeOverlay.LightArea(new Vector2(0f, -0.5f), 7f, 256f / 224f, 0f, 128);
        Assert.That(Mathf.Repeat(moved.x - area.x, 1f) * 128f, Is.EqualTo(16f).Within(0.01f));
        var lap = BlueCameraEdgeOverlay.LightArea(new Vector2(7f, -0.5f), 7f, 256f / 224f, 0f, 128);
        Assert.That(lap.x, Is.EqualTo(area.x).Within(0.0001f));
        foreach (float value in new[] { area.x, area.y }) Assert.That(value * 128f, Is.EqualTo(Mathf.Round(value * 128f)).Within(0.001f));

        var frames = Resources.LoadAll<Texture2D>("StageAssets/Underwater");
        Assert.That(frames.Length, Is.EqualTo(16));
        foreach (var frame in frames)
        {
            Assert.That(frame.width, Is.EqualTo(128));
            Assert.That(frame.filterMode, Is.EqualTo(FilterMode.Point));
        }
    }
}
