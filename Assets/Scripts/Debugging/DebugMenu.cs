using System;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using Mirror;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Test builds only: L and R together open and close a list with everything that player carries, to change it on the spot.
// Online each tester changes their own player and the server applies it, so it only works in a room of a test build.
public sealed class DebugMenu : RoguePages
{
    static DebugMenu current;
    static bool reading;

    public static bool IsOpen => current && current.pages.Count > 0;
    // The arena does not hear what is pressed for the menu.
    public static bool BlocksInput => IsOpen && !reading;
    // The updater channel only exists in the builds of the test environment.
    public static bool Allowed => Application.isEditor || Resources.Load<TextAsset>("OnlineUpdateChannel") is { } channel && channel.text.Trim().Length > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        current = null;
        reading = false;
        opener = 1;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (current || Application.isBatchMode || !Allowed) return;
        current = new GameObject("Debug Menu").AddComponent<DebugMenu>();
        DontDestroyOnLoad(current.gameObject);
    }

    // Around one sofa it belongs to whoever opened it.
    static int opener = 1;
    static int Me => NetSync.IsOnline ? BombermanNetworkManager.LocalRoomPlayerId : opener;

    int[] values = Array.Empty<int>();
    int height;

    void Start()
    {
        ui = new StageUi(transform);
        SceneManager.sceneLoaded += Loaded;
    }

    void OnDestroy() => SceneManager.sceneLoaded -= Loaded;
    void Loaded(Scene scene, LoadSceneMode mode) => Shut();

    void Update()
    {
        var input = PlayerInputManager.Instance;
        if (input == null) return;
        reading = true;
        int by = Combo(input);
        bool combo = by > 0;
        if (combo && !IsOpen) opener = by;
        if (IsOpen)
        {
            if (combo || !DebugItems.Body(Me)) Shut();
            else Run();
        }
        else if (combo && !GamePauseController.IsPaused && DebugItems.Body(Me) && !(StageIntroTransition.Instance && StageIntroTransition.Instance.IntroRunning)) Show();
        else if (combo && !DebugItems.Body(Me)) OpenAll();
        if (told && Time.unscaledTime >= toldUntil) { Destroy(told.gameObject); told = null; }
        reading = false;
    }

    // Outside the arena the same two buttons open everything that has to be earned, in every mode of this machine.
    public static event Action Opened;
    RectTransform told;
    float toldUntil;

    void OpenAll()
    {
        Earn(SaveSystem.PersonalProfile);
        // In a room the settings of the match are a copy, and the owner chooses from it.
        if (SaveSystem.HasOnlineCoopSettings && BombermanNetworkManager.IsRoomAdmin) Earn(SaveSystem.Data);
        SaveSystem.SavePersonalProfile();
        RogueRun.TellRoster();
        Opened?.Invoke();
        ui.Fit();
        if (told) Destroy(told.gameObject);
        told = ui.Group("Told", ui.root, new Rect(48f, 98f, 160f, 24f));
        ui.Window(told, new Rect(0f, 0f, 160f, 24f), StageUi.Dark);
        ui.Label(told, new Rect(4f, 0f, 152f, 24f), "DEBUG: ALL UNLOCKED", 8f, TextAlignmentOptions.Center, StageUi.Focus);
        toldUntil = Time.unscaledTime + 2f;
        Play(Sound.Prize);
    }

    public static void Earn(SaveData profile)
    {
        UnlockProgress.EarnEverything(profile);
        (profile.rogue ??= new RogueProfile()).OpenEverything();
    }

    // The keyboard or controller of any seat may ask for it.
    internal static int Combo(PlayerInputManager input)
    {
        for (int id = 1; id <= GameSession.MaxPlayerId; id++)
            if (input.Get(PlayerAction.ActionL, id) && input.Get(PlayerAction.ActionR, id) && (input.GetDown(PlayerAction.ActionL, id) || input.GetDown(PlayerAction.ActionR, id))) return id;
        return 0;
    }

    void Shut()
    {
        if (!IsOpen) return;
        while (pages.Count > 0) Close();
        if (!NetSync.IsOnline) GamePauseController.HoldForDebug(false);
    }

    void Show()
    {
        Swallow();
        // Around one sofa the game waits. In a room it goes on for the others.
        if (!NetSync.IsOnline) GamePauseController.HoldForDebug(true);
        var page = Open("Debug", true);
        page.back = Shut;
        ui.Window(page.root, new Rect(20f, 14f, 216f, 196f), StageUi.Dark);
        ui.Label(page.root, new Rect(26f, 18f, 204f, 12f), $"DEBUG  P{Me}", 8f, TextAlignmentOptions.Center, StageUi.Focus);
        var area = new Rect(26f, 34f, 198f, 168f);
        height = 0;
        values = NetSync.IsOnline && !NetSync.IsServer ? Array.Empty<int>() : DebugItems.Read(Me);
        for (int i = 0; i < DebugItems.Count; i++)
        {
            if (!RogueRun.Active && DebugItems.OnlyRogue(i)) continue;
            int item = i;
            var row = page.Add(new Rect(area.x, area.y + height * 14f, area.width, 13f), DebugItems.Name(i), null, null, StageUi.Panel, size: 6.5f, align: TextAlignmentOptions.Left);
            row.scrolls = true;
            var value = ui.Label(row.rect, new Rect(area.width - 82f, 0f, 78f, 13f), "", 6.5f, TextAlignmentOptions.Right, StageUi.Focus);
            row.adjust = step => Change(item, step);
            row.refresh = _ => value.text = item < values.Length ? DebugItems.Show(item, values[item]) : "";
            row.refresh(row);
            height++;
        }
        page.Scrollable(area, height * 14f, 14f);
        page.FocusFirst();
        if (NetSync.IsOnline && !NetSync.IsServer) Change(-1, 0);
    }

    void Change(int item, int step)
    {
        if (NetSync.IsOnline && !NetSync.IsServer)
        {
            NetworkClient.Send(new DebugItemRequest { item = item, step = step });
            return;
        }
        DebugItems.Apply(Me, item, step);
        values = DebugItems.Read(Me);
    }

    // The server answers with what the player has now.
    public static void Receive(int[] fresh)
    {
        if (!IsOpen || fresh == null) return;
        current.values = fresh;
        current.Top.Refresh();
    }
}

