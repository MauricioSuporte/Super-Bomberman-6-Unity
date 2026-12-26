using Assets.Scripts.MenuBackgrounds;
using NUnit.Framework;
using UnityEngine;

public class MenuBackgroundGeneratorTests
{
    static MenuBackgroundLayer Load(string path)
    {
        var texture = Resources.Load<Texture2D>(path);
        Assert.IsNotNull(texture, path);
        Assert.IsTrue(texture.isReadable, path + " must be Read/Write enabled");
        return new MenuBackgroundLayer(texture.GetPixels32(), texture.width, texture.height);
    }

    static uint Hash(Color32[] pixels)
    {
        uint hash = 2166136261u;
        foreach (var pixel in pixels)
        {
            hash = (hash ^ pixel.r) * 16777619u;
            hash = (hash ^ pixel.g) * 16777619u;
            hash = (hash ^ pixel.b) * 16777619u;
            hash = (hash ^ pixel.a) * 16777619u;
        }
        return hash;
    }

    static MenuBackgroundStyle Style(string id) => id switch
    {
        "OnlineLobby" => MenuBackgroundStyle.OnlineLobby,
        "SaveFile" => MenuBackgroundStyle.SaveFile,
        "BattleMode" => MenuBackgroundStyle.BattleMode,
        "BattleModeWindow" => MenuBackgroundStyle.BattleModeWindow,
        "Achievements" => MenuBackgroundStyle.Achievements,
        "BossRushHard" => MenuBackgroundStyle.BossRushHard,
        "SkinSelect" => MenuBackgroundStyle.SkinSelect,
        _ => MenuBackgroundStyle.BossRush
    };

    static Color32[] Compose(MenuBackgroundStyle style, string title, bool alternate, string subtitle = null) => MenuBackgroundGenerator.Compose(
        Load(MenuBackgroundStyle.CheckerResource), Load(style.FrameResource), Load(MenuBackgroundStyle.PlateResource),
        style, title, alternate, MenuBitmapFont.Load(style.FontResource), subtitle, MenuBitmapFont.Load(style.SubtitleFontResource));

    // Golden FNV-1a hashes (bottom-up RGBA) from the reference implementation used to extract the layers. The checker,
    // frame and shade of every theme were verified pixel for pixel against the hand-made PNGs they replace
    // (outside the title plate, which now hugs the localized title).
    [TestCase("OnlineLobby", "ONLINE LOBBY", false, 3022686716u)]
    [TestCase("OnlineLobby", "ONLINE LOBBY", true, 4246847789u)]
    [TestCase("SaveFile", "SELEÇÃO DE PERSONAGEM", false, 4244402982u)]
    [TestCase("BossRushHard", "BOSS RUSH!", true, 3052118649u)]
    [TestCase("BattleModeWindow", "¿INDIVIDUAL O EQUIPOS?", false, 71861956u)]
    [TestCase("Achievements", "CONQUISTAS", true, 2418112411u)]
    [TestCase("SkinSelect", "CHARACTER SELECT", false, 1612622714u)]
    [TestCase("BattleMode", "AÑO ÜBER À LÁ Ê Í", false, 2247068134u)]
    public void GeneratedBackgroundMatchesReference(string styleId, string title, bool alternate, uint expected)
    {
        Assert.AreEqual(expected, Hash(Compose(Style(styleId), title, alternate)), $"{styleId} {title}");
    }

    // Boss Rush draws its localized difficulty prompt under the plate with the blue font (title stays pink).
    [TestCase("BossRush", "BOSS RUSH!", "CHOOSE YOUR DIFFICULTY", 976880150u)]
    [TestCase("BossRushHard", "¡CARRERA DE JEFES!", "ELIGE LA DIFICULTAD", 2827558625u)]
    [TestCase("BossRush", "CORRIDA DE CHEFES!", "ESCOLHA A DIFICULDADE", 2701054129u)]
    public void BossRushSubtitleUsesTheBlueFont(string styleId, string title, string subtitle, uint expected)
    {
        Assert.AreEqual(expected, Hash(Compose(Style(styleId), title, false, subtitle)), title);
        var blue = MenuBitmapFont.Load();
        foreach (GameLanguage language in System.Enum.GetValues(typeof(GameLanguage)))
        {
            string prompt = MenuBackgroundGenerator.RenderableTitle(GameTextDatabase.GetBossRushMenuText(language).ChooseDifficulty,
                GameTextDatabase.GetBossRushMenuText(GameLanguage.English).ChooseDifficulty);
            Assert.LessOrEqual(blue.Measure(prompt, MenuBackgroundStyle.BossRush.TitleSpaceWidth), 224, $"{language} {prompt}");
        }
    }

