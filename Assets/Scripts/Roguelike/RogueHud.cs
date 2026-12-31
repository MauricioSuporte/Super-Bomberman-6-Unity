using System.Collections.Generic;
using Assets.Scripts.Netcode;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// What a run says on the screen: where the players are, what a prize does, and how it ended. Every peer draws its own.
public sealed class RogueHud : RogueShelves
{
    static RogueHud current;
    const float ResultDelay = 1.6f, NoticeSeconds = 2.2f;

    RectTransform strip;
    TextMeshProUGUI place, coins, hint;
    string news = "", guide = "";
    Image coinIcon;
    readonly Image[] bombs = new Image[2];
    readonly TextMeshProUGUI[] levels = new TextMeshProUGUI[2];
    Card card;
    readonly Queue<string> notices = new();
    float noticeUntil, endedAt = -1f;
    int shownRevision = -1, shownPlace = -1;
    readonly Dictionary<int, string> builds = new();
    bool resultShown;

    public static void Create()
    {
        if (Application.isBatchMode && NetSync.IsServer) return; // Nobody looks at a dedicated server.
        if (current) return;
        current = new GameObject("Roguelike HUD").AddComponent<RogueHud>();
    }

    void Start()
    {
        ui = new StageUi(transform);
        // The lower border of the arena. The usual HUD owns the upper one.
        strip = ui.Group("Strip", ui.root, new Rect(0f, 210f, StageUi.Width, 14f));
        ui.Box(strip, new Rect(0f, 0f, StageUi.Width, 14f), StageUi.Glass, true);
        place = ui.Label(strip, new Rect(5f, 1f, 96f, 12f), "", 7f, TextAlignmentOptions.Left, StageUi.Focus);
        for (int i = 0; i < bombs.Length; i++)
        {
            bombs[i] = ui.Picture(strip, new Rect(104f + i * 34f, -1f, 16f, 16f), null);
            levels[i] = ui.Label(strip, new Rect(120f + i * 34f, 1f, 52f, 12f), "", 6.5f);
        }
        coinIcon = ui.Picture(strip, new Rect(204f, -1f, 16f, 16f), RogueArt.Get(RogueArt.Mark.Coin));
        coins = ui.Label(strip, new Rect(221f, 1f, 31f, 12f), "", 7f);
        card = new Card(ui, ui.root, new Rect(16f, 176f, 224f, 34f));
        card.root.gameObject.SetActive(false);
        hint = ui.Label(strip, new Rect(5f, 1f, 246f, 12f), "", 6.5f, TextAlignmentOptions.Center, StageUi.Text);
        QuickMarker.Show(gameObject, ui, RogueDirector.SafeSeconds, RogueRun.State.players.ConvertAll(build => build.id).FindAll(id => !RogueRun.State.fallen.Contains(id)));
    }

    void OnDestroy()
    {
        if (current != this) return;
        current = null;
        reading = false;
    }

    // Online each screen follows its own player. Around one sofa, the first one.
    static int Me()
    {
        if (!NetSync.IsOnline) return RogueRun.State.players.Count > 0 ? RogueRun.State.players[0].id : 1;
        return BombermanNetworkManager.LocalRoomPlayerId;
    }

    static bool IsMine(MovementController player) => player && player.CompareTag("Player") && !player.isDead &&
        (NetSync.IsOnline ? player.PlayerId == Me() : RogueRun.Player(player.PlayerId) != null);

    void Update()
    {
        if (!RogueRun.Active) { Destroy(gameObject); return; }
        var state = RogueRun.State;
        if (shownRevision != state.revision || shownPlace != state.room * 10 + state.stop) Refresh(state);
        if (state.Phase is RoguePhase.Lost or RoguePhase.Won) { QuickRooms.Rest(); End(); }
        else ShowCard(state);
        if (doorsAt >= 0f && Time.unscaledTime >= doorsAt) { doorsAt = -1f; Play(Sound.Doors); }
        ShowNotice();
        Float();
        ShowBuilds(state);
        if (!TurnToShelves(state)) Run();
    }

    bool wasFight, wasLeaving;
    int doorsShown, armorBroken, rerollsLeft;
    float doorsAt = -1f;