// What the menu changes. It runs where the game is decided.
public static class DebugItems
{
    const int Bombs = 0, Fire = 1, Speed = 2, Life = 3, Skills = 4, Special = 11, Mount = 12, Damage = 13, FirstBomb = 14, FirstLevel = 15, SecondBomb = 16, SecondLevel = 17, Fusion = 18, Coins = 19, Relics = 20;

    static readonly ItemType[] skills = { ItemType.FullFire, ItemType.BombKick, ItemType.BombPunch, ItemType.PowerGlove, ItemType.LineBomb, ItemType.BombPass, ItemType.DestructiblePass };
    static readonly ItemType[] specials = { ItemType.PierceBomb, ItemType.ControlBomb, ItemType.PowerBomb, ItemType.RubberBomb, ItemType.MagnetBomb, ItemType.SearchBomb, ItemType.CherryBomb };
    static readonly string[] names = { "BOMBS", "FIRE", "SPEED", "LIFE", "FULL FIRE", "KICK", "PUNCH", "GLOVE", "LINE BOMB", "BOMB PASS", "BLOCK PASS", "SPECIAL BOMB", "MOUNT",
        "ROGUE DAMAGE", "ROGUE BOMB 1", "  LEVEL", "ROGUE BOMB 2", "  LEVEL", "FUSION", "COINS" };

    public static int Count => Relics + RogueContent.Relics.Length + RogueContent.Curses.Length;
    public static bool OnlyRogue(int item) => item >= Damage;

    static RogueItem Thing(int item) => item - Relics < RogueContent.Relics.Length ? RogueContent.Relics[item - Relics] : RogueContent.Curses[item - Relics - RogueContent.Relics.Length];

    public static string Name(int item) => item < Relics ? names[item] : Thing(item).Name;

    public static string Show(int item, int value) => item switch
    {
        Special => value == 0 ? "-" : specials[value - 1].ToString(),
        Mount => ((MountedType)value).ToString(),
        FirstBomb or SecondBomb => value < 0 ? "-" : RogueText.Bomb((RogueBombs.Kind)value),
        Bombs or Fire or Speed or Life or Damage or FirstLevel or SecondLevel or Coins => value.ToString(),
        _ => value > 0 ? "ON" : "-"
    };