    [Test]
    public void EveryLocalizedMenuTitleFitsItsPlate()
    {
        var font = MenuBitmapFont.Load();
        var plate = Load(MenuBackgroundStyle.PlateResource);
        foreach (GameLanguage language in System.Enum.GetValues(typeof(GameLanguage)))
        {
            var save = GameTextDatabase.GetSaveFileMenuText(language);
            var saveEn = GameTextDatabase.GetSaveFileMenuText(GameLanguage.English);
            var battle = GameTextDatabase.GetBattleModeMenuText(language);
            var battleEn = GameTextDatabase.GetBattleModeMenuText(GameLanguage.English);
            var titles = new (MenuBackgroundStyle Style, string Title, string English)[]
            {
                (MenuBackgroundStyle.SaveFile, save.MainPrompt, saveEn.MainPrompt),
                (MenuBackgroundStyle.SaveFile, save.NewGamePrompt, saveEn.NewGamePrompt),
                (MenuBackgroundStyle.SaveFile, save.DifficultyPrompt, saveEn.DifficultyPrompt),
                (MenuBackgroundStyle.SaveFile, save.ContinuePrompt, saveEn.ContinuePrompt),
                (MenuBackgroundStyle.SaveFile, save.DeletePrompt, saveEn.DeletePrompt),
                (MenuBackgroundStyle.BattleModeWindow, battle.SingleOrTag, battleEn.SingleOrTag),
                (MenuBackgroundStyle.BattleMode, battle.PlayerSelect, battleEn.PlayerSelect),
                (MenuBackgroundStyle.BattleMode, battle.CharacterSelect, battleEn.CharacterSelect),
                (MenuBackgroundStyle.BattleMode, battle.TeamMembers, battleEn.TeamMembers),
                (MenuBackgroundStyle.BattleMode, battle.RuleConfig, battleEn.RuleConfig),
                (MenuBackgroundStyle.BattleMode, battle.StageSelect, battleEn.StageSelect),
                (MenuBackgroundStyle.BattleMode, battle.SpecificSettings, battleEn.SpecificSettings),
                (MenuBackgroundStyle.BattleMode, battle.SelectMusic, battleEn.SelectMusic),
                (MenuBackgroundStyle.BattleMode, battle.SelectItems, battleEn.SelectItems),
                (MenuBackgroundStyle.BattleMode, battle.SelectLouies, battleEn.SelectLouies),
                (MenuBackgroundStyle.BattleMode, battle.SelectHandicap, battleEn.SelectHandicap),
                (MenuBackgroundStyle.Achievements, GameTextDatabase.GetAchievementMenuText(language).Title, GameTextDatabase.GetAchievementMenuText(GameLanguage.English).Title),
                (MenuBackgroundStyle.BossRush, GameTextDatabase.GetBossRushMenuText(language).Title, GameTextDatabase.GetBossRushMenuText(GameLanguage.English).Title),
            };
            foreach (var (style, localized, english) in titles)
            {
                Assert.IsFalse(string.IsNullOrEmpty(localized), $"{language} missing title");
                string title = MenuBackgroundGenerator.RenderableTitle(localized, english);
                Assert.IsTrue(font.CanRender(title), $"{language} {title}");
                if (language != GameLanguage.Japanese) Assert.AreEqual(localized, title, "Latin titles must not fall back to English");
                var rect = MenuBackgroundGenerator.PlateRect(plate, style, title, font);
                int left = font.CenteredLeft(title, style.TitleCenterX, style.TitleSpaceWidth);
                int right = left + font.Measure(title, style.TitleSpaceWidth);
                // Title inside the plate body (6-7px caps) with the configured padding, plate inside the 256px screen.
                Assert.GreaterOrEqual(left - rect.x, 6 + style.TitlePadding, $"{language} {title}");
                Assert.GreaterOrEqual(rect.xMax - right, 6 + style.TitlePadding, $"{language} {title}");
                Assert.GreaterOrEqual(rect.x, 0, title);
                Assert.LessOrEqual(rect.xMax, 256, title);
                Assert.GreaterOrEqual(rect.y, 0, title);
            }
        }
    }