    // What happens in the arena, heard by everybody at the same moment as they see it.
    void Listen(RogueState state, bool entered)
    {
        if (entered) { doorsShown = state.doors.Count; armorBroken = state.tally.armorBreaks; wasLeaving = false; }
        if (entered && state.Phase == RoguePhase.Fight && (RogueRun.IsElite || RogueRun.IsBoss)) Play(Sound.Danger);
        if (state.tally.armorBreaks > armorBroken) Play(Sound.Armor);
        armorBroken = state.tally.armorBreaks;
        int rerolls = 0;
        foreach (var build in state.players) rerolls += build.rerolls;
        if (!entered && rerolls < rerollsLeft) Play(Sound.Reroll);
        rerollsLeft = rerolls;
        if (doorsShown == 0 && state.doors.Count > 0) doorsAt = Time.unscaledTime + RogueDirector.DoorsAfter;
        doorsShown = state.doors.Count;
        if (state.leaving && !wasLeaving) Play(Sound.Enter);
        wasLeaving = state.leaving;
    }

    void Refresh(RogueState state)
    {
        bool entered = shownPlace != state.room * 10 + state.stop;
        shownRevision = state.revision;
        shownPlace = state.room * 10 + state.stop;
        place.text = $"{RogueText.World(RogueRun.World)} {RogueRun.World}-{RogueRun.Place}";
        var build = RogueRun.Player(Me());
        coins.text = Sofa || build == null ? "" : build.Coins.ToString();
        if (Sofa) Share(state);
        else for (int i = 0; i < bombs.Length; i++)
        {
            var owned = build != null && i < build.bombs.Count ? build.bombs[i] : null;
            bool fused = build is { fused: true };
            var picture = Slot(build, i);
            bombs[i].enabled = picture;
            bombs[i].sprite = picture;
            levels[i].text = owned == null || fused && i > 0 ? "" : fused ? RogueText.Get("Fused") : "Lv" + owned.level;
        }
        Listen(state, entered);
        // The fight is over: what is left to say about it would only hide what to do now.
        bool won = wasFight && state.Phase != RoguePhase.Fight;
        if (won) { notices.Clear(); noticeUntil = 0f; }
        wasFight = state.Phase == RoguePhase.Fight;
        // A fight that is special says who waits there. What each trick does stands in the pause.
        if (entered && state.Phase == RoguePhase.Fight && (RogueRun.IsElite || RogueRun.IsBoss))
        {
            notices.Enqueue(RogueRun.IsBoss ? RogueText.Get("Boss", state.boss) : RogueText.Get("Elite"));
            foreach (string id in state.modifiers)
                if (RogueContent.Find(RogueContent.Modifiers, id) is { } trick) notices.Enqueue(trick.Name);
        }
        foreach (var player in state.players) Compare(player, entered);
    }

    // What happened to the bombs of somebody rises from them and is gone, like the "1UP" of other games.
    void Compare(RoguePlayer player, bool entered)
    {
        var parts = new List<string>();
        foreach (var owned in player.bombs) parts.Add(owned.kind + ":" + owned.level);
        string now = string.Join(",", parts) + (player.fused ? "!" : "");
        bool known = builds.TryGetValue(player.id, out string before);
        builds[player.id] = now;
        if (!known || entered || before == now) return;
        bool fused = player.fused && !before.EndsWith("!"), mine = player.id == Me() || Sofa;
        if (fused)
        {
            if (mine) Play(Sound.Fusion);
            Rise(player.id, Picture(player, 0), RogueText.Get("BombsFused"));
            return;
        }
        bool grown = false;
        foreach (var owned in player.bombs)
        {
            if (before.Contains(owned.kind + ":" + owned.level)) continue;
            // A new kind needs no words: the prize already showed it.
            if (!before.Contains(owned.kind + ":")) continue;
            grown = true;
            Rise(player.id, RogueArt.Bomb((RogueBombs.Kind)owned.kind), RogueText.Get("LevelUp"));
        }
        // A new kind already came with the voice of a special item.
        if (grown && mine) Play(Sound.LevelUp);
    }

    // ----- Words that rise -----

    sealed class Riser { public RectTransform root; public CanvasGroup look; public Vector3 from; public float width, age; public int owner; }
    readonly List<Riser> risers = new();
    const float RiseSeconds = 1.1f, RiseTiles = 1.8f;

    void Rise(int playerId, Sprite picture, string words)
    {
        if (!HeadOf(playerId, out var from)) return;
        var riser = new Riser { from = from, owner = playerId };
        // A second one waits for the first to make room.
        foreach (var other in risers) if (other.owner == playerId) riser.age = Mathf.Min(riser.age, other.age - RiseSeconds * 0.4f);
        riser.root = ui.Group("Rise", ui.root, new Rect(0f, 0f, 120f, 16f));
        riser.look = riser.root.gameObject.AddComponent<CanvasGroup>();
        riser.look.alpha = 0f;
        ui.Picture(riser.root, new Rect(0f, 0f, 16f, 16f), picture);
        // A dark line around the letters, or a busy floor would swallow them.
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            if (x != 0 || y != 0) ui.Label(riser.root, new Rect(18f + x, 2f + y, 150f, 12f), words, 8f, color: Color.black);
        riser.width = 19f + ui.Label(riser.root, new Rect(18f, 2f, 150f, 12f), words, 8f, color: Color.white).GetPreferredValues(words).x;
        risers.Add(riser);
    }