    public static MovementController Body(int id)
    {
        foreach (var player in FrameObjectCache<MovementController>.Active())
            if (player && player.CompareTag("Player") && player.PlayerId == id && !player.isDead) return player;
        return null;
    }

    static bool Has(PlayerPersistentStats.PlayerState state, ItemType item) => item switch
    {
        ItemType.FullFire => state.HasFullFire, ItemType.BombKick => state.CanKickBombs, ItemType.BombPunch => state.CanPunchBombs, ItemType.PowerGlove => state.HasPowerGlove,
        ItemType.LineBomb => state.HasLineBomb, ItemType.BombPass => state.CanPassBombs, ItemType.DestructiblePass => state.CanPassDestructibles,
        ItemType.PierceBomb => state.HasPierceBombs, ItemType.ControlBomb => state.HasControlBombs, ItemType.PowerBomb => state.HasPowerBomb,
        ItemType.RubberBomb => state.HasRubberBombs, ItemType.MagnetBomb => state.HasMagnetBomb, ItemType.SearchBomb => state.HasSearchBomb, ItemType.CherryBomb => state.HasCherryBomb, _ => false
    };

    static void Drop(PlayerPersistentStats.PlayerState state, ItemType item)
    {
        switch (item)
        {
            case ItemType.FullFire: state.HasFullFire = false; break;
            case ItemType.BombKick: state.CanKickBombs = false; break;
            case ItemType.BombPunch: state.CanPunchBombs = false; break;
            case ItemType.PowerGlove: state.HasPowerGlove = false; break;
            case ItemType.LineBomb: state.HasLineBomb = false; break;
            case ItemType.BombPass: state.CanPassBombs = false; break;
            case ItemType.DestructiblePass: state.CanPassDestructibles = false; break;
        }
    }

    public static int[] Read(int id)
    {
        var values = new int[Count];
        if (Body(id) is not { } body || !body) return values;
        var bombs = body.GetComponent<BombController>();
        var state = PlayerPersistentStats.Capture(body, bombs);
        values[Bombs] = bombs.bombAmout;
        values[Fire] = bombs.explosionRadius;
        values[Speed] = PlayerPersistentStats.SpeedInternalToLevel(body.SpeedInternal);
        values[Life] = body.TryGetComponent<CharacterHealth>(out var health) ? health.life : 1;
        for (int i = 0; i < skills.Length; i++) values[Skills + i] = Has(state, skills[i]) ? 1 : 0;
        values[Special] = Array.FindIndex(specials, item => Has(state, item)) + 1;
        values[Mount] = (int)state.MountedLouie;
        values[FirstBomb] = values[SecondBomb] = -1;
        if (!RogueRun.Active || RogueRun.Player(id) is not { } build) return values;
        values[Damage] = build.damage;
        for (int i = 0; i < Mathf.Min(2, build.bombs.Count); i++) (values[FirstBomb + i * 2], values[FirstLevel + i * 2]) = (build.bombs[i].kind, build.bombs[i].level);
        values[Fusion] = build.fused ? 1 : 0;
        values[Coins] = build.Coins;
        for (int i = Relics; i < Count; i++) values[i] = Carried(build, Thing(i)).Contains(Thing(i).id) ? 1 : 0;
        return values;
    }

    static List<string> Carried(RoguePlayer build, RogueItem thing) =>
        Array.IndexOf(RogueContent.Relics, thing) >= 0 ? build.relics : thing.kind == "boon" ? build.boons : build.banes;

    static int Around(int value, int from, int to) => value > to ? from : value < from ? to : value;