    [Test]
    public void PlateHugsShortTitlesAndGrowsForAccents()
    {
        var font = MenuBitmapFont.Load();
        var plate = Load(MenuBackgroundStyle.PlateResource);
        var style = MenuBackgroundStyle.SaveFile;
        var shortPlate = MenuBackgroundGenerator.PlateRect(plate, style, "JOGO NORMAL", font);
        var longPlate = MenuBackgroundGenerator.PlateRect(plate, style, "CONTINUAR QUAL ARQUIVO?", font);
        Assert.Less(shortPlate.width, plate.Width, "short titles no longer keep the wide authored plate");
        Assert.Greater(longPlate.width, shortPlate.width);
        Assert.AreEqual(plate.Height, shortPlate.height);
        var accented = MenuBackgroundGenerator.PlateRect(plate, style, "SELEÇÃO", font);
        Assert.AreEqual(plate.Height + font.MarkRise, accented.height);
        Assert.AreEqual(style.PlateTop - font.MarkRise, accented.y);
        // Ç has its own glyph (cedilla inside the cell), so it does not raise the plate.
        Assert.AreEqual(plate.Height, MenuBackgroundGenerator.PlateRect(plate, style, "CAÇA", font).height);
    }

    [Test]
    public void TitleFontSupportsLatinAccentsAndRejectsJapanese()
    {
        var font = MenuBitmapFont.Load();
        var pink = MenuBitmapFont.Load(MenuBitmapFont.PinkResource);
        Assert.IsNotNull(pink);
        Assert.AreEqual(88, font.Measure("ONLINE LOBBY"));
        Assert.AreEqual(font.Measure("ACAO"), font.Measure("AÇÃO"));
        foreach (string text in new[] { "ÁÀÂÃÉÊÍÓÔÕÚÜÇÑ", "¿QUÉ?", "¡AÑO!", "ação" })
        {
            Assert.IsTrue(font.CanRender(text), text);
            Assert.IsTrue(pink.CanRender(text), text);
        }
        Assert.IsTrue(font.HasMarks("Ã"));
        Assert.IsFalse(font.HasMarks("Ç"));
        Assert.IsFalse(font.CanRender("ノーマルゲーム"));
        Assert.AreEqual("NORMAL GAME", MenuBackgroundGenerator.RenderableTitle("ノーマルゲーム", "NORMAL GAME"));
    }

    [Test]
    public void AlternateFrameSwapsOnlyTheCheckerColorsAndHardBossRushOnlyDarkensTheBackground()
    {
        var checker = Load(MenuBackgroundStyle.CheckerResource);
        foreach (var style in new[] { MenuBackgroundStyle.OnlineLobby, MenuBackgroundStyle.SaveFile, MenuBackgroundStyle.BattleMode })
        {
            var first = MenuBackgroundGenerator.Compose(checker, null, null, style, "", false, null);
            var second = MenuBackgroundGenerator.Compose(checker, null, null, style, "", true, null);
            int swapped = 0;
            for (int i = 0; i < first.Length; i++)
            {
                bool square = first[i].Equals(style.Primary) || first[i].Equals(style.Secondary);
                if (!square) Assert.AreEqual(first[i], second[i], style.Id);
                else { Assert.AreNotEqual(first[i], second[i], style.Id); swapped++; }
            }
            Assert.Greater(swapped, 0, style.Id);
        }

        var normal = Compose(MenuBackgroundStyle.BossRush, "BOSS RUSH!", false);
        var hard = Compose(MenuBackgroundStyle.BossRushHard, "BOSS RUSH!", false);
        var frame = Load(MenuBackgroundStyle.FrameLow);
        int darker = 0;
        for (int i = 0; i < normal.Length; i++)
        {
            if (frame.Pixels[i].a == 255) Assert.AreEqual(normal[i], hard[i], "the frame keeps its colors");
            else if (!normal[i].Equals(hard[i])) darker++;
        }
        Assert.Greater(darker, 10000);
    }
}