    static bool HeadOf(int playerId, out Vector3 place)
    {
        foreach (var player in FrameObjectCache<MovementController>.Active())
            if (player && player.CompareTag("Player") && player.PlayerId == playerId) { place = player.transform.position + Vector3.up * 0.9f; return true; }
        place = default;
        return false;
    }

    void Float()
    {
        var camera = Camera.main;
        for (int i = risers.Count - 1; i >= 0; i--)
        {
            var riser = risers[i];
            if (!GamePauseController.IsPaused) riser.age += Time.unscaledDeltaTime;
            if (riser.age >= RiseSeconds || !camera) { Destroy(riser.root.gameObject); risers.RemoveAt(i); continue; }
            float part = Mathf.Clamp01(riser.age / RiseSeconds);
            riser.look.alpha = riser.age < 0f || GamePauseController.IsPaused || DebugMenu.IsOpen ? 0f : 1f - part * part; // Fading all the way.
            Vector2 at = camera.WorldToViewportPoint(riser.from + Vector3.up * (part * RiseTiles));
            var area = new Rect(at.x * StageUi.Width - riser.width * 0.5f, (1f - at.y) * StageUi.Height - 8f, riser.width, 16f);
            area.x = Mathf.Round(Mathf.Clamp(area.x, 2f, Mathf.Max(2f, StageUi.Width - 2f - riser.width)));
            area.y = Mathf.Round(Mathf.Max(18f, area.y));
            StageUi.Place(riser.root, area);
        }
    }

    // One line at the bottom, so it never covers an enemy or a door. News go before the usual hint.
    void ShowNotice()
    {
        if (Time.unscaledTime >= noticeUntil)
        {
            news = notices.Count > 0 ? notices.Dequeue() : "";
            if (news.Length > 0) noticeUntil = Time.unscaledTime + NoticeSeconds;
        }
        string line = news.Length > 0 ? news : guide;
        if (hint.text == line) return;
        hint.text = line;
        hint.color = news.Length > 0 ? StageUi.Focus : StageUi.Text;
        place.enabled = coins.enabled = line.Length == 0;
        coinIcon.enabled = line.Length == 0 && !Sofa;
        foreach (var bomb in bombs) bomb.gameObject.SetActive(line.Length == 0);
        foreach (var level in levels) level.gameObject.SetActive(line.Length == 0);
        foreach (var piece in shared) piece.gameObject.SetActive(line.Length == 0);
        foreach (var purse in purses) purse.gameObject.SetActive(line.Length == 0);
    }

    // ----- What everybody carries -----

    // Around one screen each player gets a small place in the strip.
    static bool Sofa => !NetSync.IsOnline && RogueRun.State.players.Count > 1;
    readonly List<Image> shared = new();
    readonly List<TextMeshProUGUI> purses = new();
    RectTransform backpack;

    static Sprite Picture(RoguePlayer build, int slot)
    {
        if (build == null || slot >= build.bombs.Count || build.fused && slot > 0) return null;
        return build.fused ? RogueBombs.Frames(RogueBombs.Encode((RogueBombs.Kind)build.bombs[0].kind, (RogueBombs.Kind)build.bombs[1].kind) + RogueBombs.FusedLook)?[1] : RogueArt.Bomb((RogueBombs.Kind)build.bombs[slot].kind);
    }

    // A place without a bomb holds one that nobody knows yet. Of two bombs that became one, the second place is gone.
    static Sprite Slot(RoguePlayer build, int slot) => Picture(build, slot) is { } picture && picture ? picture : build == null || build.fused ? null : RogueArt.Mystery();

    // Two bombs and the coins of each one.
    void Share(RogueState state)
    {
        const float Left = 84f, Step = 42f, Size = 12f;
        coinIcon.enabled = false;
        for (int p = 0; p < state.players.Count; p++)
        {
            if (purses.Count <= p) purses.Add(ui.Label(strip, new Rect(Left + p * Step + Size * 2f, 1f, Step - Size * 2f, 12f), "", 6f, color: StageUi.Focus));
            purses[p].text = state.players[p].Coins.ToString();
            for (int slot = 0; slot < RogueBombs.MaxKinds; slot++)
            {
                int i = p * RogueBombs.MaxKinds + slot;
                if (shared.Count <= i) shared.Add(ui.Picture(strip, new Rect(Left + p * Step + slot * Size, 1f, Size, Size), null));
                var picture = Slot(state.players[p], slot);
                shared[i].enabled = picture;
                shared[i].sprite = picture;
            }
        }
    }