    public static void Apply(int id, int item, int step)
    {
        if (item < 0 || item >= Count || step == 0 || Body(id) is not { } body || !body) return;
        step = step > 0 ? 1 : -1;
        var bombs = body.GetComponent<BombController>();
        if (item <= Life)
        {
            RogueDirector.Shift(id, body.gameObject, item switch { Bombs => RogueStat.bombs, Fire => RogueStat.fire, Speed => RogueStat.speed, _ => RogueStat.hearts }, step);
            return;
        }
        if (item < Mount)
        {
            int now = Read(id)[item];
            PlayerPersistentStats.Rewrite(body, bombs, state =>
            {
                if (item == Special)
                {
                    int next = Around(now + step, 0, specials.Length);
                    state.HasPierceBombs = state.HasControlBombs = state.HasPowerBomb = state.HasRubberBombs = state.HasMagnetBomb = state.HasSearchBomb = state.HasCherryBomb = false;
                    if (next > 0) PlayerPersistentStats.Take(state, specials[next - 1]);
                }
                else if (now > 0) Drop(state, skills[item - Skills]);
                else PlayerPersistentStats.Take(state, skills[item - Skills]);
            });
            return;
        }
        if (item == Mount)
        {
            if (!body.TryGetComponent<PlayerMountCompanion>(out var companion)) return;
            // Getting off takes a moment, so a new animal comes after the old one left.
            if (body.IsMounted) { companion.LoseMount(); return; }
            var kinds = StageBoss.Mounts;
            lastMount = Around(lastMount + step, 1, kinds.Length - 1);
            PlayerPersistentStats.Rewrite(body, bombs, state => state.MountedLouie = kinds[lastMount]);
            return;
        }
        if (!RogueRun.Active || RogueRun.Player(id) is not { } build) return;
        ChangeBuild(build, item, step);
        RogueRun.Changed();
        BombermanNetworkManager.ServerSendCoopSession();
    }

    static int lastMount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => lastMount = 0;

    static void ChangeBuild(RoguePlayer build, int item, int step)
    {
        switch (item)
        {
            case Damage: build.damage = Mathf.Max(0, build.damage + step); return;
            case Coins: build.gold = Mathf.Max(0f, build.gold + step * 10f); return;
            case Fusion:
                build.fused = !build.fused && build.bombs.Count > 1;
                if (build.fused) foreach (var bomb in build.bombs) bomb.level = RogueBombs.MaxLevel;
                return;
            case FirstBomb or SecondBomb:
                int slot = item == FirstBomb ? 0 : 1;
                if (slot > build.bombs.Count) slot = build.bombs.Count;
                int kind = slot < build.bombs.Count ? Array.IndexOf(RogueBombs.All, (RogueBombs.Kind)build.bombs[slot].kind) : -1;
                // The same kind does not fit twice.
                do kind = Around(kind + step, -1, RogueBombs.All.Length - 1);
                while (kind >= 0 && build.bombs.Exists(bomb => bomb.kind == (int)RogueBombs.All[kind] && build.bombs.IndexOf(bomb) != slot));
                build.fused = false;
                if (kind < 0) { if (slot < build.bombs.Count) build.bombs.RemoveAt(slot); }
                else if (slot < build.bombs.Count) build.bombs[slot].kind = (int)RogueBombs.All[kind];
                else build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.All[kind], level = 1 });
                return;
            case FirstLevel or SecondLevel:
                int which = item == FirstLevel ? 0 : 1;
                if (which >= build.bombs.Count) return;
                build.fused = false;
                build.bombs[which].level = Around(build.bombs[which].level + step, 1, RogueBombs.MaxLevel);
                return;
        }
        var thing = Thing(item);
        var carried = Carried(build, thing);
        if (!carried.Remove(thing.id)) RogueRun.Carry(build, thing, carried);
    }
}

namespace Assets.Scripts.Netcode
{
    public struct DebugItemRequest : NetworkMessage { public int item, step; }
    public struct DebugItemView : NetworkMessage { public int[] values; }

    public partial class BombermanNetworkManager
    {
        // Only the player who asks, and only on a server of the test environment.
        void HandleDebugItems(NetworkConnectionToClient connection, DebugItemRequest request)
        {
            if (!DebugMenu.Allowed || !playerIdByConnection.TryGetValue(connection.connectionId, out int id) || IsSpectatorConnection(connection) || !IsOnlinePauseGameplay) return;
            DebugItems.Apply(id, request.item, request.step);
            connection.Send(new DebugItemView { values = DebugItems.Read(id) });
        }
    }
}
