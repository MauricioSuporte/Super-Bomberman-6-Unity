using System.Collections.Generic;
using Assets.Scripts.Netcode;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// What a run says on the screen: where the players are, what a prize does, and how it ended. Every peer draws its own.
public sealed class RogueHud : RoguePages
{
    static RogueHud current;
    const float ResultDelay = 1.6f, NoticeSeconds = 2.2f;

    RectTransform strip;
    TextMeshProUGUI place, sparks, hint;
    string news = "", guide = "";
    Image sparkIcon;
    readonly Image[] bombs = new Image[2];
    readonly TextMeshProUGUI[] levels = new TextMeshProUGUI[2];
    Card card;
    readonly Queue<string> notices = new();
    float noticeUntil, endedAt = -1f;
    int shownRevision = -1, shownRoom = -1;
    readonly Dictionary<int, string> builds = new();
    readonly Dictionary<int, (int relics, int curses)> carried = new();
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
        sparkIcon = ui.Picture(strip, new Rect(204f, -1f, 16f, 16f), RogueArt.Get(RogueArt.Mark.Spark));
        sparks = ui.Label(strip, new Rect(220f, 1f, 32f, 12f), "", 7f);
        card = new Card(ui, ui.root, new Rect(16f, 176f, 224f, 34f));
        card.root.gameObject.SetActive(false);
        hint = ui.Label(strip, new Rect(5f, 1f, 246f, 12f), "", 6.5f, TextAlignmentOptions.Center, StageUi.Text);
    }

    void OnDestroy() { if (current == this) current = null; }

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
        if (shownRevision != state.revision || shownRoom != state.room) Refresh(state);
        if (state.Phase is RoguePhase.Lost or RoguePhase.Won) End();
        else ShowCard(state);
        if (doorsAt >= 0f && Time.unscaledTime >= doorsAt) { doorsAt = -1f; Play(Sound.Doors); }
        ShowNotice();
        ShowBuilds(state);
        Run();
    }

    bool wasFight, wasLeaving;
    int doorsShown, armorBroken;
    float doorsAt = -1f;

    // What happens in the arena, heard by everybody at the same moment as they see it.
    void Listen(RogueState state, bool entered)
    {
        if (entered) { doorsShown = state.doors.Count; armorBroken = state.tally.armorBreaks; wasLeaving = false; }
        if (entered && state.Phase == RoguePhase.Fight && (RogueRun.IsElite || RogueRun.IsBoss)) Play(Sound.Danger);
        if (state.tally.armorBreaks > armorBroken) Play(Sound.Armor);
        armorBroken = state.tally.armorBreaks;
        if (wasFight && state.Phase is RoguePhase.Prize or RoguePhase.Won && !entered) Play(Sound.Clear);
        if (doorsShown == 0 && state.doors.Count > 0) doorsAt = Time.unscaledTime + RogueDirector.DoorsAfter;
        doorsShown = state.doors.Count;
        if (state.leaving && !wasLeaving) Play(Sound.Enter);
        wasLeaving = state.leaving;
    }


    void Refresh(RogueState state)
    {
        bool entered = shownRoom != state.room;
        shownRevision = state.revision;
        shownRoom = state.room;
        place.text = $"{RogueText.World(RogueRun.World)} {RogueRun.World}-{RogueRun.Place}";
        sparks.text = state.sparks.ToString();
        var build = RogueRun.Player(Me());
        if (Sofa) Share(state);
        else for (int i = 0; i < bombs.Length; i++)
        {
            var owned = build != null && i < build.bombs.Count ? build.bombs[i] : null;
            bool fused = build is { fused: true };
            bombs[i].enabled = owned != null && !(fused && i > 0);
            bombs[i].sprite = owned == null ? null : fused ? RogueBombs.Frames(RogueBombs.Encode((RogueBombs.Kind)build.bombs[0].kind, (RogueBombs.Kind)build.bombs[1].kind) + RogueBombs.FusedLook)?[1] : RogueArt.Bomb((RogueBombs.Kind)owned.kind);
            levels[i].text = owned == null || fused && i > 0 ? "" : fused ? RogueText.Get("Fused") : "Lv" + owned.level;
        }
        Listen(state, entered);
        // The fight is over: what is left to say about it would only hide what to do now.
        bool won = wasFight && state.Phase != RoguePhase.Fight;
        if (won) { notices.Clear(); noticeUntil = 0f; }
        wasFight = state.Phase == RoguePhase.Fight;
        // A fight that is special says who waits there and what it does.
        if (entered && state.Phase == RoguePhase.Fight && (RogueRun.IsElite || RogueRun.IsBoss))
        {
            notices.Enqueue(RogueRun.IsBoss ? RogueText.Get("Boss", state.boss) : RogueText.Get("Elite"));
            foreach (string id in state.modifiers)
                if (RogueContent.Find(RogueContent.Modifiers, id) is { } trick) notices.Enqueue(trick.Name + ": " + trick.Description);
        }
        foreach (var player in state.players) Compare(player, entered, won);
    }

    // An artefact and a curse are taken by touching them, so the ear confirms what the hand did.
    void Carry(RoguePlayer player, bool entered)
    {
        var now = (relics: player.relics.Count, curses: player.boons.Count);
        bool known = carried.TryGetValue(player.id, out var before);
        carried[player.id] = now;
        if (!known || entered || player.id != Me() && !Sofa) return;
        if (now.curses > before.curses) Play(Sound.Curse);
        else if (now.relics > before.relics) Play(Sound.Relic);
    }

    // An elite or a boss that falls makes the weakest bomb grow. It says so, or nobody knows where the level came from.
    const float GrownSeconds = 4.5f;
    float grownUntil;
    string grownTitle = "", grownText = "";

    void Compare(RoguePlayer player, bool entered, bool won)
    {
        var parts = new List<string>();
        foreach (var owned in player.bombs) parts.Add(owned.kind + ":" + owned.level);
        string now = string.Join(",", parts) + (player.fused ? "!" : "");
        Carry(player, entered);
        bool known = builds.TryGetValue(player.id, out string before);
        builds[player.id] = now;
        if (!known || entered || before == now || player.id != Me() && !Sofa) return;
        string who = Sofa ? $"P{player.id}: " : "";
        Play(player.fused && !before.EndsWith("!") ? Sound.Fusion : Sound.Prize);
        if (player.fused && !before.EndsWith("!")) notices.Enqueue(who + RogueText.Get("Fusion", RogueText.Fused((RogueBombs.Kind)player.bombs[0].kind, (RogueBombs.Kind)player.bombs[1].kind)));
        else
            foreach (var owned in player.bombs)
                if (owned.level == 1 && !before.Contains(owned.kind + ":")) notices.Enqueue(who + RogueText.Bomb((RogueBombs.Kind)owned.kind) + ": " + RogueText.BombDetail((RogueBombs.Kind)owned.kind, 1));
                else if (won && !before.Contains(owned.kind + ":" + owned.level))
                {
                    grownUntil = Time.unscaledTime + GrownSeconds;
                    grownTitle = RogueText.Get(RogueRun.IsBoss ? "BossBonus" : "EliteBonus");
                    grownText = who + RogueText.Get("Evolved", RogueText.Bomb((RogueBombs.Kind)owned.kind), owned.level) + "\n" + RogueText.BombDetail((RogueBombs.Kind)owned.kind, owned.level);
                }
                else if (!before.Contains(owned.kind + ":" + owned.level)) notices.Enqueue(who + RogueText.Get("Evolved", RogueText.Bomb((RogueBombs.Kind)owned.kind), owned.level));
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
        place.enabled = sparks.enabled = sparkIcon.enabled = line.Length == 0;
        foreach (var bomb in bombs) bomb.gameObject.SetActive(line.Length == 0);
        foreach (var level in levels) level.gameObject.SetActive(line.Length == 0);
        foreach (var piece in shared) piece.gameObject.SetActive(line.Length == 0);
    }

    // ----- What everybody carries -----

    // Around one screen each player gets a small place in the strip.
    static bool Sofa => !NetSync.IsOnline && RogueRun.State.players.Count > 1;
    readonly List<Image> shared = new();
    RectTransform backpack;

    static Sprite Picture(RoguePlayer build, int slot)
    {
        if (build == null || slot >= build.bombs.Count || build.fused && slot > 0) return null;
        return build.fused ? RogueBombs.Frames(RogueBombs.Encode((RogueBombs.Kind)build.bombs[0].kind, (RogueBombs.Kind)build.bombs[1].kind) + RogueBombs.FusedLook)?[1] : RogueArt.Bomb((RogueBombs.Kind)build.bombs[slot].kind);
    }

    void Share(RogueState state)
    {
        for (int i = 0; i < state.players.Count * RogueBombs.MaxKinds; i++)
        {
            if (shared.Count <= i) shared.Add(ui.Picture(strip, new Rect(82f + i * 14f + i / 2 * 2f, 0f, 14f, 14f), null));
            var picture = Picture(state.players[i / 2], i % 2);
            shared[i].enabled = picture;
            shared[i].sprite = picture;
        }
    }

    // One thing in the bag of a player, with what it does.
    readonly struct Carried
    {
        public readonly Sprite sprite;
        public readonly bool bad;
        public readonly string label, name, text; // The label stands in the place of a picture.
        public Carried(Sprite sprite, string name, string text, bool bad = false, string label = "") =>
            (this.sprite, this.name, this.text, this.bad, this.label) = (sprite, name, text, bad, label);
    }

    static List<Carried> Things(RoguePlayer build)
    {
        var list = new List<Carried>();
        var person = RogueContent.Character(PlayerPersistentStats.Get(build.id).Character);
        list.Add(new Carried(Portrait(build.character, (int)PlayerPersistentStats.Get(build.id).Skin), person?.Name ?? RogueText.Get("Player", build.id),
            build.passive && person is { effects: { Length: > 0 } } ? RogueText.Get("Passive") + ": " + person.Description : RogueText.Get("NoPassive")));
        var stats = RogueRun.Stats(build.id);
        string power = $"{RogueRun.BasePoints * (1f + (build.damage * RogueContent.Balance.damageStep + stats[RogueStat.damage]) / 100f):0}";
        list.Add(new Carried(null, RogueText.Get("Power", power), RogueText.Get("PowerText", build.damage, build.damage * RogueContent.Balance.damageStep), label: power));
        if (build.fused && build.bombs.Count > 1)
        {
            var (one, two) = ((RogueBombs.Kind)build.bombs[0].kind, (RogueBombs.Kind)build.bombs[1].kind);
            list.Add(new Carried(Picture(build, 0), RogueText.Fused(one, two) + "  " + RogueText.Get("Fused"),
                RogueText.Get("FusedText") + "\n" + RogueText.BombDetail(one, RogueBombs.MaxLevel) + "\n" + RogueText.BombDetail(two, RogueBombs.MaxLevel)));
        }
        else
            foreach (var owned in build.bombs)
            {
                var kind = (RogueBombs.Kind)owned.kind;
                // What it does now, and what the next level brings.
                string words = RogueText.BombDetail(kind, owned.level);
                if (owned.level < RogueBombs.MaxLevel) words += $"\n<color=#A8A4B8>{RogueText.Get("Level", owned.level + 1)}: {RogueText.BombDetail(kind, owned.level + 1)}</color>";
                list.Add(new Carried(RogueArt.Bomb(kind), RogueText.Bomb(kind) + "  " + RogueText.Get("Level", owned.level), words));
            }
        for (int i = 0; i < RogueRun.Skills; i++)
            if (RogueRun.HasSkill(build.id, i)) list.Add(new Carried(RogueArt.Skill(i), RogueText.Get("Skill" + i), RogueText.Get("SkillText" + i)));
        void Add(RogueItem[] from, string id, bool bad)
        {
            if (RogueContent.Find(from, id) is { } item) list.Add(new Carried(RogueArt.Icon(item.icon), item.Name, item.Description, bad));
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

    // The pause is the quiet moment to look at the build: left and right go through everything and say what it does.
    void ShowBuilds(RogueState state)
    {
        bool show = GamePauseController.IsPaused && !DebugMenu.IsOpen && state.Phase is not (RoguePhase.Lost or RoguePhase.Won);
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
        float y = 3f;
        foreach (var build in list)
        {
            float x = Left;
            foreach (var thing in Things(build))
            {
                if (thing.label.Length == 0 && !thing.sprite) continue;
                float width = thing.label.Length > 0 ? 20f : Step;
                if (x + width > Right + Step) { x = Left + Step; y += Row; }
                bag.Add((new Rect(x, y, width - 1f, Size), thing));
                x += width;
            }
            y += Row;
        }
        float height = y + 2f + tricks.Count * 9f;
        backpack = ui.Group("Builds", ui.root, new Rect(0f, 0f, StageUi.Width, StageUi.Height));
        var window = ui.Group("Bag", backpack, new Rect(8f, 207f - height, 240f, height));
        ui.Window(window, new Rect(0f, 0f, 240f, height), StageUi.Glass);
        picked = ui.Group("Picked", window, new Rect(0f, 0f, Size + 2f, Size + 2f));
        ui.Box(picked, new Rect(0f, 0f, Size + 2f, Size + 2f), StageUi.Selected, true);
        for (int i = 0; i < tricks.Count; i++)
            if (RogueContent.Find(RogueContent.Modifiers, tricks[i]) is { } trick)
                ui.Label(window, new Rect(5f, y + 1f + i * 9f, 230f, 8f), trick.Name + ": " + trick.Description, 5.5f, TextAlignmentOptions.Left, StageUi.Focus);
        foreach (var (area, thing) in bag)
        {
            if (thing.label.Length > 0) { ui.Label(window, area, thing.label, 6.5f, TextAlignmentOptions.Center, StageUi.Text); continue; }
            if (thing.bad) ui.Box(window, area, StageUi.Bad, true);
            ui.Picture(window, thing.bad ? new Rect(area.x + 1.5f, area.y + 1.5f, 9f, 9f) : area, thing.sprite);
        }
        about = new Card(ui, backpack, new Rect(4f, 2f, 248f, 52f), true);
        ui.Label(backpack, new Rect(212f, 5f, 36f, 11f), "<  >", 8f, TextAlignmentOptions.Right, StageUi.Focus);
        chosen = Mathf.Clamp(chosen, 0, Mathf.Max(0, bag.Count - 1));
        Point();
    }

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
            foreach (var offer in state.doors) Measure(offer, offer.cell);
            if (RogueDirector.RerollCell >= 0) Measure(null, RogueDirector.RerollCell);
        }
        // The strip says what to do. The card only opens next to something, on the other side of the arena.
        bool grown = near == null && !star && Time.unscaledTime < grownUntil && !GamePauseController.IsPaused;
        bool open = near != null || star || grown;
        if (card.root.gameObject.activeSelf != open) card.root.gameObject.SetActive(open);
        guide = !choosing ? "" : state.doorTimer > 0f ? RogueText.Get("Leaving", state.doorTimer.ToString("0"))
            : RogueText.Get(state.prizes.Count == 0 ? "ChooseDoor" : state.prizes[0].Prize == RoguePrize.Curse ? "ChooseCurse" : "Choose");
        if (!open) return;
        StageUi.Place(card.root, new Rect(16f, low ? 28f : 175f, 224f, 34f));
        if (grown) card.Say(grownTitle, grownText);
        else if (star) card.Say(RogueText.Get("Reroll"), RogueText.Get("RerollText"));
        else Describe(near, state.doors.Contains(near), RogueRun.Player(who.PlayerId));
    }

    void Describe(RogueOffer offer, bool door, RoguePlayer build)
    {
        if (door)
        {
            string title = offer.rare ? "?" : RogueText.Get("Prize" + offer.Prize);
            string text = offer.rare ? RogueText.Get("Hidden") : About(offer.Prize);
            int ahead = RogueRun.State.room % RogueRun.RoomsPerWorld + 2;
            string warning = offer.danger ? "Danger" : ahead == RogueRun.EliteRoom ? "AheadElite" : ahead == RogueRun.RoomsPerWorld ? "AheadBoss" : "";
            card.Say(RogueText.Get("NextPrize", title), warning.Length > 0 ? RogueText.Get(warning) + " " + text : text);
            return;
        }
        string twice = offer.rare && offer.Prize != RoguePrize.Relic ? " " + RogueText.Get("Double") : "";
        switch (offer.Prize)
        {
            case RoguePrize.Relic:
                var relic = RogueContent.Find(RogueContent.Relics, offer.item);
                card.Say(relic?.Name ?? "", relic?.Description ?? "");
                break;
            case RoguePrize.Curse:
                var good = RogueContent.Find(RogueContent.Curses, offer.item);
                var bad = RogueContent.Find(RogueContent.Curses, offer.second);
                card.Say($"{good?.Name} / {bad?.Name}", $"<color=#8CF080>+ {good?.Description}</color>\n<color=#FF8C7C>- {bad?.Description}</color>");
                break;
            case RoguePrize.Special:
                var kind = (RogueBombs.Kind)offer.bomb;
                var owned = build?.Bomb(kind);
                bool full = build != null && !RogueBombs.Wants(build, kind);
                int level = Mathf.Min((owned?.level ?? 0) + (offer.rare ? 2 : 1), RogueBombs.MaxLevel);
                card.Say($"{RogueText.Bomb(kind)}  {RogueText.Get("Level", level)}", !full ? RogueText.BombDetail(kind, level)
                    : RogueText.Get(RogueBombs.Weakest(build) == null ? "Full" : "Weakest"));
                break;
            case RoguePrize.Skill: card.Say(RogueText.Get("Skill" + offer.bomb), RogueText.Get("SkillText" + offer.bomb)); break;
            default: card.Say(RogueText.Get("Prize" + offer.Prize), About(offer.Prize) + twice); break;
        }
    }

    static string About(RoguePrize prize) => prize == RoguePrize.Damage ? RogueText.Get("AboutDamage", RogueContent.Balance.damageStep)
        : prize == RoguePrize.Curse ? "" : RogueText.Get("About" + prize);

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
            widget.focused = () => hint.Say(item.Name, item.Description);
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
    static void ResetCurrent() => current = null;
}

namespace Assets.Scripts.Netcode
{
    // The owner of the room decides what comes after a run.
    public struct RogueChoice : NetworkMessage { public bool again; }
}
