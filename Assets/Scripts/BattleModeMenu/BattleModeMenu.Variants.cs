using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class BattleModeMenu
{
    private RectTransform variantPanel;
    private Image variantThumbnail;
    private TextMeshProUGUI variantStageNumber, variantStageName;
    private int previewStage = BattleArenaLayout.None;
    private Image variantMap;
    private RectTransform variantHand;
    private AnimatedSpriteRenderer variantHandRenderer;
    private readonly TextMeshProUGUI[] variantLabels = new TextMeshProUGUI[BattleArenaLayout.Count];
    private readonly Image[] variantStarts = new Image[6];
    private Sprite variantMarker;
    private CanvasGroup variantContent;
    private enum ThumbnailSlot { Carousel, Variant, Settings }
    private ThumbnailSlot thumbnailSlot;
    private Vector2 thumbnailStart, thumbnailStartSize;
    private RectTransform visibleThumbnail;
    private float thumbnailMovedAt = float.NegativeInfinity;

    // Carry the last rendered pose across the three independently scaled menu roots.
    // A quick reversal starts at the current pose rather than the previous endpoint.
    private float PlaceThumbnail(RectTransform image, ThumbnailSlot slot, Vector2 position, Vector2 size)
    {
        if (slot != thumbnailSlot)
        {
            bool animate = visibleThumbnail && (slot == ThumbnailSlot.Variant || thumbnailSlot == ThumbnailSlot.Variant);
            thumbnailMovedAt = animate ? Time.unscaledTime : float.NegativeInfinity;
            if (animate)
            {
                Vector2 from = thumbnailSlot == ThumbnailSlot.Settings ? specificSettingsRootOffset : stageSelectRootOffset;
                Vector2 to = slot == ThumbnailSlot.Settings ? specificSettingsRootOffset : stageSelectRootOffset;
                thumbnailStart = visibleThumbnail.anchoredPosition + (from - to) / Mathf.Max(currentUiScale, 0.01f);
                thumbnailStartSize = visibleThumbnail.sizeDelta;
            }
            thumbnailSlot = slot;
        }

        visibleThumbnail = image;
        float progress = Mathf.Clamp01((Time.unscaledTime - thumbnailMovedAt) / 0.32f);
        float eased = Mathf.SmoothStep(0, 1, progress);
        image.anchoredPosition = Vector2.Lerp(thumbnailStart, position, eased);
        image.sizeDelta = Vector2.Lerp(thumbnailStartSize, size, eased);
        return progress;
    }
    private int displayedVariant = -1;

    // ----- Stages made by the player -----

    // Observers of an online room see the owner's stages.
    private string[] observedStageNames;
    private string observedStage;
    private int observedOwnCount, observedPickCount;
    private bool ObservingMenu => observedStageNames != null;
    private int OwnStageCount => ObservingMenu ? observedOwnCount : SaveSystem.OwnBattleStages;
    private int PickedStageCount => ObservingMenu ? observedPickCount : SaveSystem.BattleCustomStages.Count - SaveSystem.OwnBattleStages;

    // The last entry of the carousel. Offline its list begins with the way to the page that has all of them.
    // A room is already running, so there the list only has what the owner brought.
    private const int CommunityEntry = BattleArenaLayout.Last + 1;
    private static bool CanVisitCommunity => !Assets.Scripts.Netcode.NetSync.IsOnline;
    private static int FirstPick => CanVisitCommunity ? 1 : 0;

    private static bool IsMadeStage(int stage) => stage is BattleArenaLayout.CustomStage or CommunityEntry;
    private static bool HasStageList(int stage) => stage == CommunityEntry || BattleArenaLayout.HasVariants(stage);
    private bool CanChooseStage(int stage) => stage == CommunityEntry ? CanVisitCommunity || PickedStageCount > 0 : SaveSystem.IsBattleModeStageUnlocked(stage);

    private int VariantCount(int stage) => stage switch
    {
        BattleArenaLayout.CustomStage => Mathf.Max(1, OwnStageCount),
        CommunityEntry => Mathf.Max(1, PickedStageCount + FirstPick),
        _ => BattleArenaLayout.Count
    };

    // The place of a row among all made stages. Negative for the row that opens the community.
    private int RowToStage(int stage, int row) => stage != CommunityEntry ? row : row < FirstPick ? -1 : OwnStageCount + row - FirstPick;

    private int ChosenRow(int stage)
    {
        var settings = SaveSystem.BattleConfigurationData;
        int row = settings.battleModeStageIndex != BattleArenaLayout.CustomStage ? 0
            : stage == CommunityEntry ? settings.battleVariant - OwnStageCount + FirstPick : settings.battleVariant;
        return row >= 0 && row < VariantCount(stage) ? row : 0;
    }

    private void FocusChosenStage()
    {
        int stage = SaveSystem.GetBattleModeStageIndex();
        if (stage == BattleArenaLayout.CustomStage && SaveSystem.BattleConfigurationData.battleVariant >= OwnStageCount) stage = CommunityEntry;
        if (ReturnToCommunity)
        {
            stage = CommunityEntry;
            variantChoice = PickedStageCount > 0 ? ChosenRow(stage) + 1 : 0;
        }
        ReturnToCommunity = false;
        selectedStageIndex = Mathf.Clamp(stage - FirstStage, 0, GetBattleStageCount() - 1);
    }

    private System.Collections.IEnumerator VisitCommunity()
    {
        confirmed = true;
        yield return FadeOutRoutine();
        StageEditorController.OpenCommunityNext = CommunityStage.Battle;
        LoadScene(StageTestPlay.EditorScene);
        while (true) yield return null; // The flow of the match ends here.
    }

    private string MadeStageName(int stage, int row)
    {
        if (ObservingMenu) return row < observedStageNames.Length ? observedStageNames[row] : "";
        int index = RowToStage(stage, row);
        return index < 0 ? StageText.Get("CommunityFind") : index < SaveSystem.BattleCustomStages.Count ? SaveSystem.BattleCustomStages[index].name : "";
    }

    private CustomStage shownCustomStage;
    private Sprite settingsPreview;
    private string settingsPreviewOf;

    private CustomStage MadeStageAt(int stage, int row)
    {
        if (ObservingMenu) return string.IsNullOrEmpty(observedStage) ? null : CustomStage.FromJson(observedStage);
        int index = RowToStage(stage, row);
        return index >= 0 && index < SaveSystem.BattleCustomStages.Count ? SaveSystem.BattleCustomStages[index] : null;
    }

    private string GetBattleStageTitle(int stage) => stage == CommunityEntry ? StageText.Get("Community") : string.Format(GameTextDatabase.Common.Stage, stage);

    // The last screen before the match shows the chosen stage itself.
    private Sprite GetSettingsThumbnail(int stage)
    {
        if (stage != BattleArenaLayout.CustomStage) return GetBattleStageThumbnail(stage);
        string json = SaveSystem.BattleConfigurationData.battleCustomStage;
        if (json != settingsPreviewOf || !settingsPreview)
        {
            var custom = CustomStage.FromJson(json);
            if (custom == null) return GetBattleStageThumbnail(stage);
            ReleaseVariantSprite(settingsPreview);
            settingsPreview = StagePainter.Preview(custom);
            settingsPreviewOf = json;
        }
        return settingsPreview;
    }

    private void ShowCustomVariants(int stage, int index)
    {
        int count = VariantCount(stage);
        // Five names fit. The list follows the hand.
        int first = Mathf.Clamp(index - 2, 0, Mathf.Max(0, count - variantLabels.Length));
        for (int i = 0; i < variantLabels.Length; i++)
        {
            string more = i == 0 && first > 0 || i == variantLabels.Length - 1 && first + variantLabels.Length < count ? " <color=#8f86a6>...</color>" : "";
            variantLabels[i].text = first + i < count ? $"<noparse>{MadeStageName(stage, first + i)}</noparse>{more}" : "";
        }
        variantStageNumber.text = stage == CommunityEntry ? GetBattleStageTitle(stage) : $"{GetBattleStageTitle(stage)} - {index + 1}/{count}";
        variantStageName.text = $"<noparse>{MadeStageName(stage, index)}</noparse>";
        shownCustomStage = MadeStageAt(stage, index);
        ReleaseVariantSprite(variantPreviews[0]);
        variantMap.sprite = variantPreviews[0] = shownCustomStage != null ? StagePainter.Preview(shownCustomStage) : null;
        variantMap.rectTransform.sizeDelta = new Vector2(416, 352);
        variantMap.color = shownCustomStage != null ? Color.white : Color.clear;
        if (stage == CommunityEntry && RowToStage(stage, index) < 0)
        {
            variantMap.sprite = GetBattleStageThumbnail(stage);
            variantMap.rectTransform.sizeDelta = new Vector2(336, 336);
            variantMap.color = Color.white;
        }
        for (int i = 0; i < variantStarts.Length; i++)
        {
            variantStarts[i].enabled = shownCustomStage != null;
            if (shownCustomStage == null) continue;
            int cell = shownCustomStage.spawns[i];
            variantStarts[i].rectTransform.sizeDelta = Vector2.one * 42;
            variantStarts[i].rectTransform.anchoredPosition = new Vector2(cell % CustomStage.Width - 6, 5 - cell / CustomStage.Width) * 32;
        }
        PointAtVariant(index - first);
    }

    private void PointAtVariant(int row)
    {
        for (int i = 0; i < variantLabels.Length; i++)
            variantLabels[i].color = i == row ? new Color32(255, 228, 107, 255) : Color.white;
        variantHand.anchoredPosition = variantLabels[row].rectTransform.anchoredPosition + Vector2.left * 44;
        variantHandRenderer?.SetExternalBaseLocalPosition(variantHand.localPosition);
    }

    private static RectTransform VariantGroup(Transform parent, string name)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchoredPosition = Vector2.zero;
        return rect;
    }

    private TextMeshProUGUI VariantLabel(string label, float left, float top, float width, int size)
    {
        var text = CreateStageText((RectTransform)variantContent.transform, label, TextAlignmentOptions.MidlineLeft);
        text.text = label;
        ApplySpecificSettingsTextStyle(text);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.rectTransform.pivot = new Vector2(0, 0.5f);
        text.rectTransform.anchoredPosition = new Vector2(left, top);
        text.rectTransform.sizeDelta = new Vector2(width, 52);
        text.fontSize = size;
        text.fontSizeMin = 18;
        text.fontSizeMax = size;
        text.enableAutoSizing = true;
        return text;
    }

    private void BuildVariantPanel()
    {
        variantPanel = VariantGroup(stageSelectRoot, "VariantSelect");
        var content = VariantGroup(variantPanel, "Options");
        variantContent = content.gameObject.AddComponent<CanvasGroup>();
        variantContent.blocksRaycasts = false;
        variantThumbnail = CreateStageThumbnail(variantPanel, "SelectedStage");
        variantStageNumber = VariantLabel("StageNumber", -308, 248, 320, 24);
        variantStageName = VariantLabel("StageName", -308, 200, 344, 32);
        variantMap = CreateStageThumbnail(content, "Layout");
        variantMap.rectTransform.anchoredPosition = new Vector2(-192, -60);
        variantMap.rectTransform.sizeDelta = new Vector2(480, 416);
        variantMarker = CreateSpawnMarker();
        for (int i = 0; i < variantStarts.Length; i++)
        {
            var marker = new GameObject($"Start{i + 1}", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            marker.transform.SetParent(variantMap.transform, false);
            marker.rectTransform.sizeDelta = new Vector2(56, 56);
            marker.sprite = variantMarker;
            marker.raycastTarget = false;
            variantStarts[i] = marker;
        }
        for (int i = 0; i < variantLabels.Length; i++)
            variantLabels[i] = VariantLabel($"Variant{i}", 140, 192 - 96 * i, 312, 32);
        variantHand = CreateSettingsHand(content, "VariantCursor", out variantHandRenderer);
        variantHand.gameObject.SetActive(true);
    }

    private bool UpdateVariantPanel()
    {
        bool open = variantChoice > 0;
        if (open != (variantPanel != null && variantPanel.gameObject.activeSelf))
        {
            if (open && variantPanel == null) BuildVariantPanel();
            variantPanel.gameObject.SetActive(open);
            stageCarouselViewport.gameObject.SetActive(!open);
            stageTitleText.gameObject.SetActive(!open);
            stageNameText.gameObject.SetActive(!open);
            if (open)
            {
                stageWinCheckImage.gameObject.SetActive(false);
                HideStageLockedHint();
                displayedVariant = -1;
            }
            UpdatePromptTitle();
            ApplyCurrentBackgroundSprite(true);
        }
        if (!open) return false;

        float progress = PlaceThumbnail(variantThumbnail.rectTransform, ThumbnailSlot.Variant,
            new Vector2(-384, 224), new Vector2(112, 112));
        variantContent.alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 1f, progress));

        int stage = SelectedStage;
        bool custom = IsMadeStage(stage);
        if (previewStage != stage)
        {
            // Made stages are pictures of the arena alone. The others include the border.
            variantMap.rectTransform.sizeDelta = custom ? new Vector2(416, 352) : new Vector2(480, 416);
            variantMap.color = Color.white;
            foreach (var marker in variantStarts) marker.enabled = true;
            for (int i = 0; i < variantPreviews.Length; i++)
            {
                ReleaseVariantSprite(variantPreviews[i]);
                variantPreviews[i] = null;
            }
            previewStage = stage;
            displayedVariant = -1;
            variantThumbnail.sprite = GetBattleStageThumbnail(stage);
            variantStageNumber.text = GetBattleStageTitle(stage);
            variantStageName.text = GetBattleStageDisplayName(stage);
            var names = VariantNames(stage);
            if (!custom) for (int i = 0; i < names.Length; i++) variantLabels[i].text = names[i];
        }

        int index = variantChoice - 1;
        if (custom && (displayedVariant != index || shownCustomStage == null && !string.IsNullOrEmpty(observedStage)))
        {
            displayedVariant = index;
            ShowCustomVariants(stage, index);
        }
        else if (displayedVariant != index)
        {
            displayedVariant = index;
            variantMap.sprite = GetVariantPreview(index);
            for (int i = 0; i < variantStarts.Length; i++)
            {
                var point = BattleArenaLayout.Spawn(index, i, stage);
                Vector2 center = new Vector2(point.x - 6, 5 - point.y) * 32;
                bool cornerArrow = stage == 6 && index == 0 && i < 4;
                variantStarts[i].rectTransform.sizeDelta = Vector2.one * (cornerArrow ? 28 : stage is 6 or 7 ? 42 : 56);
                if (cornerArrow)
                    center += new Vector2(Mathf.Sign(center.x), Mathf.Sign(center.y)) * 24;
                variantStarts[i].rectTransform.anchoredPosition = center;
            }
            PointAtVariant(index);
        }
        float alpha = 0.68f + 0.32f * Mathf.Cos(Time.unscaledTime * Mathf.PI);
        foreach (var marker in variantStarts) marker.color = new Color(1, 1, 1, alpha);
        return true;
    }

    private static Sprite VariantSprite(int width, int height, Color32[] pixels)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
    }

    private Sprite GetVariantPreview(int variant)
    {
        if (variantPreviews[variant]) return variantPreviews[variant];
        // A stable sample for the menu, independent of the authoritative round seed.
        var drawing = BuiltInArenas.Has(previewStage) ? BuiltInArenas.Map(previewStage, variant) : null;
        var foes = BuiltInArenas.Foes(previewStage, variant);
        int mechanic = BattleArenaLayout.ArenaMechanic(previewStage, variant);
        var placements = BattleArenaLayout.PlacementCells(variant, 42, previewStage);
        const int width = 120, height = 104;
        var pixels = new Color32[width * height];
        Color32 ink = new(20, 13, 28, 255);
        Color32 floor = new(42, 26, 49, 255);
        Color32 pillar = new(153, 153, 153, 255);
        Color32 shine = new(225, 225, 225, 255);
        Color32 shade = new(82, 82, 82, 255);
        bool items = BattleArenaLayout.StartsWithItems(previewStage, variant);
        Color32 brick = items ? new(180, 108, 46, 255) : new(193, 139, 95, 255);
        Color32 rim = items ? new(255, 202, 88, 255) : new(238, 191, 143, 255);
        for (int y = -1; y <= 11; y++)
        for (int x = -1; x <= 13; x++)
        {
            bool wall = x < 0 || x >= 13 || y < 0 || y >= 11 || BattleArenaLayout.IsWall(variant, x, y, previewStage);
            char piece = drawing != null && x is >= 0 and < 13 && y is >= 0 and < 11 ? drawing[y][x] : '.';
            string foe = BuiltInArenas.IsFoe(piece) ? foes.Find(item => item.cell == new Vector2Int(x, y)).kind : null;
            char conveyor = previewStage == 5 && !wall ? BattleArenaLayout.ConveyorCell(variant, x, y)
                : StageGimmick.Belts.IndexOf(piece) >= 0 ? piece : '.';
            char track = previewStage == 12 && !wall ? BattleArenaLayout.PortalTrack(variant, x, y) : '.';
            bool junction = char.IsLower(track) || previewStage == 9 && !wall && BattleArenaLayout.IsRailJunction(variant, x, y);
            bool grate = previewStage == 15 && x is >= 0 and < 13 && y is >= 0 and < 11 &&
                BattleArenaLayout.IsGrate(variant, x, y);
            char magnetCell = previewStage == 14 && x is >= 0 and < 13 && y is >= 0 and < 11
                ? BattleArenaLayout.MagnetZoneCell(variant, x, y) : '.';
            int magnet = BattleArenaLayout.MagnetDirection(magnetCell);
            bool lightSwitch = previewStage == 13 && !wall && BattleArenaLayout.IsLightSwitch(variant, x, y);
            bool railButton = track == '!' || previewStage == 9 && !wall && BattleArenaLayout.IsRailButton(variant, x, y);
            int rail = previewStage == 9 && !wall ? BattleArenaLayout.RailTile(variant, x, y) : -1;
            if (previewStage == 12 && !wall)
            {
                // Convert the toy train stop orientations to the shared miniature palette.
                rail = BattleArenaLayout.PortalRailTile(variant, x, y, false) switch
                {
                    0 => 9, 7 => 8, 8 => 10, 9 => 7, 10 => -1, var other => other
                };
            }
            bool bush = previewStage == 8 && !wall && BattleArenaLayout.IsBushCenter(variant, x, y);
            char portal = track == 'K' ? 'P' : mechanic == 7 && !wall ? BattleArenaLayout.PortalColor(variant, x, y, previewStage) : '\0';
            char arrow = mechanic == 6 && !wall ? BattleArenaLayout.ArrowCell(variant, x, y, previewStage) : '.';
            var step = BattleArenaLayout.ConveyorStep(mechanic == 6 ? BattleArenaLayout.ArrowHeading(arrow) : conveyor);
            bool spring = previewStage == 4 && !wall && BattleArenaLayout.IsSpring(variant, x, y);
            bool crater = previewStage == 19 && x is >= 0 and < 13 && y is >= 0 and < 11 &&
                BattleArenaLayout.VolcanoField[variant][y][x] == 'O';
            char reef = previewStage == 20 && !wall ? BattleArenaLayout.ReefDevice(variant, x, y) :
                previewStage == 21 ? BattleArenaLayout.PyramidFlow(variant, x, y) : '.';
            bool tomb = previewStage == 21 && wall && BattleArenaLayout.IsPyramid(variant, x, y);
            bool worm = tomb && BattleArenaLayout.PyramidField[variant][y][x] == 'W';
            var flow = BattleArenaLayout.ReefStep(reef);
            bool coral = previewStage == 20 && wall && BattleArenaLayout.IsCoral(variant, x, y);
            char furnace = previewStage == 18 && x is >= 0 and < 13 && y is >= 0 and < 11
                ? BattleArenaLayout.BoilerRoom[variant][y][x] : '.';
            int fuse = furnace is >= 'a' and <= 'z' ? BattleMode18BoilerController.Preview(variant,x,y) :
                previewStage == 3 && !wall ? BattleArenaLayout.PowderTile(variant, x, y) : -1;
            bool occupied = placements.Contains(new Vector3Int(x, y, 0));
            for (int v = 0; v < 8; v++)
            for (int u = 0; u < 8; u++)
            {
                Color32 color = ink;
                if (wall && u < 7 && v < 7)
                    color = u == 6 || v == 6 ? shade : u == 0 || v == 0 ? shine : pillar;
                else if (occupied && items && Mathf.Abs(u - 3) + Mathf.Abs(v - 3) <= 2)
                    color = v < 3 ? shine : v == 3 ? rim : brick;
                else if (occupied && !items && u >= 1 && u <= 5 && v >= 1 && v <= 5)
                    color = u == 1 || v == 1 ? rim : brick;
                else if (!wall && u < 7 && v < 7) color = floor;
                if (tomb)
                    color = worm && (u - 3) * (u - 3) + (v - 3) * (v - 3) <= 8
                        ? v == 3 && u is 2 or 4 ? shine : new Color32(228, 108, 10, 255)
                        : (u + v * 2) % 6 == 0 ? shade : new Color32(196, 172, 92, 255);
                if (coral && u < 7 && v < 7)
                    color = (u * 3 + v * 5 + x) % 7 < 3 ? new Color32(236, 72, 122, 255) : new Color32(74, 150, 40, 255);
                if (reef == 'G' && u < 7 && v < 7)
                {
                    // A water jet that opens into drops.
                    int side = Mathf.Abs(u - 3);
                    if (side == 0 && v >= 1 || side == 1 && v >= 3 || side == 2 && v is 1 or 2 or 6)
                        color = side == 0 ? shine : new Color32(59, 193, 225, 255);
                }
                else if (reef != '.' && u < 7 && v < 7)
                {
                    // Two chevrons pointing with the current.
                    int along = flow.x != 0 ? (u - 3) * flow.x : (3 - v) * flow.y;
                    int side = Mathf.Abs(flow.x != 0 ? v - 3 : u - 3);
                    if (along + side is 0 or 1 or 3)
                        color = along + side == 3 ? shine : new Color32(236, 232, 142, 255);
                }
                if (grate && u < 7 && v < 7)
                {
                    if (u is >= 1 and <= 5 && v is >= 1 and <= 5)
                        color = v is 2 or 4 ? shade : ink;
                    if (v == 3 && u is >= 1 and <= 5)
                        color = u == 3 ? new Color32(255, 231, 108, 255) : new Color32(255, 110, 40, 255);
                }
                if (magnet >= 0 && u < 7 && v < 7)
                {
                    // Horseshoe opening follows the direction of the pull.
                    int along = magnet switch { 0 => 6 - u, 1 => 6 - v, 2 => u, _ => v };
                    int across = magnet is 0 or 2 ? v : u;
                    color = ink;
                    if ((across is 1 or 2 or 4 or 5 && along is >= 1 and <= 5) ||
                        (across == 3 && along is 0 or 1))
                        color = along == 5 ? shine : new Color32(55, 191, 255, 255);
                }
                if (magnetCell == 'D' && u < 7 && v < 7)
                {
                    if (u is >= 1 and <= 5 && v is >= 2 and <= 6)
                        color = v == 4 ? shine : u % 2 == 0 ? new Color32(152, 27, 37, 255) : new Color32(255, 69, 45, 255);
                    if (v == 1 && u == 3) color = rim;
                    if (v == 0 && u == 4) color = new Color32(255, 224, 54, 255);
                }
                if (magnetCell == 'F' && u < 7 && v < 7)
                {
                    int dx = Mathf.Abs(u - 3);
                    if ((v is 3 or 4 && dx <= 2) || (v is 2 or 5 && dx <= 1) ||
                        (u == 3 && v < 2) || (v == 2 && u == 5))
                        color = dx == 0 && v >= 3 ? shine : v >= 4
                            ? new Color32(255, 92, 25, 255) : new Color32(255, 211, 46, 255);
                }
                if (lightSwitch && u < 7 && v < 7)
                {
                    // A bulb with a bright filament and a two-pixel socket.
                    if ((v is 1 or 2 && u is >= 1 and <= 5) || (v is 0 or 3 or 4 && u is >= 2 and <= 4))
                        color = u == 2 && v == 1 ? shine : new Color32(255, 224, 68, 255);
                    if (v == 5 && u is >= 2 and <= 4) color = new Color32(255, 144, 39, 255);
                    if (v == 6 && u == 3) color = shine;
                }
                if (railButton && u < 7 && v < 7)
                {
                    color = u == 6 || v == 6 ? new Color32(21, 73, 45, 255) : new Color32(40, 187, 99, 255);
                    if ((v is 2 or 4 && u is >= 1 and <= 5) || (u == 2 && v == 1) || (u == 4 && v == 5))
                        color = shine;
                }
                if (rail >= 0)
                {
                    bool horizontal = rail is 0 or 2 || (u <= 5 && rail is 4 or 6 or 7) ||
                                      (u >= 2 && rail is 3 or 5 or 9);
                    bool vertical = rail == 1 || (v <= 5 && rail is 3 or 4 or 8) ||
                                    (v >= 2 && rail is 5 or 6 or 10);
                    if ((horizontal && v is 2 or 5) || (vertical && u is 2 or 5))
                        color = new Color32(218, 171, 84, 255);
                    if (junction && (track is 'g' or 'd' ? v is 2 or 5 : v >= 3 && u is 2 or 5))
                        color = new Color32(60, 211, 151, 255);
                    if (occupied && u is 3 or 4 && v is 3 or 4)
                        color = u == 3 ? rim : brick;
                    if (rail >= 7 && (rail is 7 or 9 ? u is 3 or 4 : v is 3 or 4))
                        color = new Color32(248, 67, 51, 255);
                    if (rail == 0 && u is >= 1 and <= 6)
                    {
                        if (v is 1 or 2) color = new Color32(255, 234, 119, 255);
                        else if (v is 3 or 4) color = new Color32(230, 112, 38, 255);
                        else if (v == 6 && u is 2 or 5) color = shine;
                    }
                }
                if (bush && u < 7 && v > 0 && v < 7 && (u > 0 && u < 6 || v >= 3 && v <= 5))
                    color = v == 6 || u == 6 ? new Color32(12, 76, 58, 255) :
                        (u + v) % 3 == 0 ? new Color32(174, 236, 80, 255) : new Color32(47, 174, 75, 255);
                if (bush && u is >= 2 and <= 4 && v is >= 2 and <= 4 && BattleArenaLayout.HasBushOpening(variant, x, y))
                    color = new Color32(37, 146, 224, 255);
                if (portal != '\0')
                {
                    int dx = Mathf.Abs(u - 3), dy = Mathf.Abs(v - 3);
                    int radius = dx * dx + dy * dy;
                    if (radius <= 12) color = ink;
                    if (radius <= 8)
                    {
                        color = portal switch
                        {
                            'P' => new Color32(64, 130, 255, 255),
                            'B' => new Color32(61, 92, 255, 255),
                            'R' => new Color32(244, 49, 50, 255),
                            _ => new Color32(43, 209, 77, 255)
                        };
                        if (dx + dy == 1 || (u == 2 && v == 2)) color = shine;
                    }
                }
                else if (mechanic == 6 && step != Vector3Int.zero)
                {
                    int along = (u - 3) * step.x - (v - 3) * step.y;
                    int across = Mathf.Abs((u - 3) * step.y + (v - 3) * step.x);
                    bool turns = BattleArenaLayout.TurnsOnBlast(arrow);
                    if (u < 7 && v < 7)
                    {
                        color = turns ? new Color32(91, 59, 17, 255) : new Color32(28, 93, 85, 255);
                        if ((across == 0 && along >= -2) || (along >= 0 && along + across <= 3))
                            color = turns ? new Color32(255, 215, 68, 255) : new Color32(255, 129, 207, 255);
                    }
                }
                else if (step != Vector3Int.zero)
                {
                    int along = (u - 3) * step.x - (v - 3) * step.y;
                    int across = Mathf.Abs((u - 3) * step.y + (v - 3) * step.x);
                    color = across > 3 ? ink : new Color32(26, 79, 105, 255);
                    if (across <= 2 && along + across is 1 or 2)
                        color = new Color32(108, 239, 255, 255);
                }
                else if (conveyor is 'R' or 'F' && u < 7 && v < 7)
                {
                    bool reverse = conveyor == 'R';
                    color = reverse ? new Color32(167, 52, 110, 255) : new Color32(182, 103, 18, 255);
                    bool glyph = reverse
                        ? (v == 2 && u is >= 1 and <= 5) || (v == 4 && u is >= 1 and <= 5) ||
                          (u == 2 && v is 1 or 3) || (u == 4 && v is 3 or 5)
                        : (v is 1 or 2 && u == 4 - v) || (v == 3 && u is >= 2 and <= 4) ||
                          (v is 4 or 5 && u == 8 - v);
                    if (glyph) color = reverse ? new Color32(255, 205, 238, 255) : new Color32(255, 240, 112, 255);
                }
                if (spring)
                {
                    // Red cap, cyan coil and foot at the native 8-pixel cell size.
                    if (v == 0 && u is >= 1 and <= 5) color = new Color32(255, 196, 168, 255);
                    else if (v == 1 && u <= 6) color = new Color32(250, 72, 78, 255);
                    else if (v is 2 or 4 && u is >= 2 and <= 4) color = new Color32(159, 249, 255, 255);
                    else if ((v == 3 && u == 4) || (v == 5 && u == 2) || (v == 6 && u is >= 1 and <= 5))
                        color = new Color32(59, 193, 225, 255);
                }
                if (drawing != null) color = DrawPiece(drawing, piece, foe, x, y, u, v, color);
                if (crater && u is >= 1 and <= 6 && v is >= 1 and <= 6)
                    color = v > 3 && u is 3 or 4 ? new Color32(255, 227, 53, 255) : new Color32(237, 54, 12, 255);
                if (furnace is 'O' or '!')
                {
                    int radius = Mathf.Abs(2*u-7) + Mathf.Abs(2*v-7);
                    if (radius <= 8) color = radius <= 4 ? shine : new Color32(251, 65, 16, 255);
                    if (furnace == 'O' && u is 2 or 5) color = ink;
                }
                if (fuse >= 0)
                {
                    bool horizontal = v is 3 or 4 && (fuse < 2 || (fuse is 4 or 7 && u >= 3) || (fuse is 5 or 6 && u <= 4));
                    bool vertical = u is 3 or 4 && (fuse is 2 or 3 || (fuse is 4 or 5 && v >= 3) || (fuse is 6 or 7 && v <= 4));
                    if (horizontal || vertical)
                        color = new Color32(255, 149, 43, 255);
                }
                if (previewStage == 17 && y == -1 && BattleMode17TractorController.IsEntry(variant, x))
                {
                    if (v <= 2 && u is >= 2 and <= 5) color = new Color32(242, 45, 122, 255);
                    else if (v is 3 or 4 && u is 0 or 7) color = ink;
                    else if (v is 3 or 4) color = shine;
                    else if (v >= 5 && Mathf.Abs(u - 3) <= 7 - v) color = new Color32(255, 211, 41, 255);
                }
                // Launchers on the top rim and matching crosshairs on the floor.
                if (mechanic == 2 && (x == 6 || (previewStage != 2 && x is 2 or 10)))
                {
                    if (y == -1)
                    {
                        if (u is >= 1 and <= 5 && v <= 3) color = v == 3 ? shade : ink;
                        if ((v is 4 or 5 && u == 3) || (v == 5 && u is 2 or 4) || (v == 6 && u == 3))
                            color = new Color32(255, 75, 32, 255);
                        if (v == 1 && u == 2) color = shine;
                    }
                    int targetRow = previewStage == 2 ? 6 : x == 2 ? 2 : x == 6 ? 6 : 8;
                    if (y == targetRow && !wall)
                    {
                        int distance = (u - 3) * (u - 3) + (v - 3) * (v - 3);
                        if (distance is 4 or 5 || (distance == 9 && (u == 3 || v == 3)))
                            color = new Color32(255, 56, 51, 255);
                        if (distance == 0) color = shine;
                    }
                }
                pixels[(height - 1 - (y + 1) * 8 - v) * width + (x + 1) * 8 + u] = color;
            }
        }
        return variantPreviews[variant] = VariantSprite(width, height, pixels);
    }

    // Pieces of the ice and electric arenas in the 8-pixel cells of the shared miniature.
    private static readonly Dictionary<char, string[]> pieceArt = new()
    {
        [StageGimmick.HiddenFragile] = new[] { "iiiiiii", "iIiiwii", "iiwiwii", "iiiwiii", "iiwiwii", "iwiiiIi", "iiiiiii" },
        [StageGimmick.SnowBall] = new[] { "..www..", ".wwwwI.", "wwwwwwI", "wwwwwwI", "wwwwwII", ".wwwII.", "..III.." },
        [StageGimmick.Torch] = new[] { "...y...", "..yo...", "..yoy..", "..oro..", "..rrr..", "...k...", "...k..." },
        [StageGimmick.Push] = new[] { "RRRRRRR", "RooooyR", "RoRRRoR", "RoRyRoR", "RoRRRoR", "RyooooR", "RRRRRRR" },
        [StageGimmick.PortalBlue] = new[] { "..bbb..", ".bIIIb.", "bIwwwIb", "bIwkwIb", "bIwwwIb", ".bIIIb.", "..bbb.." },
        [StageGimmick.PortalRed] = new[] { "..RRR..", ".RrrrR.", "RrwwwrR", "RrwkwrR", "RrwwwrR", ".RrrrR.", "..RRR.." },
        [StageGimmick.Spring] = new[] { ".rrrrr.", "rrrrrrr", "..I....", "...I...", "..I....", "...I...", ".bbbbb." },
        [StageGimmick.Penguin] = new[] { "...r...", "..rrr..", "..kkk..", ".kwkwk.", "kkoookk", ".kwwwk.", ".oo.oo." },
        [StageGimmick.Explosive] = new[] { "RRRRRRR", "RyRRRyR", "RRyRyRR", "RRRyRRR", "RRyRyRR", "RyRRRyR", "RRRRRRR" },
        [StageGimmick.Rocket] = new[] { "...r...", "..rrr..", "..www..", "..wbw..", "..www..", ".rwwwr.", ".r.o.r." },
        [StageGimmick.ShockAcross] = new[] { ".......", "....y..", ".y.yy..", "yyyy.yy", "..y.yy.", "..y....", "......." },
        [StageGimmick.ShockUpright] = new[] { "...y...", "..yy...", "..yyy..", "...yy..", "..yy...", "..yyy..", "...y..." },
    };

    // The enemies that wait in the castle.
    private static readonly Dictionary<string, string[]> foeArt = new()
    {
        ["MiniBaloon"] = new[] { ".ooooo.", "oyyyyoo", "oykykoo", "oykykoo", "ooooooo", ".rooor.", "...k..." },
        ["BigBaloon"] = new[] { ".ooooo.", "oyyyyoo", "oykyyko", "oykyyko", "ooooooo", "rooooor", ".rrrrr." },
        ["Bakebake"] = new[] { "..www..", ".wwwww.", "wwkwkww", "wwkwkww", "wwwwwww", "wwwwwww", "w.w.w.w" },
        ["Knight"] = new[] { "...r...", "..rrr..", ".IIIII.", ".IkIkI.", ".IIIII.", "yIIIIIb", ".I...I." },
        ["Dogman"] = new[] { ".r...r.", ".rr.rr.", ".rrrrr.", ".rwrwr.", "..rrr..", ".rrRrr.", ".r...r." },
        ["Bat"] = new[] { ".......", "k.....k", "kk.k.kk", "kkkkkkk", "kkrkrkk", ".k.k.k.", "......." },
        ["Checker93"] = new[] { ".......", "..ooo..", ".yyoor.", "ywkyorr", "ywkyyor", ".yyyyyk", "..k..k." },
    };

    private static Color32 DrawPiece(string[] rows, char piece, string foe, int x, int y, int u, int v, Color32 color)
    {
        if (u < 7 && v < 7 && (pieceArt.TryGetValue(piece, out var art) || foe != null && foeArt.TryGetValue(foe, out art)))
            return art[v][u] switch
            {
                'i' => new Color32(38, 118, 190, 255),
                'I' => new Color32(108, 192, 240, 255),
                'w' => new Color32(236, 244, 250, 255),
                'k' => new Color32(92, 88, 140, 255),
                'o' => new Color32(255, 164, 44, 255),
                'r' => new Color32(244, 52, 60, 255),
                'R' => new Color32(150, 30, 34, 255),
                'y' => new Color32(255, 232, 92, 255),
                'b' => new Color32(61, 140, 255, 255),
                _ => piece == StageGimmick.Penguin ? new Color32(42, 26, 49, 255) : color
            };
        // A dome over the middle of its nine cells. The ways in stay open.
        for (int row = Mathf.Max(0, y - 1); row <= Mathf.Min(10, y + 1); row++)
        for (int column = Mathf.Max(0, x - 1); column <= Mathf.Min(12, x + 1); column++)
        {
            if (rows[row][column] != StageGimmick.Igloo) continue;
            int across = (x - column) * 8 + u - 3, down = (y - row) * 8 + v - 3, distance = across * across + down * down;
            if (distance > 52) continue;
            bool joint = distance > 40 || (down + 9) % 4 == 0 || (across + ((down + 9) / 4 % 2 == 0 ? 9 : 12)) % 6 == 0;
            return joint ? new Color32(132, 156, 190, 255) : new Color32(232, 240, 248, 255);
        }
        return color;
    }

    private static Sprite CreateSpawnMarker()
    {
        string[] rows = {
            "......##......", ".....#pp#.....", ".....#ss#.....", "...########...",
            "..#wwwwwwww#..", ".#wwww##wwww#.", ".#wss#ww#ssw#.", "#wwswww#wwsww#",
            "#wwsww#wwwsww#", "#swswwwwwwsws#", ".#ssww#wwwss#.", "..#ssssssss#..",
            "...########...", ".............."
        };
        var pixels = new Color32[14 * 14];
        for (int y = 0; y < 14; y++)
        for (int x = 0; x < 14; x++)
            pixels[(13 - y) * 14 + x] = rows[y][x] switch
            {
                '#' => new Color32(26, 15, 35, 255),
                'w' => new Color32(255, 249, 236, 255),
                's' => new Color32(180, 176, 200, 255),
                'p' => new Color32(255, 112, 166, 255),
                _ => default
            };
        return VariantSprite(14, 14, pixels);
    }

    private void OnDestroy()
    {
        foreach (var preview in variantPreviews) ReleaseVariantSprite(preview);
        ReleaseVariantSprite(variantMarker);
        ReleaseVariantSprite(settingsPreview);
    }

    private static void ReleaseVariantSprite(Sprite sprite)
    {
        if (!sprite) return;
        Destroy(sprite.texture);
        Destroy(sprite);
    }

    // The names of the official variants, also used by the stage creator.
    internal static string[] VariantNames(int stage)
    {
        var text = GameTextDatabase.BattleModeMenu;
        return stage switch
        {
            10 or 11 => text.PowerZoneVariants,
            24 => text.CastleVariants,
            23 => text.ElectricVariants,
            22 => text.IceVariants,
            21 => text.PyramidVariants,
            20 => text.ReefVariants,
            19 => text.VolcanoVariants,
            18 => text.BoilerVariants,
            17 => text.TractorVariants,
            16 => text.MazeVariants,
            15 => text.GrateVariants,
            14 => text.MagnetVariants,
            13 => text.BlackoutVariants,
            12 => text.PortalRailVariants,
            9 => text.MinecartVariants,
            8 => text.WetlandsVariants,
            7 => text.PortalZoneVariants,
            6 => text.ArrowZoneVariants,
            5 => text.ConveyorZoneVariants,
            4 => text.SpringZoneVariants,
            3 => text.PowderZoneVariants,
            2 => text.BombZoneVariants,
            _ => text.ArenaVariants
        };
    }
}