    // One thing in the bag of a player, with what it does.
    readonly struct Carried
    {
        public readonly Sprite sprite;
        public readonly bool bad;
        public readonly string label, name, text; // The label stands in the place of a picture.
        public Carried(Sprite sprite, string name, string text, bool bad = false, string label = "") => (this.sprite, this.name, this.text, this.bad, this.label) = (sprite, name, text, bad, label);
        // Between the bombs of the sum: nothing to choose.
        public bool Sign => name.Length == 0 && label.Length > 0;
    }

    static List<Carried> Things(RoguePlayer build)
    {
        var list = new List<Carried>();
        var person = RogueContent.Character(PlayerPersistentStats.Get(build.id).Character);
        list.Add(new Carried(Portrait(build.character, (int)PlayerPersistentStats.Get(build.id).Skin), person?.Name ?? RogueText.Get("Player", build.id),
            build.passive && person is { effects: { Length: > 0 } } ? RogueText.Get("Passive") + ": " + person.Description : RogueText.Get("NoPassive")));
        var stats = RogueRun.Stats(build.id);
        string power = RogueCombat.Power(build).ToString();
        list.Add(new Carried(null, RogueText.Get("Power", power), RogueText.Get("PowerText", build.damage, build.damage * RogueContent.Balance.damageStep), label: power));
        int crit = RogueCombat.CritChance(build.id);
        string times = RogueText.Times(RogueCombat.CritDamage(stats));
        list.Add(new Carried(RogueArt.Crit(), RogueText.Get("Crit", crit, times), RogueText.Get("CritText", crit, times), label: crit + "%  " + times));
        if (build.fused && build.bombs.Count > 1)
        {
            var (one, two) = ((RogueBombs.Kind)build.bombs[0].kind, (RogueBombs.Kind)build.bombs[1].kind);
            list.Add(new Carried(Picture(build, 0), RogueText.Fused(one, two) + "  " + RogueText.Get("Fused"),
                RogueText.Get("FusedText") + "\n" + RogueText.BombDetail(one, RogueBombs.MaxLevel, true) + "\n" + RogueText.BombDetail(two, RogueBombs.MaxLevel, true)));
        }
        else
        {
            // The two bombs and what they make: one with a question mark, or the fusion that this player has found before.
            for (int slot = 0; slot < RogueBombs.MaxKinds; slot++)
            {
                if (slot > 0) list.Add(new Carried(null, "", "", label: "+"));
                if (slot >= build.bombs.Count) { list.Add(new Carried(RogueArt.Mystery(), "", "")); continue; }
                var owned = build.bombs[slot];
                var kind = (RogueBombs.Kind)owned.kind;
                // What it does now, and what the next level brings.
                string words = RogueText.BombDetail(kind, owned.level);
                if (owned.level < RogueBombs.MaxLevel) words += $"\n<color=#A8A4B8>{RogueText.Get("Level", owned.level + 1)}: {RogueText.BombDetail(kind, owned.level + 1)}</color>";
                list.Add(new Carried(RogueArt.Bomb(kind), RogueText.Bomb(kind) + "  " + RogueText.Get("Level", owned.level), words));
            }
            list.Add(new Carried(null, "", "", label: "="));
            var (one, two, known) = RogueBombs.Sum(build, RogueBombs.Kind.None, RogueRun.Own.found.Contains);
            list.Add(known ? new Carried(RogueBombs.Frames(RogueBombs.Encode(one, two) + RogueBombs.FusedLook)?[1], RogueText.Fused(one, two),
                RogueText.Get("FusedText") + "\n" + RogueText.BombDetail(one, RogueBombs.MaxLevel, true) + "\n" + RogueText.BombDetail(two, RogueBombs.MaxLevel, true)) : new Carried(RogueArt.Mystery(), "", ""));
        }
        for (int i = 0; i < RogueRun.Skills; i++)
            if (RogueRun.HasSkill(build.id, i)) list.Add(new Carried(RogueArt.Skill(i), RogueText.Get("Skill" + i), RogueText.Get("SkillText" + i)));
        void Add(RogueItem[] from, string id, bool bad)
        {
            if (RogueContent.Find(from, id) is { } item) list.Add(new Carried(RogueArt.Icon(item.icon), item.Title, item.Description, bad));
        }
        foreach (string id in build.relics) Add(RogueContent.Relics, id, false);
        foreach (string id in build.boons) Add(RogueContent.Curses, id, false);
        foreach (string id in build.banes) Add(RogueContent.Curses, id, true);
        return list;
    }

