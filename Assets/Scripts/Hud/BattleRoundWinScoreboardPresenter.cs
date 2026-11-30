using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class BattleRoundWinScoreboardPresenter : MonoBehaviour
{
    const int MaxPlayers = GameSession.MaxPlayerId;
    const int MaxVisibleTrophies = 5;
    const float ScreenWidth = 256f;
    const float ScreenHeight = 224f;
    const float TrophyWidth = 26f;
    const float TrophyHeight = 23f;
    const float ScoreboardWidth = 158f;
    const float ScoreboardHeight = 16f;
    const float ScoreboardBottom = 198f;
    const string RuntimeRootName = "__RoundWinScoreboardRuntime";
    const string ScoreboardChildName = "Scoreboard";
    const string DividerChildName = "Divisor";
    const string TrophyChildName = "Trophy";

    readonly List<int> activePlayerIds = new(MaxPlayers);
    readonly List<int> visiblePlayerIds = new(MaxPlayers);
    readonly Dictionary<int, RowUi> rowsByPlayerId = new();

    RectTransform rootRect;
    RectTransform runtimeRoot;
    RectTransform scoreboardRect;
    RectTransform dividerTemplateRect;
    RectTransform trophyTemplateRect;
    AnimatedSpriteRenderer scoreboardAnimator;
    AnimatedSpriteRenderer trophyTemplateAnimator;
    int winnerPlayerId;
    bool usesTeams;
    int targetVictories = 3;

    sealed class RowUi
    {
        public TrophyUi[] Trophies;
        public int PreviousWinCount;
        public int CurrentWinCount;
        public bool IsWinner;
    }

    sealed class TrophyUi
    {
        public GameObject Root;
        public AnimatedSpriteRenderer Animator;
    }

    public void Configure(IReadOnlyList<int> players, int winnerId, bool groupByTeam, int victoriesToWinMatch)
    {
        winnerPlayerId = winnerId;
        usesTeams = groupByTeam;
        targetVictories = Mathf.Clamp(victoriesToWinMatch, 1, MaxVisibleTrophies);

        activePlayerIds.Clear();
        if (players != null)
        {
            for (int i = 0; i < players.Count; i++)
            {
                int playerId = players[i];
                if (GameSession.IsValidPlayerId(playerId) && !activePlayerIds.Contains(playerId))
                    activePlayerIds.Add(playerId);
            }
        }

        if (activePlayerIds.Count <= 0)
            activePlayerIds.Add(GameSession.MinPlayerId);

        Build();
    }

    public void RevealRoundWinTrophies()
    {
        foreach (KeyValuePair<int, RowUi> pair in rowsByPlayerId)
        {
            RowUi row = pair.Value;
            if (row == null || !row.IsWinner || row.Trophies == null)
                continue;

            int revealCount = Mathf.Clamp(row.CurrentWinCount, 0, targetVictories);
            for (int i = 0; i < revealCount && i < row.Trophies.Length; i++)
                ShowTrophy(row.Trophies[i], animate: i >= row.PreviousWinCount);
        }
    }

    void Build()
    {
        EnsureRoot();
        ClearRuntimeChildren();

        rowsByPlayerId.Clear();
        PopulateVisiblePlayerIds();

        BuildBackground();
        ConfigureScoreboardTitle();
        ConfigureDividerTemplate();
        ConfigureTrophyTemplate();
        BuildTable();
    }

    void BuildBackground()
    {
        Image background = CreateImage("Background", null);
        background.color = Color.black;
        ApplyLogicalRect(background.rectTransform, 0f, 0f, ScreenWidth, ScreenHeight, ScreenWidth, ScreenHeight);
        background.rectTransform.SetAsFirstSibling();
    }

    void EnsureRoot()
    {
        if (rootRect == null)
            rootRect = (RectTransform)transform;

        rootRect.anchorMin = new Vector2(0.5f, 0.5f);
        rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.anchoredPosition = Vector2.zero;
        rootRect.sizeDelta = new Vector2(ScreenWidth, ScreenHeight);
        rootRect.localScale = Vector3.one;

        Transform existing = transform.Find(RuntimeRootName);
        runtimeRoot = existing as RectTransform;
        if (runtimeRoot == null)
        {
            GameObject go = new GameObject(RuntimeRootName, typeof(RectTransform));
            runtimeRoot = go.GetComponent<RectTransform>();
            runtimeRoot.SetParent(transform, false);
        }

        runtimeRoot.SetAsFirstSibling();
        ApplyLogicalRect(runtimeRoot, 0f, 0f, ScreenWidth, ScreenHeight, ScreenWidth, ScreenHeight);
    }

    void ClearRuntimeChildren()
    {
        if (runtimeRoot == null)
            return;

        for (int i = runtimeRoot.childCount - 1; i >= 0; i--)
        {
            Transform child = runtimeRoot.GetChild(i);
            if (Application.isPlaying)
                Destroy(child.gameObject);
            else
                DestroyImmediate(child.gameObject);
        }
    }

    void PopulateVisiblePlayerIds()
    {
        visiblePlayerIds.Clear();
        visiblePlayerIds.AddRange(activePlayerIds);

        if (usesTeams)
            visiblePlayerIds.Sort(ComparePlayersForScoreboard);
        else
            visiblePlayerIds.Sort();
    }

    int ComparePlayersForScoreboard(int leftPlayerId, int rightPlayerId)
    {
        int leftTeam = GetTeamSortKey(leftPlayerId);
        int rightTeam = GetTeamSortKey(rightPlayerId);

        if (leftTeam != rightTeam)
            return leftTeam.CompareTo(rightTeam);

        return leftPlayerId.CompareTo(rightPlayerId);
    }

    int GetTeamSortKey(int playerId)
    {
        if (BattleModeRules.Instance == null)
            return (int)BattleModeRules.TeamId.Blue;

        return (int)BattleModeRules.Instance.GetTeamForPlayer(playerId);
    }

    void ConfigureScoreboardTitle()
    {
        if (scoreboardRect == null)
        {
            Transform child = transform.Find(ScoreboardChildName);
            scoreboardRect = child as RectTransform;
        }

        if (scoreboardRect == null)
            return;

        scoreboardAnimator = scoreboardRect.GetComponent<AnimatedSpriteRenderer>();
        Image scoreboardImage = scoreboardRect.GetComponent<Image>();
        if (scoreboardImage == null)
            scoreboardImage = scoreboardRect.gameObject.AddComponent<Image>();

        scoreboardImage.raycastTarget = false;
        scoreboardImage.preserveAspect = false;

        float width = ScoreboardWidth;
        float centerX = 0f;
        float centerY = Mathf.Round(ScoreboardBottom + (ScoreboardHeight * 0.5f) - (ScreenHeight * 0.5f));

        scoreboardRect.gameObject.SetActive(true);
        scoreboardRect.anchorMin = new Vector2(0.5f, 0.5f);
        scoreboardRect.anchorMax = new Vector2(0.5f, 0.5f);
        scoreboardRect.pivot = new Vector2(0.5f, 0.5f);
        scoreboardRect.sizeDelta = new Vector2(width, ScoreboardHeight);
        scoreboardRect.anchoredPosition = new Vector2(centerX, centerY);
        scoreboardRect.localScale = Vector3.one;
        scoreboardRect.SetAsLastSibling();

        if (scoreboardAnimator != null)
        {
            scoreboardAnimator.enabled = false;
            scoreboardAnimator.enabled = true;
            scoreboardAnimator.SetExternalBaseLocalPosition(new Vector3(centerX, centerY, 0f));
            scoreboardRect.anchoredPosition = new Vector2(centerX, centerY);
            scoreboardAnimator.RefreshFrame();
        }
    }

    void ConfigureDividerTemplate()
    {
        if (dividerTemplateRect == null)
        {
            Transform child = transform.Find(DividerChildName);
            dividerTemplateRect = child as RectTransform;
        }

        if (dividerTemplateRect == null)
            return;

        dividerTemplateRect.gameObject.SetActive(false);
    }

    void ConfigureTrophyTemplate()
    {
        if (trophyTemplateRect == null)
        {
            Transform child = transform.Find(TrophyChildName);
            trophyTemplateRect = child as RectTransform;
        }

        if (trophyTemplateRect == null)
            return;

        trophyTemplateAnimator = trophyTemplateRect.GetComponent<AnimatedSpriteRenderer>();
        trophyTemplateRect.gameObject.SetActive(false);
    }

    void BuildTable()
    {
        const int columnWidth = 32;
        const int rowHeight = 28;
        int columns = targetVictories + 2;
        int left = (256 - columns * columnWidth) / 2;
        int top = 100 + visiblePlayerIds.Count * rowHeight / 2;
        Image grid = CreateImage("Grid", null);
        grid.color = new Color32(206, 223, 195, 255);
        ApplyLogicalRect(grid.rectTransform, left - 1, top - visiblePlayerIds.Count * rowHeight - 1,
            columns * columnWidth + 1, visiblePlayerIds.Count * rowHeight + 1, ScreenWidth, ScreenHeight);
        Font font = Resources.Load<Font>("Fonts/PressStart2P-Regular");
        for (int i = 0; i < visiblePlayerIds.Count; i++)
        {
            int bottom = top - (i + 1) * rowHeight;
            for (int column = 0; column < columns; column++)
            {
                Image cell = CreateImage("Cell" + i + "_" + column, null);
                cell.color = new Color32(13, 84, 38, 255);
                ApplyLogicalRect(cell.rectTransform, left + column * columnWidth, bottom,
                    columnWidth - 1, rowHeight - 1, ScreenWidth, ScreenHeight);
            }
            int id = visiblePlayerIds[i];
            var label = new GameObject("PlayerLabel" + id, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(runtimeRoot, false);
            label.font = font;
            label.fontSize = 8;
            label.text = id + "P";
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            ApplyLogicalRect(label.rectTransform, left, bottom, columnWidth, rowHeight, ScreenWidth, ScreenHeight);
            BuildPlayerRow(id, left, bottom);
        }
    }

    void BuildPlayerRow(int playerId, float left, float bottom)
    {
        bool winner = IsWinningPlayerRow(playerId);
        var stats = PlayerPersistentStats.Get(playerId);
        Image portrait = CreateImage("Player" + playerId + "Portrait",
            HudCharacterPortraitCatalog.LoadSelection(stats.Character, stats.Skin, winner ? 1 : 0));
        portrait.preserveAspect = true;
        ApplyLogicalRect(portrait.rectTransform, left + 34, bottom + 1, 28, 25, ScreenWidth, ScreenHeight);

        RowUi row = new RowUi
        {
            CurrentWinCount = GetCurrentWinCount(playerId),
            IsWinner = IsWinningPlayerRow(playerId),
            Trophies = new TrophyUi[MaxVisibleTrophies]
        };

        row.PreviousWinCount = Mathf.Clamp(row.CurrentWinCount - (row.IsWinner ? 1 : 0), 0, targetVictories);

        for (int i = 0; i < targetVictories; i++)
        {
            float x = left + (i + 2) * 32 + 16;
            TrophyUi trophy = CreateTrophy("Player" + playerId + "Trophy" + (i + 1),
                x - TrophyWidth / 2, bottom + 2);

            if (i < row.PreviousWinCount && i < targetVictories)
                ShowTrophy(trophy, animate: false);

            row.Trophies[i] = trophy;
        }

        rowsByPlayerId[playerId] = row;
    }

    TrophyUi CreateTrophy(string childName, float left, float bottom)
    {
        if (trophyTemplateRect != null && trophyTemplateAnimator != null)
        {
            GameObject go = Instantiate(trophyTemplateRect.gameObject, runtimeRoot, false);
            go.name = childName;
            go.SetActive(false);

            RectTransform rect = go.GetComponent<RectTransform>();
            Image image = go.GetComponent<Image>();
            if (image == null)
                image = go.AddComponent<Image>();

            image.raycastTarget = false;
            image.preserveAspect = false;

            float centerX = left + (TrophyWidth * 0.5f) - (ScreenWidth * 0.5f);
            float centerY = bottom + (TrophyHeight * 0.5f) - (ScreenHeight * 0.5f);

            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(TrophyWidth, TrophyHeight);
            rect.anchoredPosition = new Vector2(centerX, centerY);
            rect.localScale = Vector3.one;

            AnimatedSpriteRenderer animator = go.GetComponent<AnimatedSpriteRenderer>();
            if (animator != null)
            {
                animator.loop = false;
                animator.idle = false;
                animator.SetExternalBaseLocalPosition(new Vector3(centerX, centerY, 0f));
            }

            return new TrophyUi
            {
                Root = go,
                Animator = animator
            };
        }

        Image fallback = CreateImage(childName, null);
        ApplyLogicalRect(fallback.rectTransform, left, bottom, TrophyWidth, TrophyHeight, ScreenWidth, ScreenHeight);
        fallback.gameObject.SetActive(false);

        return new TrophyUi { Root = fallback.gameObject };
    }

    void ShowTrophy(TrophyUi trophy, bool animate)
    {
        if (trophy == null || trophy.Root == null)
            return;

        trophy.Root.SetActive(true);

        if (trophy.Animator == null)
            return;

        int frameCount = trophy.Animator.animationSprite != null && trophy.Animator.animationSprite.Length > 0
            ? trophy.Animator.animationSprite.Length
            : 1;

        trophy.Animator.loop = false;
        trophy.Animator.idle = false;
        trophy.Animator.SetFrozen(false);

        if (animate)
        {
            trophy.Animator.CurrentFrame = 0;
            trophy.Animator.RefreshFrame();
            return;
        }

        trophy.Animator.CurrentFrame = frameCount - 1;
        trophy.Animator.RefreshFrame();
        trophy.Animator.SetFrozen(true);
    }

    bool IsWinningPlayerRow(int playerId)
    {
        if (!GameSession.IsValidPlayerId(winnerPlayerId))
            return false;

        if (!usesTeams || BattleModeRules.Instance == null)
            return playerId == winnerPlayerId;

        return BattleModeRules.Instance.GetTeamForPlayer(playerId) == BattleModeRules.Instance.GetTeamForPlayer(winnerPlayerId);
    }

    int GetCurrentWinCount(int playerId)
    {
        if (GameSession.Instance == null)
            return 0;

        return Mathf.Clamp(GameSession.Instance.GetBattleMatchWins(playerId), 0, targetVictories);
    }

    Image CreateImage(string childName, Sprite sprite)
    {
        GameObject go = new GameObject(childName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(runtimeRoot, false);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;

        Image image = go.GetComponent<Image>();
        image.raycastTarget = false;
        image.sprite = sprite;
        image.preserveAspect = false;
        image.color = Color.white;
        return image;
    }

    static void ApplyLogicalRect(
        RectTransform rect,
        float left,
        float bottom,
        float width,
        float height,
        float logicalParentWidth,
        float logicalParentHeight)
    {
        if (rect == null || logicalParentWidth <= 0f || logicalParentHeight <= 0f)
            return;

        rect.anchorMin = new Vector2(left / logicalParentWidth, bottom / logicalParentHeight);
        rect.anchorMax = new Vector2((left + width) / logicalParentWidth, (bottom + height) / logicalParentHeight);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }

}
