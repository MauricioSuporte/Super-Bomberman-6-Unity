using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

public class BattleModeMenuLayoutTests
{
    const string ScenePath = "Assets/Scenes/BattleModeMenu.unity";

    // UI scales the menu applies in the supported screen modes: pixel perfect integer steps, proportional and
    // stretched windows (the menu scales its panels uniformly, so the layout must hold at any of them).
    static readonly float[] UiScales = { 0.75f, 1f, 1.25f, 1.3333f, 1.5f, 2f, 2.5f };

    // Serialized values of the BattleModeMenu component in the scene, so the test follows what the game uses.
    static string MenuComponentYaml()
    {
        string yaml = File.ReadAllText(ScenePath);
        int team = yaml.IndexOf("  teamRowSize:", System.StringComparison.Ordinal);
        Assert.Greater(team, 0, "BattleModeMenu team layout not found in the scene");
        int start = yaml.LastIndexOf("--- !u!", team, System.StringComparison.Ordinal);
        int end = yaml.IndexOf("--- !u!", team, System.StringComparison.Ordinal);
        return yaml.Substring(start, (end < 0 ? yaml.Length : end) - start);
    }

    static float Float(string yaml, string field)
    {
        var match = Regex.Match(yaml, "^  " + field + @": (-?[\d.]+)\r?$", RegexOptions.Multiline);
        Assert.IsTrue(match.Success, field);
        return float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    static Vector2 Vector(string yaml, string field)
    {
        var match = Regex.Match(yaml, "^  " + field + @": \{x: (-?[\d.]+), y: (-?[\d.]+)\}", RegexOptions.Multiline);
        Assert.IsTrue(match.Success, field);
        return new Vector2(float.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
            float.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
    }

    [Test]
    public void TeamMembersStayInsideTheirLaneWithoutOverlappingInEveryScreenMode()
    {
        string yaml = MenuComponentYaml();
        Vector2 lane = Vector(yaml, "teamRowSize");
        float spacing = Float(yaml, "teamMemberSpacing");
        float centerOffsetX = Float(yaml, "teamMembersCenterOffsetX");
        Vector2 labelOffset = Vector(yaml, "teamLabelOffsetMin");
        Vector2 labelSize = Vector(yaml, "teamLabelSize");
        float designUpscale = Float(yaml, "designUpscale");
        float labelRight = -lane.x * 0.5f + labelOffset.x + labelSize.x;

        var host = new GameObject("TeamLayoutSkins");
        host.SetActive(false);
        try
        {
            var skins = host.AddComponent<BomberSkinSelectMenu>();
            int checkedCharacters = 0;
            foreach (BomberCharacter character in System.Enum.GetValues(typeof(BomberCharacter)))
            foreach (BomberSkin skin in System.Enum.GetValues(typeof(BomberSkin)))
            {
                Rect bounds = skins.GetBattleModeTeamMemberPixelBounds(character, skin);
                Assert.Greater(bounds.width, 0f, $"{character} {skin}");
                Assert.Greater(bounds.height, 0f, $"{character} {skin}");
                checkedCharacters++;
                float unit = BattleModeMenu.FitTeamMemberUnit(bounds, lane.y, spacing, designUpscale);
                Assert.LessOrEqual(unit, designUpscale, "members never grow past the menu's design scale");

                foreach (float scale in UiScales)
                for (int count = 1; count <= GameSession.MaxPlayerId; count++)
                {
                    float previousRight = float.NegativeInfinity;
                    for (int index = 0; index < count; index++)
                    {
                        Vector2 pivot = BattleModeMenu.GetTeamMemberSlotCenter(index, count, centerOffsetX, spacing) +
                            BattleModeMenu.GetTeamMemberPivotOffset(bounds, unit);
                        // Drawn area of every pose (walk, idle, whole victory animation) in screen units.
                        float xMin = (pivot.x + bounds.xMin * unit) * scale, xMax = (pivot.x + bounds.xMax * unit) * scale;
                        float yMin = (pivot.y + bounds.yMin * unit) * scale, yMax = (pivot.y + bounds.yMax * unit) * scale;
                        string where = $"{character} {skin} scale {scale} member {index + 1}/{count}";
                        Assert.GreaterOrEqual(yMin, -lane.y * 0.5f * scale - 0.01f, where + " below the lane");
                        Assert.LessOrEqual(yMax, lane.y * 0.5f * scale + 0.01f, where + " above the lane");
                        Assert.GreaterOrEqual(xMin, labelRight * scale - 0.01f, where + " over the team name");
                        Assert.LessOrEqual(xMax, lane.x * 0.5f * scale + 0.01f, where + " right of the lane");
                        Assert.GreaterOrEqual(xMin, previousRight - 0.01f, where + " overlaps the previous member");
                        previousRight = xMax;
                    }
                }
            }
            Assert.Greater(checkedCharacters, 0);
        }
        finally
        {
            Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void RuleConfigLabelsNeverReachTheValueColumnInAnyLanguageOrScreenMode()
    {
        string yaml = MenuComponentYaml();
        float fontSize = Float(yaml, "ruleFontSize");
        Vector2 labelOffset = Vector(yaml, "ruleLabelOffset"), labelSize = Vector(yaml, "ruleLabelSize");
        Vector2 valueOffset = Vector(yaml, "ruleValueOffset"), valueSize = Vector(yaml, "ruleValueSize");
        BattleModeMenu.GetRuleColumns(labelOffset, labelSize, valueOffset, valueSize, fontSize,
            out float labelLeft, out float labelWidth, out float valueLeft, out float valueWidth);
        Assert.Greater(labelWidth, 0f);
        Assert.Greater(valueWidth, 0f);

        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Font/PressStart2P-Regular SDF.asset");
        Assert.IsNotNull(font, "rule font");
        var go = new GameObject("RuleLayoutProbe", typeof(RectTransform), typeof(TextMeshProUGUI));
        try
        {
            var probe = go.GetComponent<TextMeshProUGUI>();
            probe.font = font;
            probe.fontStyle = FontStyles.Bold; // the option style forces bold
            probe.textWrappingMode = TextWrappingModes.NoWrap;
            probe.richText = true;
            LocalizedTmpFontFallback.Apply(probe, includeJapanese: true);

            foreach (GameLanguage language in System.Enum.GetValues(typeof(GameLanguage)))
            {
                BattleModeMenu.GetRuleConfigTexts(language, out string[] labels, out string[] values);
                Assert.AreEqual(8, labels.Length);
                float size = BattleModeMenu.FitRuleFontSize(probe, labels, values, fontSize, labelWidth, valueWidth);
                Assert.LessOrEqual(size, fontSize);
                Assert.GreaterOrEqual(size, fontSize * 0.6f, $"{language}: rule text shrunk too much");
                probe.fontSize = size;
                foreach (float scale in UiScales)
                {
                    foreach (string label in labels)
                    {
                        float width = probe.GetPreferredValues(label, float.PositiveInfinity, float.PositiveInfinity).x;
                        Assert.Less((labelLeft + width) * scale, valueLeft * scale, $"{language} '{label}' reaches the value column at scale {scale}");
                    }
                    foreach (string value in values)
                    {
                        float width = probe.GetPreferredValues(value, float.PositiveInfinity, float.PositiveInfinity).x;
                        Assert.LessOrEqual((valueLeft + width) * scale, BattleModeMenu.RuleValueRightLimit * scale + 0.01f,
                            $"{language} '{value}' passes the frame at scale {scale}");
                    }
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
}