    readonly List<(Rect area, Carried thing)> bag = new();
    RectTransform picked;
    Card about;
    int chosen;

    // ----- The collection in the middle of a run -----

    static bool reading;
    static int readUntil = -1;

    // While somebody reads, the buttons of this screen belong to the pages and not to the menu of the pause behind them.
    // The press that closes them does not reach it either.
    public static bool Reading => current && (reading || Time.frameCount <= readUntil);

    protected override string[] Shelves => runShelves;

    protected override void Lift(StagePage page)
    {
        var above = page.root.gameObject.AddComponent<Canvas>();
        above.overrideSorting = true;
        above.sortingOrder = 90;
    }

    static bool CanRead(RogueState state) => GamePauseController.IsPaused && !DebugMenu.IsOpen && state.Phase is not (RoguePhase.Lost or RoguePhase.Won);

    // Every screen reads on its own. True in the frame in which the pages open, so that one press does not also turn them.
    bool TurnToShelves(RogueState state)
    {
        if (reading)
        {
            // Another player may end the pause at any moment.
            if (!CanRead(state)) while (pages.Count > 0) Close();
            if (pages.Count > 0) return false;
            reading = false;
            readUntil = Time.frameCount + 1;
            return true;
        }
        var input = PlayerInputManager.Instance;
        if (!CanRead(state) || input == null || !input.AnyGetDown(PlayerAction.ActionR)) return false;
        reading = true;
        Swallow();
        OpenCollection(0);
        Play(Sound.Select);
        return true;
    }

