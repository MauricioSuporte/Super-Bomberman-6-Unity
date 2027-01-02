using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed partial class OnlineRoomEditModeTests
{
    [UnityEngine.TestTools.UnityTest]
    public System.Collections.IEnumerator ModeMenusKeepPreviousPanelUntilReadyAndFadeBeforeTitle()
    {
        yield return new UnityEngine.TestTools.EnterPlayMode();
        foreach (var scene in new[] { "SaveFileMenu", "BossRush" })
        {
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(scene);
            MonoBehaviour menu = null;
            yield return WaitForMenuCondition(() =>
            {
                menu = scene == "SaveFileMenu"
                    ? UnityEngine.Object.FindAnyObjectByType<SaveFileMenu>(FindObjectsInactive.Include)
                    : UnityEngine.Object.FindAnyObjectByType<BossRushMenu>(FindObjectsInactive.Include);
                return menu != null && menu.gameObject.scene.name == scene;
            });
            var fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = (GameObject)menu.GetType().GetField("root", fields).GetValue(menu);
            var fade = (UnityEngine.UI.Image)menu.GetType().GetField("fadeImage", fields).GetValue(menu);
            var active = menu.GetType().GetField("menuActive", fields);
            yield return WaitForMenuCondition(() => (bool)active.GetValue(menu) && !fade.gameObject.activeSelf);
            var input = PlayerInputManager.Instance;
            input.SetSyntheticHeld(1, PlayerAction.ActionB, true, explicitEdges: true);
            void TapBack() => input.TapSynthetic(1, PlayerAction.ActionB);
            try
            {
                UnityEngine.InputSystem.InputSystem.onAfterUpdate += TapBack;
                yield return WaitForMenuCondition(() => BomberSkinSelectMenu.Embedded != null &&
                    BomberSkinSelectMenu.Embedded.GetComponentInChildren<CanvasGroup>(true) != null);
                UnityEngine.InputSystem.InputSystem.onAfterUpdate -= TapBack;
                var group = BomberSkinSelectMenu.Embedded.GetComponentInChildren<CanvasGroup>(true);
                Assert.AreEqual(0f, group.alpha);
                Assert.IsTrue(root.activeInHierarchy);
                Assert.IsFalse(fade.gameObject.activeSelf);
                input.SetSyntheticHeld(1, PlayerAction.ActionB, false, explicitEdges: true);
                yield return WaitForMenuCondition(() => group.alpha == 1f && !root.activeInHierarchy);
                yield return null;
                yield return null;
                UnityEngine.InputSystem.InputSystem.onAfterUpdate += TapBack;
                yield return WaitForMenuCondition(() => fade.gameObject.activeInHierarchy && fade.color.a > 0f);
                UnityEngine.InputSystem.InputSystem.onAfterUpdate -= TapBack;
                if (scene == "SaveFileMenu")
                {
                    Canvas.ForceUpdateCanvases();
                    var selector = BomberSkinSelectMenu.Embedded;
                    Assert.IsNotNull(selector);
                    Assert.IsTrue(selector.ReturnToTitleRequested);
                    Assert.Less(fade.color.a, 1f);
                    Assert.AreEqual(Color.black, new Color(fade.color.r, fade.color.g, fade.color.b));
                    var background = (UnityEngine.UI.Image)typeof(BomberSkinSelectMenu)
                        .GetField("backgroundImage", fields).GetValue(selector);
                    Assert.Greater(fade.depth, background.depth, "Fade must draw above the character panel.");
                }
                Assert.AreEqual(scene, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                yield return WaitForMenuCondition(() => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "TitleScreen");
            }
            finally
            {
                UnityEngine.InputSystem.InputSystem.onAfterUpdate -= TapBack;
                if (input != null) input.ClearSyntheticPlayer(1);
            }
        }
        yield return new UnityEngine.TestTools.ExitPlayMode();
    }

    static System.Collections.IEnumerator WaitForMenuCondition(Func<bool> condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        float deadline = Time.realtimeSinceStartup + 12f;
        while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsTrue(condition(), "Menu transition timed out in " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + " at test line " + line);
    }

    [Test]
    public void SkinCatalogColdDiscoveryAndPaletteChecksDoNotLoadTextures()
    {
        var before = new HashSet<Texture2D>(Resources.FindObjectsOfTypeAll<Texture2D>());
        typeof(BomberSkinResourceCatalog).GetMethod("ResetCharacterCatalog", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        var characters = BomberSkinResourceCatalog.GetAvailableCharacters();
        Assert.Greater(characters.Length, 3);
        var metadata = Resources.Load<TextAsset>(BomberSkinResourceCatalog.MetadataResourcePath);
        Assert.IsNotNull(metadata);
        var rows = new HashSet<string>(metadata.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
        int checkedSkins = 0;
        foreach (var character in characters)
            foreach (var skin in BomberSkinResourceCatalog.BombermanSkins)
            {
                string path = BomberSkinResourceCatalog.GetGeneratedResourcesPath(character) + "/" + BomberSkinResourceCatalog.GetSheetName(character, skin);
                Assert.AreEqual(rows.Contains("skin:" + path), BomberSkinResourceCatalog.IsGeneratedSkin(character, skin), path);
                checkedSkins++;
            }
        Assert.Greater(checkedSkins, 0);
        foreach (var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
            Assert.IsTrue(before.Contains(texture), "Catalog queries materialized texture: " + texture.name);
    }

    [TestCase(495354350, "BonsaberBomber")]
    [TestCase(100861339, "Bookworm")]
    [TestCase(17755030, "GrampaBomber")]
    [TestCase(502647613, "KamikazeBomber")]
    [TestCase(363224332, "MechaBomber")]
    [TestCase(891550803, "MinerBomber")]
    public void SkinCatalogKeepsExistingCustomCharacterIds(int id, string folder)
    {
        Assert.IsTrue(BomberSkinResourceCatalog.IsAvailableCharacter((BomberCharacter)id));
        Assert.AreEqual(folder, BomberSkinResourceCatalog.GetCharacterFolderName((BomberCharacter)id));
        Assert.IsTrue(BomberSkinResourceCatalog.IsGeneratedSkin((BomberCharacter)id, BomberSkin.Palette1));
        Assert.IsFalse(BomberSkinResourceCatalog.IsGeneratedSkin((BomberCharacter)id, (BomberSkin)9999));
        Assert.AreEqual(BomberSkin.Palette1, BomberSkinResourceCatalog.NormalizeGeneratedSkin((BomberCharacter)id, (BomberSkin)9999));
    }

    [TestCase("White", 1)]
    [TestCase("Black", 2)]
    [TestCase("Golden", 20)]
    public void StageMechasWearThePlayableSheet(string mecha, int palette)
    {
        var body = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Bombers/{mecha}MechaBomber.prefab"));
        try
        {
            Assert.AreEqual(palette, (int)body.GetComponent<MechaBomberSkin>().Palette);
            body.GetComponent<PlayerBomberSkinController>().Apply((BomberSkin)palette);
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<Assets.Scripts.Netcode.CoopSceneCatalog>("Assets/Resources/CoopScenes/Stage_1-6.asset");
            foreach (var (name, first, count) in new[] { ("Down", 2, 8), ("Rigth", 25, 8), ("Left", 48, 8), ("Up", 72, 8), ("Stun", 99, 4), ("Cornered", 103, 7), ("Death", 112, 33) })
            {
                var view = body.transform.Find(name).GetComponent<AnimatedSpriteRenderer>();
                Assert.AreEqual($"MechaBomber{palette}_{first}", view.idleSprite.name);
                Assert.AreEqual(count, view.animationSprite.Length, name);
                // Without the texture in the catalog the other players of an online room see nothing.
                foreach (var sprite in view.animationSprite)
                    Assert.IsTrue(System.Array.Exists(catalog.sprites, known => known != null && known.texture == sprite.texture), sprite.name);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(body); }
    }

    [Test]
    public void EveryCharacterAnimationFrameExistsInItsSheet()
    {
        // A missing index makes the renderer silently keep another character's animation.
        const BindingFlags fields = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        foreach (var character in BomberSkinResourceCatalog.GetAvailableCharacters())
        {
            string folder = BomberSkinResourceCatalog.GetCharacterFolderName(character);
            string sheet = BomberSkinResourceCatalog.GetGeneratedResourcesPath(character) + "/" + BomberSkinResourceCatalog.GetSheetName(character, BomberSkin.Palette1);
            Assert.IsTrue(BomberSkinResourceCatalog.TryGetSheetLayout(sheet, out var layout), sheet);
            var frames = new HashSet<int>();
            foreach (var frame in layout.Frames) frames.Add(frame.Index);
            foreach (string sequence in new[] { "GetAfkFrames", "GetTimeOverFrames", "GetCorneredFrames", "GetDeathFrames", "GetEndStageFrames" })
            {
                var method = typeof(PlayerBomberSkinController).GetMethod(sequence, fields);
                var arguments = method.GetParameters().Length == 1 ? new object[] { character } : new object[] { character, BomberSkin.Palette1 };
                foreach (int frame in (int[])method.Invoke(null, arguments))
                    Assert.IsTrue(frames.Contains(frame), folder + " " + sequence + " frame " + frame);
            }
        }
    }

    [Test]
    public void EveryIdleFrameOfBonsaberBomberHasItsTime()
    {
        const BindingFlags fields = BindingFlags.Static | BindingFlags.NonPublic;
        var character = new object[] { (BomberCharacter)495354350 };
        var frames = (int[])typeof(PlayerBomberSkinController).GetMethod("GetAfkFrames", fields).Invoke(null, character);
        var times = (float[])typeof(PlayerBomberSkinController).GetMethod("GetAfkDurations", fields).Invoke(null, character);
        // The renderer ignores the times when their number is not the number of frames.
        Assert.AreEqual(frames.Length, times.Length);
        float total = 0f;
        foreach (float time in times) total += time;
        Assert.AreEqual(8.36f, total, 0.001f);
    }

    [Test]
    public void BonsaberBomberIsTheRewardOfEndlessRound30WithAllItsPalettesAndPortraits()
    {
        var character = (BomberCharacter)495354350;
        Assert.IsFalse(UnlockProgress.IsStartingCharacter(character));
        var profile = new SaveData();
        void Win(int round) => new PersonalAchievementEvent { action = AchievementAction.EndlessRoundWin, stageIndex = round }.ApplyTo(profile);
        Win(29);
        Assert.IsFalse(UnlockProgress.CanSelectWithMask(character, UnlockProgress.CharacterUnlockMask(profile)));
        Win(30);
        Win(31);
        Assert.AreEqual(1, profile.unlockedCharacters.FindAll(name => name == "BonsaberBomber").Count);
        Assert.IsTrue(UnlockProgress.CanSelectWithMask(character, UnlockProgress.CharacterUnlockMask(profile)));
        // The other characters keep their places in the mask, and none shares one.
        Assert.AreEqual(1 << 8, UnlockProgress.CharacterUnlockMask(profile));
        Assert.IsFalse(UnlockProgress.CanSelectWithMask((BomberCharacter)17755030, UnlockProgress.CharacterUnlockMask(profile)));
        var entry = Array.Find(AchievementCatalog.All, candidate => candidate.Id == "BonsaberBomber");
        Assert.IsTrue(entry.IsUnlocked(profile));
        Assert.IsNotEmpty(entry.Hint);
        for (int palette = 1; palette <= 43; palette++)
        {
            var skin = (BomberSkin)palette;
            Assert.IsTrue(BomberSkinResourceCatalog.IsGeneratedSkin(character, skin), skin.ToString());
            for (int expression = 0; expression < 6; expression++)
                Assert.IsNotNull(HudCharacterPortraitCatalog.Load(character, skin, expression), skin + " portrait " + expression);
        }
    }

    [Test]
    public void EveryAchievementHasASmallAndAFramedPicture()
    {
        foreach (var entry in AchievementCatalog.All)
        {
            Assert.AreEqual(new Vector2(32f, 32f), entry.LoadIcon().rect.size, entry.Id);
            Assert.AreEqual(new Vector2(16f, 16f), entry.LoadSmallIcon().rect.size, entry.Id);
        }
    }

    [TestCase("GrampaBomber", 25)]
    [TestCase("CossackBomber", 51)]
    [TestCase("BonsaberBomber", 43)]
    public void EveryPaletteHasItsOwnSelectionPortrait(string folder, int palettes)
    {
        var character = Array.Find(BomberSkinResourceCatalog.GetAvailableCharacters(),
            candidate => BomberSkinResourceCatalog.GetCharacterFolderName(candidate) == folder);
        for (int palette = 1; palette <= palettes; palette++)
            for (int expression = 0; expression < 2; expression++)
                Assert.AreEqual(folder + palette + "_" + expression, HudCharacterPortraitCatalog.LoadSelection(character, (BomberSkin)palette, expression).texture.name);
        // The big Cossack wears the colors of the small one.
        if (folder == "CossackBomber")
            Assert.AreEqual("CossackBomber7_0", HudCharacterPortraitCatalog.LoadSelection(character, (BomberSkin)(BomberSkinResourceCatalog.CossackPalettesPerForm + 7), 0).texture.name);
    }

    [Test]
    public void TitleIntroPlaysOnlyWhenTheGameStarts()
    {
        typeof(TitleScreenSkip).GetMethod("ResetStatics", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, null);
        Assert.IsTrue(TitleScreenSkip.ConsumeIntro());
        Assert.IsFalse(TitleScreenSkip.ConsumeIntro());
        TitleScreenSkip.SkipNextIntro = true;
        Assert.IsFalse(TitleScreenSkip.ConsumeIntro());
        Assert.IsFalse(TitleScreenSkip.ConsumeIntro());
    }

    [Test]
    public void GrampaBomberIsTheRewardOfAnEasyBossRushOfflineAndOnline()
    {
        var grampa = Array.Find(BomberSkinResourceCatalog.GetAvailableCharacters(),
            candidate => BomberSkinResourceCatalog.GetCharacterFolderName(candidate) == "GrampaBomber");
        Assert.AreEqual("GrampaBomber", BomberSkinResourceCatalog.GetCharacterFolderName(grampa));
        var unlocked = typeof(UnlockProgress).GetMethod("IsCharacterUnlocked", BindingFlags.Static | BindingFlags.NonPublic,
            null, new[] { typeof(BomberCharacter), typeof(SaveData) }, null);
        var profile = new SaveData();
        foreach (BossRushDifficulty other in Enum.GetValues(typeof(BossRushDifficulty)))
            if (other != BossRushDifficulty.EASY)
                new PersonalAchievementEvent { action = AchievementAction.BossRushClear, difficulty = (int)other, metTimeTarget = true }.ApplyTo(profile);
        Assert.IsFalse((bool)unlocked.Invoke(null, new object[] { grampa, profile }));
        Assert.IsFalse(UnlockProgress.CanSelectWithMask(grampa, UnlockProgress.CharacterUnlockMask(profile)));
        var clear = new PersonalAchievementEvent { action = AchievementAction.BossRushClear, difficulty = (int)BossRushDifficulty.EASY };
        clear.ApplyTo(profile);
        clear.ApplyTo(profile);
        Assert.AreEqual(1, profile.unlockedCharacters.FindAll(name => name == "GrampaBomber").Count);
        Assert.IsTrue((bool)unlocked.Invoke(null, new object[] { grampa, profile }));
        Assert.IsTrue(UnlockProgress.CanSelectWithMask(grampa, UnlockProgress.CharacterUnlockMask(profile)));
        var entry = Array.Find(AchievementCatalog.All, candidate => candidate.Id == "GrampaBomber");
        Assert.IsFalse(entry.IsUnlocked(new SaveData()));
        Assert.IsTrue(entry.IsUnlocked(profile));
        Assert.IsNotEmpty(entry.Hint);
        var icon = entry.LoadIcon();
        Assert.IsNotNull(icon);
        Assert.AreEqual(new Vector2(32f, 32f), icon.rect.size);
        for (int palette = 1; palette <= 25; palette++)
        {
            var skin = (BomberSkin)palette;
            Assert.IsTrue(BomberSkinResourceCatalog.IsGeneratedSkin(grampa, skin), skin.ToString());
            for (int expression = 0; expression < 6; expression++)
                Assert.IsNotNull(HudCharacterPortraitCatalog.Load(grampa, skin, expression), skin + " portrait " + expression);
            Assert.AreEqual(6, PlayerBomberSkinController.GetBattleResultFrames(grampa, skin, true).Length);
            Assert.AreEqual(4, PlayerBomberSkinController.GetBattleResultFrames(grampa, skin, false).Length);
        }
        Assert.IsNotNull(HudCharacterPortraitCatalog.LoadSelection(grampa, BomberSkin.Palette1, 0));
    }

    [Test]
    public void SkinCatalogGenerationUsesImporterMetadataAndIsStable()
    {
        var before = new HashSet<Texture2D>(Resources.FindObjectsOfTypeAll<Texture2D>());
        BomberSkinSheetGenerator.GenerateResourceCatalog();
        const string path = "Assets/Resources/BomberSkinCatalog.txt";
        string first = System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8);
        Assert.IsTrue(first.StartsWith(BomberSkinResourceCatalog.MetadataHeader + "\n", StringComparison.Ordinal));
        Assert.IsTrue(first.Contains("skin:Sprites/Bombers/Bomberman/Generated/Bomberman/Bomberman1\n"));
        BomberSkinSheetGenerator.GenerateResourceCatalog();
        Assert.AreEqual(first, System.IO.File.ReadAllText(path, System.Text.Encoding.UTF8));
        foreach (var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
            Assert.IsTrue(before.Contains(texture), "Metadata generation loaded texture: " + texture.name);
    }

    [Test]
    public void SkinCatalogLayoutsMatchImportedSprites()
    {
        // Skin sprites are built from these rectangles at spawn instead of Resources.LoadAll.
        string catalog = Resources.Load<TextAsset>(BomberSkinResourceCatalog.MetadataResourcePath).text;
        var checkedLayouts = new HashSet<string>(StringComparer.Ordinal);
        int sheets = 0;
        foreach (string line in catalog.Split('\n'))
        {
            if (!line.StartsWith("frames:", StringComparison.Ordinal))
                continue;
            int separator = line.IndexOf(':', 7);
            if (!checkedLayouts.Add(line.Substring(7, separator - 7)))
                continue;
            string sheetPath = line.Substring(separator + 1).TrimEnd('\r');
            Assert.IsTrue(BomberSkinResourceCatalog.TryGetSheetLayout(sheetPath, out var layout), sheetPath);
            var imported = new Dictionary<int, Sprite>();
            foreach (var sprite in Resources.LoadAll<Sprite>(sheetPath))
                imported[int.Parse(sprite.name.Substring(sprite.name.LastIndexOf('_') + 1))] = sprite;
            Assert.AreEqual(imported.Count, layout.Frames.Length, sheetPath);
            foreach (var frame in layout.Frames)
            {
                Assert.IsTrue(imported.TryGetValue(frame.Index, out Sprite sprite), sheetPath + " frame " + frame.Index);
                Assert.AreEqual(sprite.rect, frame.Rect, sheetPath + " frame " + frame.Index);
                Assert.AreEqual(sprite.pivot.x / sprite.rect.width, frame.Pivot.x, 1e-4f);
                Assert.AreEqual(sprite.pivot.y / sprite.rect.height, frame.Pivot.y, 1e-4f);
                Assert.AreEqual(sprite.pixelsPerUnit, layout.PixelsPerUnit, 1e-4f);
            }
            sheets++;
        }
        Assert.Greater(sheets, 0);
        Assert.IsTrue(catalog.Contains("frames:", StringComparison.Ordinal) &&
            BomberSkinResourceCatalog.TryGetSheetLayout(BomberSkinResourceCatalog.BombermanGeneratedResourcesPath + "/Bomberman1", out _));
    }

    [Test]
    public void GeneratedSkinSheetsImportOneSpriteAndShareTheSlicedLayout()
    {
        // Palettes past the first import as one sprite, keeping their ~138 frame sprites out of
        // the Resources index read at startup. Their frames come from the sliced palette 1.
        const string root = "Assets/Resources/Sprites/Bombers";
        int single = 0;
        foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Texture2D", new[] { root }))
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            if (!path.Contains("/Generated/", StringComparison.Ordinal))
                continue;
            var importer = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(path);
            string folder = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            string palette1 = folder + "/" + System.IO.Path.GetFileName(folder) + "1.png";
            string sheetPath = path.Substring("Assets/Resources/".Length, path.Length - "Assets/Resources/".Length - 4);
            string palette1SheetPath = palette1.Substring("Assets/Resources/".Length, palette1.Length - "Assets/Resources/".Length - 4);
            if (path == palette1)
            {
                Assert.AreEqual(UnityEditor.SpriteImportMode.Multiple, importer.spriteImportMode, path);
                continue;
            }
            Assert.AreEqual(UnityEditor.SpriteImportMode.Single, importer.spriteImportMode, path);
            var palette1Importer = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(palette1);
            Assert.IsNotNull(palette1Importer, palette1);
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            palette1Importer.GetSourceTextureWidthAndHeight(out int width1, out int height1);
            Assert.AreEqual((width1, height1), (width, height), path);
            Assert.IsTrue(BomberSkinResourceCatalog.TryGetSheetLayout(sheetPath, out var layout), sheetPath);
            Assert.IsTrue(BomberSkinResourceCatalog.TryGetSheetLayout(palette1SheetPath, out var layout1), palette1SheetPath);
            Assert.AreSame(layout1, layout, name);
            single++;
        }
        Assert.Greater(single, 300);
    }
}