    // The pause is the quiet moment to look at the build: left and right go through everything and say what it does.
    void ShowBuilds(RogueState state)
    {
        bool show = CanRead(state);
        if (show && Reading && backpack) return;
        if (show && backpack && backpackRevision == state.revision)
        {
            var input = PlayerInputManager.Instance;
            int step = input == null ? 0 : (input.AnyGetDown(PlayerAction.MoveRight) ? 1 : 0) - (input.AnyGetDown(PlayerAction.MoveLeft) ? 1 : 0);
            if (step == 0 || bag.Count == 0) return;
            chosen = (chosen + step + bag.Count) % bag.Count;
            Play(Sound.Move);
            Point();
            return;
        }
        if (backpack) { Destroy(backpack.gameObject); backpack = null; }
        if (!show) return;
        backpackRevision = state.revision;
        const float Size = 12f, Step = 13f, Row = 14f, Left = 5f, Right = 222f;
        var list = NetSync.IsOnline ? state.players.FindAll(build => build.id == Me()) : state.players;
        var tricks = state.Phase == RoguePhase.Fight ? state.modifiers : new List<string>();
        bag.Clear();
        var empty = new List<Rect>();
        var signs = new List<(Rect area, string text)>();
        float y = 3f;
        foreach (var build in list)
        {
            float x = Left;
            foreach (var thing in Things(build))
            {
                if (thing.label.Length == 0 && !thing.sprite) continue;
                float width = thing.Sign ? 8f : thing.label.Length > 0 ? thing.sprite ? CritWidth : 20f : Step;
                if (x + width > Right + Step) { x = Left + Step; y += Row; }
                // There is nothing to say about a bomb that is still missing.
                if (thing.Sign) signs.Add((new Rect(x - 1f, y, width, Size), thing.label));
                else if (thing.name.Length == 0) empty.Add(new Rect(x, y, Size, Size));
                else bag.Add((new Rect(x, y, width - 1f, Size), thing));
                x += width;
            }
            y += Row;
        }
        float height = y + 2f + tricks.Count * 9f;
        backpack = ui.Group("Builds", ui.root, new Rect(0f, 0f, StageUi.Width, StageUi.Height));
        // Over the panel of the players, which stands in a canvas with the same order as this one.
        var above = backpack.gameObject.AddComponent<Canvas>();
        above.overrideSorting = true;
        above.sortingOrder = 11;
        var window = ui.Group("Bag", backpack, new Rect(8f, 207f - height, 240f, height));
        ui.Window(window, new Rect(0f, 0f, 240f, height), StageUi.Glass);
        picked = ui.Group("Picked", window, new Rect(0f, 0f, Size + 2f, Size + 2f));
        ui.Box(picked, new Rect(0f, 0f, Size + 2f, Size + 2f), StageUi.Selected, true);
        for (int i = 0; i < tricks.Count; i++)
            if (RogueContent.Find(RogueContent.Modifiers, tricks[i]) is { } trick)
                ui.Label(window, new Rect(5f, y + 1f + i * 9f, 230f, 8f), trick.Name + ": " + trick.Description, 5.5f, TextAlignmentOptions.Left, StageUi.Focus);
        foreach (var area in empty) ui.Picture(window, area, RogueArt.Mystery());
        foreach (var (area, sign) in signs) ui.Label(window, area, sign, 8f, TextAlignmentOptions.Center, StageUi.Focus);
        foreach (var (area, thing) in bag)
        {
            if (thing.label.Length > 0 && thing.sprite)
            {
                // The critical hits: their picture, how often they come and how hard they are.
                ui.Picture(window, new Rect(area.x, area.y, Size, Size), thing.sprite);
                ui.Label(window, new Rect(area.x + Size + 1f, area.y, area.width - Size - 1f, Size), thing.label, 7f, TextAlignmentOptions.Left, Color.white);
                continue;
            }
            if (thing.label.Length > 0)
            {
                // The number of an explosion, on the picture of the item that makes it bigger.
                ui.Picture(window, new Rect(area.center.x - 8f, area.center.y - 8f, 16f, 16f), RogueArt.Bare(RoguePrize.Damage));
                foreach (var shift in new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down }) ui.Label(window, new Rect(area.position + shift * 0.8f, area.size), thing.label, 7f, TextAlignmentOptions.Center, Color.black);
                ui.Label(window, area, thing.label, 7f, TextAlignmentOptions.Center, Color.white);
                continue;
            }
            if (thing.bad) ui.Box(window, area, StageUi.Bad, true);
            ui.Picture(window, thing.bad ? new Rect(area.x + 1.5f, area.y + 1.5f, 9f, 9f) : area, thing.sprite);
        }
        about = new Card(ui, backpack, new Rect(4f, AboutTop, 248f, 52f), true);
        ui.Label(backpack, new Rect(212f, AboutTop + 3f, 36f, 11f), "<  >", 8f, TextAlignmentOptions.Right, StageUi.Focus);
        // A long name shrinks and leaves the arrows free.
        about.name.rectTransform.sizeDelta = new Vector2(204f, about.name.rectTransform.sizeDelta.y);
        chosen = Mathf.Clamp(chosen, 0, Mathf.Max(0, bag.Count - 1));
        Point();
    }

    const float CritWidth = 60f; // Room for 100% and 2,5x.
    const float AboutTop = 27f; // Between the panel of the players and the window of the pause.
    int backpackRevision;

    void Point()
    {
        if (bag.Count == 0) return;
        var (area, thing) = bag[chosen];
        var frame = new Rect(area.x - 1f, area.y - 1f, area.width + 2f, area.height + 2f);
        StageUi.Place(picked, frame);
        StageUi.Place((RectTransform)picked.GetChild(0), new Rect(0f, 0f, frame.width, frame.height));
        about.Say(thing.name, thing.text);
    }

    // Two bombs and what they make: a bomb with a question mark, or the one that this player has fused before.
    void Sum(Card on, RoguePlayer build, RogueBombs.Kind offered, float right)
    {
        var (one, two, known) = RogueBombs.Sum(build, offered, RogueRun.Own.found.Contains);
        if (one == RogueBombs.Kind.None) { on.Sum(ui, null, null, null, right); return; }
        on.Sum(ui, RogueArt.Bomb(one), two == RogueBombs.Kind.None ? RogueArt.Mystery() : RogueArt.Bomb(two),
            known ? RogueBombs.Frames(RogueBombs.Encode(one, two) + RogueBombs.FusedLook)?[1] : RogueArt.Mystery(), right);
    }

    // ----- Prizes and doors -----

    void ShowCard(RogueState state)
    {
        bool choosing = state.Phase == RoguePhase.Prize && !GamePauseController.IsPaused;
        RogueOffer near = null;
        MovementController who = null;
        float best = 2.6f;
        bool star = false, low = false;
        foreach (var player in FrameObjectCache<MovementController>.Active())
        {
            if (!IsMine(player)) continue;
            void Measure(RogueOffer offer, int cell)
            {
                float far = ((Vector2)(player.transform.position - BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width))).sqrMagnitude;
                if (far >= best) return;
                best = far;
                near = offer;
                who = player;
                star = offer == null;
                low = cell / CustomStage.Width > CustomStage.Height / 2;
            }
            if (!choosing) break;
            foreach (var offer in state.prizes) Measure(offer, offer.cell);
            if (RogueDirector.RerollCell >= 0) Measure(null, RogueDirector.RerollCell);
        }
        // What a picture already says needs no words: doors, basic items and coins have no card. Whoever pays wants to know, so all goods have one.
        bool open = star || near != null && near.Prize is RoguePrize.Relic or RoguePrize.Curse or RoguePrize.Special or RoguePrize.Skill || near is { price: > 0 };
        if (card.root.gameObject.activeSelf != open) card.root.gameObject.SetActive(open);
        guide = CanRead(state) ? RogueText.Get("LookShelves") : !choosing ? "" : state.doorTimer > 0f ? RogueText.Get("Leaving", state.doorTimer.ToString("0"))
            : state.prizes.Count > 0 && state.prizes[0].Prize == RoguePrize.Curse ? RogueText.Get("ChooseCurse")
            : state.prizes.Count > 1 && RogueRun.PrizesEach > 1 ? RogueText.Get("TakeTwo") : "";
        if (!open) return;
        StageUi.Place(card.root, new Rect(16f, low ? 28f : 175f, 224f, 34f));
        if (star) card.Say(RogueText.Get("Reroll"), "");
        else Describe(near, RogueRun.Player(who.PlayerId));
        bool bomb = !star && near.Prize == RoguePrize.Special;
        Sum(card, bomb ? RogueRun.Player(who.PlayerId) : null, bomb ? (RogueBombs.Kind)near.bomb : RogueBombs.Kind.None, 5f);
    }

    void Describe(RogueOffer offer, RoguePlayer build)
    {
        switch (offer.Prize)
        {
            case RoguePrize.Relic:
                var relic = RogueContent.Find(RogueContent.Relics, offer.item);
                card.Say(relic?.Title ?? "", relic?.Description ?? "");
                break;
            case RoguePrize.Curse:
                var good = RogueContent.Find(RogueContent.Curses, offer.item);
                var bad = RogueContent.Find(RogueContent.Curses, offer.second);
                card.Say($"{good?.Name} / {bad?.Name}", $"<color=#8CF080>+ {good?.Description}</color>\n<color=#FF8C7C>- {bad?.Description}</color>");
                break;
            case RoguePrize.Special:
                // Somebody with two kinds already makes the weakest of them grow.
                var kind = (RogueBombs.Kind)offer.bomb;
                var grows = build == null ? null : build.Bomb(kind) ?? (build.bombs.Count < RogueBombs.MaxKinds ? null : RogueBombs.Weakest(build));
                if (build != null && !RogueBombs.Wants(build, kind))
                {
                    grows = RogueBombs.Weakest(build);
                    if (grows == null) { card.Say(RogueText.Bomb(kind), RogueText.Get("Full")); break; }
                }
                if (grows == null) { card.Say(RogueText.Bomb(kind), RogueText.BombDetail(kind, RogueBombs.Levels(build, kind, offer.rare))); break; }
                // What the bomb will do with its next level.
                card.Say(RogueText.Bomb((RogueBombs.Kind)grows.kind), RogueText.BombDetail((RogueBombs.Kind)grows.kind, Mathf.Min(grows.level + (offer.rare ? 2 : 1), RogueBombs.MaxLevel)));
                break;
            case RoguePrize.Skill: card.Say(RogueText.Get("Skill" + offer.bomb), RogueText.Get("SkillText" + offer.bomb)); break;
            case RoguePrize.Damage:
                card.Say(RogueText.Get("GoodsDamage"), build == null ? "" : RogueText.Get("GoodsDamageText", RogueCombat.Power(build), RogueCombat.Power(build, offer.rare ? 2 : 1)));
                break;
            default: card.Say(RogueText.Get("Goods" + offer.Prize), RogueText.Get("Goods" + offer.Prize + "Text")); break;
        }
    }

    // ----- The end of a run -----

    void End()
    {
        if (resultShown) return;
        if (endedAt < 0f) endedAt = Time.unscaledTime;
        if (Time.unscaledTime < endedAt + ResultDelay) return;
        resultShown = true;
        Play(RogueRun.State.Phase == RoguePhase.Won ? Sound.Won : Sound.Lost);
        strip.gameObject.SetActive(false);
        card.root.gameObject.SetActive(false);
        RogueRun.Count();
        ShowResult(RogueRun.State);
    }

    void ShowResult(RogueState state)
    {
        bool won = state.Phase == RoguePhase.Won;
        NormalGameOverOverlay.HideNormalGameHudInCurrentScene();
        Swallow();
        var page = Open("Result", true);
        page.back = null;
        ui.Window(page.root, new Rect(16f, 10f, 224f, 204f), StageUi.Dark);
        ui.Label(page.root, new Rect(20f, 15f, 216f, 16f), RogueText.Get(won ? "Won" : "Lost"), 11f, TextAlignmentOptions.Center, won ? StageUi.Focus : StageUi.Text);

        // How far, as a road of eighteen steps.
        for (int i = 0; i < RogueRun.Rooms; i++)
        {
            bool done = i < state.tally.rooms, here = i == state.room;
            float size = i % RogueRun.RoomsPerWorld == RogueRun.RoomsPerWorld - 1 ? 9f : i % RogueRun.RoomsPerWorld == RogueRun.EliteRoom - 1 ? 7f : 5f;
            ui.Box(page.root, new Rect(27f + i * 11.5f - size * 0.5f, 40f - size * 0.5f, size, size), here && !won ? StageUi.Bad : done ? StageUi.Focus : StageUi.Off, true);
        }
        string record = RogueRun.NewRecord ? RogueText.Get("Record") : RogueText.Get("Best", RogueRun.Own.tally.best);
        ui.Label(page.root, new Rect(24f, 48f, 110f, 12f), RogueText.Get("Reached", Mathf.Min(state.room + 1, RogueRun.Rooms), RogueRun.Rooms));
        ui.Label(page.root, new Rect(134f, 48f, 98f, 12f), record, 7f, TextAlignmentOptions.Right, RogueRun.NewRecord ? StageUi.Focus : StageUi.Soft);
        ui.Label(page.root, new Rect(24f, 60f, 110f, 12f), RogueText.Get("Kills", state.tally.kills) + "   " + AdventureSession.FormatTime(state.seconds), 6.5f, color: StageUi.Soft);
        ui.Picture(page.root, new Rect(182f, 58f, 16f, 16f), RogueArt.Get(RogueArt.Mark.Spark));
        ui.Label(page.root, new Rect(198f, 60f, 36f, 12f), "+" + state.sparks, 8f, TextAlignmentOptions.Left, StageUi.Focus);

        // Something new, always with a face. Six fit, the collection has the rest.
        var opened = RogueRun.Opened;
        var hint = new Card(ui, page.root, new Rect(24f, 142f, 208f, 34f));
        var (nextKind, next, progress) = RogueRun.Own.Nearest();
        ui.Label(page.root, new Rect(24f, 76f, 208f, 11f), opened.Count > 0 ? $"{RogueText.Get("Unlocked")}: {opened.Count}" : RogueText.Get("Next"), 7f, TextAlignmentOptions.Left, StageUi.Focus);
        for (int i = 0; i < Mathf.Min(6, opened.Count); i++)
        {
            var (kind, item) = opened[i];
            var widget = page.Add(new Rect(24f + i * 35f, 88f, 33f, 30f), null, PictureOf(kind, item), () => { }, StageUi.Panel);
            widget.focused = () => hint.Say(item.Title, item.Description);
        }
        if (next != null)
        {
            ui.Picture(page.root, new Rect(24f, 121f, 18f, 18f), PictureOf(nextKind, next));
            ui.Label(page.root, new Rect(46f, 120f, 184f, 10f), next.Name + ": " + RogueText.Unlock(next.unlock, RogueRun.Own.tally), 6.5f);
            ui.Box(page.root, new Rect(46f, 131f, 184f, 6f), StageUi.Off, true);
            ui.Box(page.root, new Rect(47f, 132f, Mathf.Max(1f, 182f * progress), 4f), StageUi.Focus, true);
            hint.Say(next.Name, next.Description);
        }

        bool mine = !NetSync.IsOnline || BombermanNetworkManager.IsRoomAdmin;
        if (!mine) ui.Label(page.root, new Rect(24f, 184f, 208f, 20f), RogueText.Get("Waiting"), 7f, TextAlignmentOptions.Center, StageUi.Soft);
        else
        {
            var again = page.Add(new Rect(24f, 182f, 100f, 24f), RogueText.Get("Again"), null, () => Choose(true), StageUi.Good, size: 8f);
            page.Add(new Rect(132f, 182f, 100f, 24f), RogueText.Get(NetSync.IsOnline ? "Leave" : "Workshop"), null, () => Choose(false), size: 8f);
            page.SetFocus(again);
        }
        if (opened.Count > 0) Play(Sound.Prize);
    }

    void Choose(bool again)
    {
        if (Busy) return;
        Busy = true;
        if (NetSync.IsOnline && !NetSync.IsServer) { NetworkClient.Send(new RogueChoice { again = again }); return; }
        if (again) RogueRun.Again();
        else { RogueHubController.OpenWorkshopNext = true; RogueRun.Leave(); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCurrent() => (current, reading, readUntil) = (null, false, -1);
}

namespace Assets.Scripts.Netcode
{
    // The owner of the room decides what comes after a run.
    public struct RogueChoice : NetworkMessage { public bool again; }
}
