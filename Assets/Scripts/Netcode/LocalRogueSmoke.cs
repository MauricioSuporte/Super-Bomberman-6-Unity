#if UNITY_EDITOR || DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.Netcode
{
    // Development only: "-rogue-smoke" walks a room through a roguelike run and writes what every peer sees.
    // The server decides, the clients only report. Tools/Roguelike/smoke_online.py compares the reports.
    [DefaultExecutionOrder(-190)] // Its keys count for the frame that starts, right after the real ones are read.
    sealed class LocalRogueSmoke : MonoBehaviour
    {
        readonly Queue<PlayerAction> keys = new();
        void Update() { if (keys.Count > 0 && PlayerInputManager.Instance) PlayerInputManager.Instance.TapSynthetic(1, keys.Dequeue()); }

        string pictures, last = "";
        int rooms;
        bool gimmicks;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-rogue-smoke");
            if (!Debug.isDebugBuild || index < 0) return;
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SB6_SAVE_DIRECTORY"))) throw new InvalidOperationException("-rogue-smoke needs an isolated SB6_SAVE_DIRECTORY");
            var smoke = new GameObject("Roguelike Smoke").AddComponent<LocalRogueSmoke>();
            smoke.rooms = index + 1 < args.Length && int.TryParse(args[index + 1], out int rooms) ? rooms : 7;
            int folder = Array.IndexOf(args, "-rogue-smoke-pictures");
            smoke.gimmicks = Array.IndexOf(args, "-rogue-smoke-gimmicks") >= 0;
            smoke.pictures = folder >= 0 && folder + 1 < args.Length ? args[folder + 1] : "";
            DontDestroyOnLoad(smoke.gameObject);
        }

        static void Say(string text) => Debug.Log("[RogueSmoke] " + text);

        IEnumerator Start()
        {
            while (!NetSync.IsOnline) yield return null;
            bool endless = BombermanNetworkManager.RoomMode == OnlineRoomMode.Endless;
            if (!NetSync.IsServer) { StartCoroutine(ReportLobby()); StartCoroutine(ReportMarker()); StartCoroutine(ReportQuake()); StartCoroutine(ReportSmoke()); StartCoroutine(ReportGimmicks()); }
            if (gimmicks) { if (NetSync.IsServer) yield return DecideGimmicks(); yield break; }
            if (!NetSync.IsServer) StartCoroutine(ReportEndless());
            yield return NetSync.IsServer ? endless ? DecideEndless() : Decide() : Report();
        }

        // ----- Server -----

        IEnumerator Until(Func<bool> done, float seconds, string what)
        {
            for (float end = Time.realtimeSinceStartup + seconds; !done();)
            {
                if (Time.realtimeSinceStartup > end) { Say("FAILED timeout " + what); Application.Quit(3); yield break; }
                yield return null;
            }
        }

        static bool Ready(int room) => RogueRun.Active && RogueRun.State.room == room && RogueRun.State.Stop == RogueStop.None && SceneManager.GetActiveScene().name == AdventureSession.SceneName &&
            RogueDirector.Instance && RogueDirector.Instance.Fighting && RogueRun.State.players.TrueForAll(build => RogueDirector.Body(build.id));

        static string Offers(RogueState state) => string.Join("/", state.prizes.ConvertAll(offer => $"{offer.Prize}{offer.bomb}"));

        IEnumerator Decide()
        {
            yield return Until(() => RogueRun.Active, 180f, "start");
            for (int room = 0; room < rooms; room++)
            {
                int now = room;
                yield return Until(() => Ready(now), 40f, "room " + room);
                yield return new WaitForSecondsRealtime(2f);
                Say($"server room={room} foes={RogueFoeBody.All.Count}");
                if (room == 1) { yield return LeaveAndGoOn(); yield return FallOnce(); yield return StayDown(); }
                Say($"server standing room={room} players={Standing()}");
                foreach (var build in RogueRun.State.players) if (RogueDirector.Body(build.id) is { } safe && safe) safe.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
                if (room == 0)
                {
                    // The bombs on the floor blink before a quake.
                    foreach (var build in RogueRun.State.players)
                        if (RogueDirector.Body(build.id) is { } planter && planter) Say("server quake bomb=" + planter.GetComponent<BombController>().TryPlaceBombAtIgnoringInputLock(planter.transform.position));
                    QuakeAlarm.Ring(StageHazards.QuakeWarning);
                    yield return new WaitForSecondsRealtime(StageHazards.QuakeWarning + 2f);
                }
                if (room == 2)
                {
                    // An elite whose door promised a special bomb, and players without any.
                    RogueRun.State.prize = (int)RoguePrize.Special;
                    foreach (var build in RogueRun.State.players) { build.bombs.Clear(); build.fused = false; build.stats = null; }
                }
                if (room is 3 or 6) RogueRun.State.danger = true; // As if its door had a skull.
                if (RogueRun.IsBoss) yield return new WaitForSecondsRealtime(12f); // The tractors of the first rival drive by.
                float end = Time.realtimeSinceStartup + 25f;
                while (RogueRun.State.Phase == RoguePhase.Fight && Time.realtimeSinceStartup < end)
                {
                    foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All))
                        if (foe && foe.Health && !foe.Health.IsDead) { foe.Health.StopInvulnerability(); RogueCombat.Kill(foe.Health); }
                    yield return new WaitForSecondsRealtime(0.1f);
                }
                yield return Until(() => RogueRun.State.Phase == RoguePhase.Prize && RogueRun.State.prizes.Count > 0, 10f, "prize " + room);
                yield return new WaitForSecondsRealtime(1f);
                // After a rival the deals follow its prize, and in the first room the simple things follow the special bomb.
                for (int round = 0; round == 0 || round < 2 && (room == 0 || RogueRun.State.doors.Count == 0); round++)
                {
                    if (round > 0) yield return new WaitForSecondsRealtime(1f);
                    if (room == 0) Say($"server first room round={round} prizes={Offers(RogueRun.State)} doors={RogueRun.State.doors.Count}");
                    foreach (var build in new List<RoguePlayer>(RogueRun.State.players))
                    {
                        var prizes = RogueRun.State.prizes;
                        // Nobody takes a relic twice, so the next one may be the first that fits.
                        for (int i = 0, count = prizes.Count; i < count && !RogueRun.Pick(build.id, prizes[(build.id + i) % count], RogueDirector.Body(build.id)); i++) { }
                    }
                }
                if (room == 2) Say($"server elite bombs={string.Join("/", RogueRun.State.players.ConvertAll(build => string.Join("+", build.bombs.ConvertAll(bomb => bomb.level))))}");
                if (RogueRun.State.danger)
                {
                    // Behind a skull everybody has a second thing to take, and never a third one.
                    var each = RogueRun.State.players.FindAll(build => RogueDirector.Alive(build.id));
                    string first = string.Join("/", each.ConvertAll(build => build.taken.Count));
                    for (int more = 0; more < 2; more++)
                        foreach (var build in each)
                            foreach (var prize in new List<RogueOffer>(RogueRun.State.prizes))
                                if (!build.picked) RogueRun.Pick(build.id, prize, RogueDirector.Body(build.id));
                    Say($"server danger room={room} first={first} taken={string.Join("/", each.ConvertAll(build => build.taken.Count))} left={RogueRun.State.prizes.Count}");
                    RogueRun.Changed();
                }
                yield return Until(() => RogueRun.State.doors.Count > 0, 5f, "doors " + room);
                yield return new WaitForSecondsRealtime(1.5f);
                if (room == 2)
                {
                    // The two arrows, placed by the server only.
                    RogueRun.State.players[0].rerolls = 1;
                    RogueRun.Changed();
                    yield return new WaitForSecondsRealtime(1f);
                    float gap = float.MaxValue;
                    int star = RogueRun.State.reroll;
                    foreach (var build in RogueRun.State.players)
                        if (star >= 0 && RogueDirector.Body(build.id) is { } body && body)
                            gap = Mathf.Min(gap, Vector2.Distance(body.transform.position, BattleArenaLayout.CellCenter(star % CustomStage.Width, star / CustomStage.Width)));
                    RogueRun.Reroll(RogueRun.State.players[0].id);
                    yield return new WaitForSecondsRealtime(1f);
                    Say($"server star room={room} cell={star}/{RogueRun.State.reroll} gap={gap.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} doors={string.Join("/", RogueRun.State.doors.ConvertAll(door => door.cell))}");
                }
                if (room == rooms - 1) break;
                // One of them goes first, so the countdown for the other shows up.
                // Before the first rival to the shop, before the second one to the free item.
                var way = RogueRun.State.doors[0].stop == 0 ? RogueRun.State.doors[0] : RogueRun.State.doors.Find(offer => (offer.Stop == RogueStop.Shop) == (RogueRun.World != 2));
                bool stops = way.stop != 0;
                if (room == 0)
                {
                    // Whoever travels through a teleporter has no body: the door below must wait.
                    void Bodies(bool on) { foreach (var build in RogueRun.State.players) if (RogueDirector.Body(build.id) is { } body && body && body.TryGetComponent<Collider2D>(out var shape)) shape.enabled = on; }
                    Bodies(false);
                    foreach (var build in RogueRun.State.players) Stand(build.id, way.cell);
                    yield return new WaitForSecondsRealtime(1.6f);
                    Say($"server passed over door chosen={RogueRun.State.players.Exists(build => build.door >= 0)} leaving={RogueRun.State.leaving}");
                    Bodies(true);
                }
                foreach (var build in RogueRun.State.players)
                {
                    Stand(build.id, way.cell);
                    if (room == 1) yield return new WaitForSecondsRealtime(0.8f);
                }
                RogueRun.State.players.ForEach(build => build.door = RogueRun.State.doors.IndexOf(way));
                if (!stops) continue;
                yield return Until(() => RogueRun.State.Stop != RogueStop.None && SceneManager.GetActiveScene().name == AdventureSession.SceneName && RogueDirector.Instance && RogueRun.State.players.TrueForAll(build => RogueDirector.Body(build.id)), 40f, "stop " + room);
                yield return new WaitForSecondsRealtime(3f);
                if (RogueRun.State.Stop == RogueStop.Shop) foreach (var build in RogueRun.State.players) build.gold = 200f;
                RogueRun.Changed();
                BombermanNetworkManager.ServerSendCoopSession();
                int stock = RogueRun.State.prizes.Count;
                foreach (var build in RogueRun.State.players)
                {
                    if (RogueRun.State.prizes.Find(offer => offer.price > 0 ? RogueRun.CanBuy(build.id, offer, RogueDirector.Body(build.id)) : !build.picked) is not { } wish) continue;
                    Stand(build.id, wish.cell);
                    yield return new WaitForSecondsRealtime(1.5f);
                }
                Say($"server stop={RogueRun.State.Stop} world={RogueRun.World} stock={stock} left={RogueRun.State.prizes.Count} doors={RogueRun.State.doors.Count} coins={string.Join("/", RogueRun.State.players.ConvertAll(build => build.Coins))}");
                yield return new WaitForSecondsRealtime(1f);
                foreach (var build in RogueRun.State.players) Stand(build.id, RogueRun.State.doors[0].cell);
            }
            Say("server party falls");
            // Nobody dies choosing a prize, so the end is asked for directly.
            RogueRun.Fail();
            BombermanNetworkManager.ServerSendCoopSession();
            int seed = RogueRun.State.seed;
            yield return Until(() => RogueRun.Active && RogueRun.State.seed != seed && Ready(0), 40f, "second run");
            Say("server second run");
            yield return new WaitForSecondsRealtime(2f);
            RogueRun.Fail();
            BombermanNetworkManager.ServerSendCoopSession();
            yield return Until(() => SceneManager.GetActiveScene().name == RogueRun.HubScene && BombermanNetworkManager.RogueAsked.open, 30f, "hub");
            // From the menu of the room into another run. Somebody asked for a face that is worn already.
            yield return Until(() => RogueRun.Active && Ready(0), 40f, "run from the menu");
            Say($"server menu run players={RogueRun.State.players.Count} faces={string.Join("/", RogueRun.State.players.ConvertAll(build => PlayerPersistentStats.Get(build.id).Character + "-" + PlayerPersistentStats.Get(build.id).Skin))}");
            yield return new WaitForSecondsRealtime(2f);
            Say("server done");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(0);
        }

        // The whole room leaves in the middle of a fight. The machine of the owner keeps the run, and it goes on from there.
        IEnumerator LeaveAndGoOn()
        {
            static string Brief(RogueSnapshot moment)
            {
                var people = moment.people.ConvertAll(person => $"{person.id}:{person.life}:{person.bombs}:{person.fire}:{person.character}:{person.skin}:{person.place}");
                var foes = moment.foes.ConvertAll(foe => $"{foe.kind}:{foe.life}/{foe.full}+{foe.armor}");
                foes.Sort(StringComparer.Ordinal);
                return string.Join(";", people) + "|" + string.Join(";", foes) + "|" + Hash(string.Join(",", Array.ConvertAll(moment.blocks, one => one > 0))) + "|" + moment.coins.Count + "|" +
                    string.Join(";", moment.state.players.ConvertAll(JsonUtility.ToJson)) + "|" + string.Join(";", moment.hidden.ConvertAll(item => item.type + ":" + item.value).OrderBy(text => text, StringComparer.Ordinal));
            }
            bool endless = EndlessRun.Active;
            RogueSnapshot Picture() => endless ? EndlessDirector.Instance.Portray() : RogueDirector.Instance.Portray();
            foreach (int id in endless ? EndlessRun.State.players : RogueRun.State.players.ConvertAll(build => build.id)) RogueDirector.Body(id).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(5f);
            foreach (var foe in FindObjectsByType<EnemyMovementController>()) foe.speed = 0f;
            if (!endless)
            {
                RogueFoeBody.All[0].Hurt(3);
                RogueDirector.Instance.DropCoin(BattleArenaLayout.CellCenter(6, 5), 3f);
            }
            GamePauseController.Instance.WaitInPause();
            yield return new WaitForSecondsRealtime(0.5f);
            string was = Brief(Picture());
            int seed = endless ? EndlessRun.State.seed : RogueRun.State.seed, room = endless ? EndlessRun.State.round : RogueRun.State.room;
            AdventureSession.Leave();
            yield return Until(() => !QuickRooms.Active && SceneManager.GetActiveScene().name == (endless ? EndlessRun.HubScene : RogueRun.HubScene), 20f, "hub of the kept run");
            yield return Until(() => (endless ? RoundReady(room) : Ready(room)) && GamePauseController.IsPaused, 60f, "kept run");
            string now = Brief(Picture());
            Say($"server return same={now == was} seed={(endless ? EndlessRun.State.seed : RogueRun.State.seed) == seed}");
            if (now != was) Say($"before {was}\nafter {now}");
            yield return new WaitForSecondsRealtime(4f);
            GamePauseController.ForceUnpause();
            yield return new WaitForSecondsRealtime(1f);
        }

        static string Standing() => string.Join("/", RogueRun.State.players.FindAll(build => RogueDirector.Body(build.id) is { } body && body && !body.GetComponent<MovementController>().isDead).ConvertAll(build => build.id));

        // The first of them falls for good, and comes back only after the rival of the act.
        IEnumerator StayDown()
        {
            // Whoever stays up has one heart left. An enemy must not end the run here.
            foreach (var other in RogueRun.State.players.Skip(1)) if (RogueDirector.Body(other.id) is { } stands && stands) stands.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
            var body = RogueDirector.Body(RogueRun.State.players[0].id);
            var health = body.GetComponent<CharacterHealth>();
            for (float end = Time.realtimeSinceStartup + 6f; body && !body.GetComponent<MovementController>().isDead && Time.realtimeSinceStartup < end;)
            {
                health.StopInvulnerability();
                health.life = 1;
                health.TakeDamage(1);
                yield return null;
            }
            yield return new WaitForSecondsRealtime(3f);
        }

        // Each of them falls once with a second life, so both see their own and that of the other.
        IEnumerator FallOnce()
        {
            foreach (var build in new List<RoguePlayer>(RogueRun.State.players))
            {
                var body = RogueDirector.Body(build.id);
                var health = body.GetComponent<CharacterHealth>();
                var move = body.GetComponent<MovementController>();
                build.revives = 1;
                build.shield = 0;
                for (float end = Time.realtimeSinceStartup + 6f; !move.isDead && Time.realtimeSinceStartup < end;)
                {
                    health.StopInvulnerability();
                    health.life = 1;
                    health.TakeDamage(1);
                    yield return null;
                }
                bool rising = move.isDead && move.Rising;
                yield return Until(() => !move.isDead, 10f, "rise");
                Say($"server rise player={build.id} rising={rising} life={health.life} left={build.revives} phase={RogueRun.State.Phase}");
                yield return new WaitForSecondsRealtime(1f);
            }
        }

        static void Stand(int id, int cell)
        {
            if (RogueDirector.Body(id) is not { } body || !body) return;
            var place = BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
            if (body.TryGetComponent<NetworkTransformReliable>(out var sync)) sync.ServerTeleport(place, Quaternion.identity);
            else body.transform.position = place;
        }

        // What stands beside the ice, by its pictures. A client that built it twice would show more than the server.
        static int Decor()
        {
            var sheets = new HashSet<Texture>();
            foreach (var piece in Resources.Load<StageDecor>("StageEditor/Frames/Decor 22").pieces)
                foreach (var picture in piece.prefab.GetComponentsInChildren<SpriteRenderer>(true)) if (picture.sprite) sheets.Add(picture.sprite.texture);
            int count = 0;
            foreach (var sprite in FindObjectsByType<SpriteRenderer>()) if (sprite.enabled && sprite.sprite && sheets.Contains(sprite.sprite.texture)) count++;
            return count;
        }

        static bool RoundReady(int round) => EndlessRun.Active && EndlessRun.State.round == round && SceneManager.GetActiveScene().name == AdventureSession.SceneName &&
            EndlessDirector.Instance && EndlessDirector.Instance.Fighting && EndlessRun.State.players.TrueForAll(id => DebugItems.Body(id));

        // The water and the pieces beside the ice are what a client can draw wrong, so the game has to pass there.
        static int SeedWithSwampAndIce()
        {
            for (int seed = 77; ; seed++)
            {
                bool swamp = false, ice = false;
                for (int round = 0; round < 9; round += EndlessRun.ThemeEvery)
                {
                    var stage = EndlessRooms.Build(seed, round, 2, new List<string>(), out _);
                    swamp |= stage.ground == QuickRooms.SwampGround;
                    ice |= stage.frame == "22";
                }
                if (swamp && ice) return seed;
            }
        }

        IEnumerator DecideEndless()
        {
            EndlessRun.CheckSeed = SeedWithSwampAndIce();
            yield return Until(() => EndlessRun.Active, 180f, "start");
            for (int round = 0; round < rooms; round++)
            {
                int now = round;
                yield return Until(() => RoundReady(now), 40f, "round " + round);
                yield return new WaitForSecondsRealtime(2f);
                if (round == 1) { yield return LeaveAndGoOn(); EndlessRun.ChangeSong(1); }
                Say($"server round={round} decor={Decor()} song={EndlessRun.Playing}");
                float end = Time.realtimeSinceStartup + 25f;
                while (EndlessRun.State.Phase == EndlessPhase.Fight && Time.realtimeSinceStartup < end)
                {
                    foreach (int id in EndlessRun.State.players) if (DebugItems.Body(id) is { } safe && safe) safe.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(5f);
                    foreach (var foe in FindObjectsByType<EnemyMovementController>())
                        if (foe.TryGetComponent<CharacterHealth>(out var health) && !health.IsDead) { health.StopInvulnerability(); health.TakeDamage(9); }
                    if (EndlessRun.IsBoss && RogueDirector.Body(StageBoss.PlayerId) is { } rival && rival && rival.TryGetComponent<CharacterHealth>(out var life) && !life.IsDead) { life.StopInvulnerability(); life.TakeDamage(9); }
                    yield return new WaitForSecondsRealtime(0.2f);
                }
                EndStagePortal exit = null;
                yield return Until(() => EndlessRun.State.Phase == EndlessPhase.Clear && (exit = FindAnyObjectByType<EndStagePortal>()), 10f, "portal " + round);
                yield return new WaitForSecondsRealtime(2f);
                // Somebody may have fallen to a last blast.
                MovementController body = null;
                foreach (int id in EndlessRun.State.players) if (DebugItems.Body(id) is { } alive && alive) body = alive;
                if (!body) { Say("FAILED timeout body"); break; }
                if (body.TryGetComponent<NetworkTransformReliable>(out var sync)) sync.ServerTeleport(exit.transform.position, Quaternion.identity);
                else body.transform.position = exit.transform.position;
            }
            for (int run = 0; run < 2; run++)
            {
                int seed = EndlessRun.State.seed;
                yield return Until(() => EndlessRun.Active && EndlessDirector.Instance && EndlessDirector.Instance.Fighting, 40f, "last round");
                yield return new WaitForSecondsRealtime(2f);
                Say("server party falls");
                // The first game pays round 29 and the second one round 30, so the prize of a long game is seen in a short check.
                EndlessRun.Reward(PersonalAchievementEvent.BonsaberRound - 1 + run);
                EndlessRun.Fail(0);
                if (run == 0) yield return Until(() => EndlessRun.Active && EndlessRun.State.seed != seed && RoundReady(0), 40f, "second run");
            }
            yield return Until(() => SceneManager.GetActiveScene().name == EndlessRun.HubScene && BombermanNetworkManager.RogueAsked.open, 30f, "hub");
            yield return Until(() => BomberSkinSelectMenu.Embedded != null, 30f, "characters after the menu");
            yield return new WaitForSecondsRealtime(2f);
            Say("server done");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(0);
        }

        // One round for each machine that was seen broken online. The clients take pictures of it.
        static readonly (string name, Func<CustomLayout, bool> has)[] machines =
        {
            ("powder", map => map.Uses(3)), ("volcano", map => Count(map, StageGimmick.Volcano) > 0),
            ("push", map => PushPlace(map) != null), ("rocket", map => Count(map, StageGimmick.Rocket) > 0), ("penguin", map => Count(map, StageGimmick.Penguin) > 0)
        };

        static int Count(CustomLayout map, char symbol)
        {
            int count = 0;
            for (int cell = 0; cell < CustomStage.Cells; cell++) if (map.Gimmick(cell % CustomStage.Width, cell / CustomStage.Width) == symbol) count++;
            return count;
        }

        // A block that has a hole right beside it, and the side to hit it from.
        static (Vector2Int block, Vector2Int step)? PushPlace(CustomLayout map)
        {
            for (int y = 0; y < CustomStage.Height; y++)
            for (int x = 0; x < CustomStage.Width; x++)
                if (map.Gimmick(x, y) == StageGimmick.Push)
                    foreach (var step in new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down })
                        if (map.Gimmick(x + step.x, y - step.y) == StageGimmick.Hole) return (new Vector2Int(x, y), step);
            return null;
        }

        IEnumerator DecideGimmicks()
        {
            yield return Until(() => EndlessRun.Active && RoundReady(EndlessRun.State.round), 180f, "start");
            var players = new List<int>(EndlessRun.State.players);
            foreach (var (name, has) in machines)
            {
                int seed = 0, round = 0;
                for (int attempt = 0; attempt < 1000 && seed == 0; attempt++)
                {
                    int number = 500 + attempt / 10 * 7, place = attempt % 10; // Nothing can be seen in the dark round. The tractors come with the first rival of the Roguelike.
                    if (place == 7) continue;
                    if (EndlessRooms.Build(number, place, players.Count, new List<string>(), out _) is { } stage && has(new CustomLayout(stage))) (seed, round) = (number, place);
                    if (attempt % 10 == 9) yield return null;
                }
                if (seed == 0) { Say("server machine=" + name + " never found"); continue; }
                EndlessRun.Begin(players, seed, round);
                EndlessRun.Load();
                yield return null;
                yield return Until(() => RoundReady(round) && EndlessRun.State.seed == seed, 60f, name);
                Say($"server machine={name} seed={seed} round={round}");
                yield return new WaitForSecondsRealtime(1f);
                foreach (int id in players) if (RogueDirector.Body(id) is { } safe && safe) safe.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
                foreach (var foe in FindObjectsByType<EnemyMovementController>()) { foe.speed = 0f; if (foe.TryGetComponent<CharacterHealth>(out var health)) health.StartTemporaryInvulnerability(60f); }
                yield return new WaitForSecondsRealtime(2f);
                var map = CustomArena.Layout;
                var bombs = RogueDirector.Body(players[0]).GetComponent<BombController>();
                var game = GameManager.Instance;
                Vector3Int At(int x, int y) => BattleArenaLayout.Origin + new Vector3Int(x, -y, 0);
                if (name == "powder")
                    for (int cell = 0; cell < CustomStage.Cells; cell++)
                    {
                        if (map.Gimmick(cell % CustomStage.Width, cell / CustomStage.Width) != StageGimmick.Powder) continue;
                        bool placed = bombs.TryPlaceBombAtIgnoringInputLock(BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width));
                        Say("server powder bomb=" + placed);
                        if (placed) break;
                    }
                if (name == "push" && PushPlace(map) is { } push)
                {
                    var cell = At(push.block.x, push.block.y);
                    game.Hazards.HandleExplosionHit(null, (Vector2)game.indestructibleTilemap.GetCellCenterWorld(cell) - push.step, cell, game.indestructibleTilemap.GetTile(cell));
                    yield return new WaitForSecondsRealtime(4f);
                    var goal = cell + (Vector3Int)push.step;
                    Say($"server push cell={cell.x},{cell.y} goal={goal.x},{goal.y} gone={!game.indestructibleTilemap.HasTile(cell)} filled={!game.indestructibleTilemap.HasTile(goal)}");
                }
                if (name == "rocket")
                    for (int cell = 0; cell < CustomStage.Cells; cell++)
                        if (map.Gimmick(cell % CustomStage.Width, cell / CustomStage.Width) == StageGimmick.Rocket)
                        {
                            game.Hazards.HandleHit(bombs, BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width), At(cell % CustomStage.Width, cell / CustomStage.Width));
                            break;
                        }
                yield return new WaitForSecondsRealtime(name is "push" or "powder" ? 5f : name == "volcano" ? 17f : 12f);
            }
            Say("server done");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(0);
        }

        // ----- Clients -----

        const int Shots = 34;
        IEnumerator ReportGimmicks()
        {
            string seen = "";
            int number = 0, shot = 0;
            float next = 0f, stood = 0f, longest = 0f, step = 0f;
            var sounds = new HashSet<string>();
            var places = new Dictionary<SpriteRenderer, float>();
            while (true)
            {
                yield return null;
                if (!gimmicks && !(RogueRun.Active && RogueRun.IsBoss) || !QuickRooms.Active || SceneManager.GetActiveScene().name != AdventureSession.SceneName) continue;
                string key = $"{(EndlessRun.Active ? EndlessRun.State.seed : RogueRun.State.seed)}/{(EndlessRun.Active ? EndlessRun.State.round : RogueRun.State.room)}";
                if (shot == Shots) { shot++; Say($"client machine={number} longestStop={longest:0.000} largestStep={step:0.000} sounds={string.Join(",", sounds)}"); }
                if (key != seen)
                {
                    seen = key; number++; shot = 0; longest = step = stood = 0f; sounds.Clear(); places.Clear();
                }
                foreach (var source in FindObjectsByType<AudioSource>()) if (source.name == "CoopSound" && source.clip) sounds.Add(source.clip.name);
                // How evenly the tractors move on this screen, at one tile a second.
                foreach (var sprite in FindObjectsByType<SpriteRenderer>())
                {
                    if (!sprite.enabled || !sprite.sprite || !sprite.sprite.texture.name.Contains("Tractor", StringComparison.OrdinalIgnoreCase)) continue;
                    float y = sprite.transform.position.y;
                    if (places.TryGetValue(sprite, out float was) && Mathf.Abs(y - was) < 3f)
                    {
                        step = Mathf.Max(step, Mathf.Abs(y - was));
                        stood = y == was ? stood + Time.unscaledDeltaTime : 0f;
                        longest = Mathf.Max(longest, stood);
                    }
                    places[sprite] = y;
                }
                if (Time.realtimeSinceStartup < next || shot >= Shots) continue;
                next = Time.realtimeSinceStartup + 0.45f;
                Shoot($"machine{number}-{shot++:00}");
            }
        }

        // The menu of the mode opens for everybody. Its owner starts, goes on with the kept run, and leaves the last one open.
        IEnumerator ReportLobby()
        {
            int number = 0;
            while (true)
            {
                while (!BombermanNetworkManager.RogueAsked.open) yield return null;
                var asked = BombermanNetworkManager.RogueAsked;
                yield return new WaitForSecondsRealtime(2f);
                bool menu = asked.endless ? FindAnyObjectByType<EndlessHubController>() : FindAnyObjectByType<RogueHubController>();
                Say($"client lobby number={++number} kept={asked.kept} owner={BombermanNetworkManager.IsRoomAdmin} menu={menu} characters={BomberSkinSelectMenu.Embedded != null}");
                Shoot("lobby" + number);
                yield return new WaitForSecondsRealtime(0.5f);
                if (!asked.kept && !asked.endless && !BombermanNetworkManager.IsRoomAdmin) NetworkClient.Send(new RogueFaceWanted { character = (byte)PlayerPersistentStats.Get(1).Character, skin = (byte)PlayerPersistentStats.Get(1).Skin });
                yield return new WaitForSecondsRealtime(1f);
                if (!asked.kept && BombermanNetworkManager.IsRoomAdmin) NetworkClient.Send(new RogueRunAnswer { goOn = false });
                while (BombermanNetworkManager.RogueAsked.open) yield return null;
            }
        }

        // The smoke of the enemies that fall, as this screen draws it.
        IEnumerator ReportSmoke()
        {
            var model = StageFoe.Load("Springer").prefab.GetComponent<EnemyMovementController>().spriteDeath;
            var pictures = new HashSet<Sprite>(model.animationSprite);
            var clouds = new HashSet<int>();
            for (int told = 0;;)
            {
                yield return null;
                foreach (var sprite in FindObjectsByType<SpriteRenderer>())
                    if (sprite.enabled && sprite.sprite && pictures.Contains(sprite.sprite)) clouds.Add(sprite.GetEntityId().GetHashCode());
                if (clouds.Count > told) Say("client smoke clouds=" + (told = clouds.Count));
            }
        }

        // How often the bombs of this screen change between their colour and the red of the alarm.
        IEnumerator ReportQuake()
        {
            var red = new Dictionary<Bomb, bool>();
            int turns = 0;
            while (true)
            {
                yield return null;
                bool any = false;
                foreach (var bomb in Bomb.ActiveBombs)
                {
                    if (!bomb || bomb.HasExploded || !bomb.TryGetComponent<SpriteRenderer>(out var body)) continue;
                    bool now = body.color.r > 1.5f;
                    if (red.TryGetValue(bomb, out bool before) && before != now) turns++;
                    red[bomb] = now;
                    any = true;
                }
                if (any || turns == 0) continue;
                Say($"client quake bombs={red.Count} turns={turns}");
                red.Clear();
                turns = 0;
            }
        }

        // Every room begins with the arrow over the own player, and only over that one.
        IEnumerator ReportMarker()
        {
            string seen = "";
            while (true)
            {
                yield return null;
                if (!QuickRooms.Active || FindAnyObjectByType<QuickMarker>() is not { } marker || !marker || marker.Shown == 0) continue;
                string key = $"{(EndlessRun.Active ? EndlessRun.State.seed : RogueRun.State.seed)}/{(EndlessRun.Active ? EndlessRun.State.round : RogueRun.State.room)}/{(EndlessRun.Active ? 0 : RogueRun.State.stop)}";
                if (key == seen) continue;
                seen = key;
                yield return new WaitForSecondsRealtime(0.7f);
                Say($"client marker room={(EndlessRun.Active ? EndlessRun.State.round : RogueRun.State.room)} shown={(marker ? marker.Shown : 0)}");
                if (!gimmicks) Shoot("marker" + key.Replace('/', '-'));
            }
        }

        IEnumerator ReportEndless()
        {
            int runs = 0;
            string seen = "";
            bool debugged = false;
            NetworkClient.ReplaceHandler<DebugItemView>(view => Say("client debug bombs=" + view.values[0]));
            while (true)
            {
                yield return new WaitForSecondsRealtime(0.1f);
                if (!EndlessRun.Active || SceneManager.GetActiveScene().name != AdventureSession.SceneName) continue;
                var state = EndlessRun.State;
                string key = $"{state.seed}/{state.round}/{state.phase}";
                if (key == seen) continue;
                seen = key;
                yield return new WaitForSecondsRealtime(state.Phase == EndlessPhase.Clear || state.round == 0 ? 1f : 0.4f);
                // The room draws copies, so the pictures tell what they are.
                int foes = 0, exits = 0, wet = 0;
                var looks = new HashSet<Texture>();
                foreach (string foe in AdventureSession.Stage.foes)
                    if (StageFoe.Load(foe) is { } kind && kind && kind.prefab)
                        foreach (var picture in kind.prefab.GetComponentsInChildren<SpriteRenderer>(true)) if (picture.sprite) looks.Add(picture.sprite.texture);
                var door = Resources.Load<GameObject>("Portal/EndStagePortal").GetComponentInChildren<SpriteRenderer>(true).sprite;
                foreach (var sprite in FindObjectsByType<SpriteRenderer>())
                {
                    if (!sprite.enabled || !sprite.sprite) continue;
                    if (looks.Contains(sprite.sprite.texture)) foes++;
                    if (door && sprite.sprite.texture == door.texture) exits++;
                    if (sprite.sharedMaterial && sprite.sharedMaterial.shader.name.EndsWith("PlayerWaterSubmersion")) wet++;
                }
                if (state.Phase == EndlessPhase.Clear) Say($"client extra round={state.round} decor={Decor()} song={EndlessRun.Playing} clock={state.seconds:0}");
                Say($"client round={state.round} phase={state.Phase} stage={Hash(AdventureSession.Stage.ToJson())} hud={FindAnyObjectByType<EndlessHud>() != null} foes={foes} portal={exits > 0} swamp={QuickRooms.Swamp} wet={wet}");
                Shoot($"round{state.round + 1:00}-{state.Phase}");
                if (!debugged && state.Phase == EndlessPhase.Fight) { debugged = true; NetworkClient.Send(new DebugItemRequest { item = 0, step = 1 }); }
                if (state.Phase != EndlessPhase.Lost) continue;
                runs++;
                yield return new WaitForSecondsRealtime(3f);
                Say($"client result counted={EndlessRun.Counted} best={EndlessRun.Own.team} runs={EndlessRun.Own.runs} bonsaber={(global::SaveSystem.PersonalProfile.unlockedCharacters.Contains("BonsaberBomber"))}");
                Shoot("result" + runs);
                yield return new WaitForSecondsRealtime(1f);
                if (BombermanNetworkManager.IsRoomAdmin) NetworkClient.Send(new RogueChoice { again = runs == 1 });
            }
        }

        // What a client sees of somebody who falls and stands up again.
        IEnumerator ReportRise()
        {
            var down = new HashSet<NetworkPlayerState>();
            while (true)
            {
                yield return null;
                if (!RogueRun.Active) continue;
                foreach (var player in FindObjectsByType<NetworkPlayerState>())
                {
                    if (player.IsDeadForCamera) { if (down.Add(player)) Shoot("fall" + player.GetComponent<MovementController>().PlayerId); continue; }
                    if (!down.Contains(player)) continue;
                    yield return new WaitForSecondsRealtime(0.4f);
                    if (!player) continue;
                    var move = player.GetComponent<MovementController>();
                    bool drawn = Array.Exists(player.GetComponentsInChildren<SpriteRenderer>(), one => one.enabled && one.sprite);
                    Say($"client rise player={move.PlayerId} dead={move.isDead} life={player.GetComponent<CharacterHealth>().life} drawn={drawn}");
                    Shoot("rise" + move.PlayerId);
                    down.Remove(player);
                }
                down.RemoveWhere(player => !player);
            }
        }

        // Everybody sees the question, the owner answers it. Afterwards the room waits in the pause.
        IEnumerator ReportReturn()
        {
            while (!BombermanNetworkManager.RogueAsked.kept) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            Say($"client question room={BombermanNetworkManager.RogueAsked.room} owner={BombermanNetworkManager.IsRoomAdmin} kept={RogueSave.Load(true, BombermanNetworkManager.RogueAsked.endless).Length > 0}");
            Shoot("question");
            yield return new WaitForSecondsRealtime(4f); // A slower machine still loads the menu.
            if (BombermanNetworkManager.IsRoomAdmin) NetworkClient.Send(new RogueRunAnswer { goOn = true });
            while (!GamePauseController.IsPaused || !QuickRooms.Active) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            bool endless = EndlessRun.Active;
            Say($"client back room={(endless ? EndlessRun.State.round : RogueRun.State.room)} paused={GamePauseController.IsPaused} question={BombermanNetworkManager.RogueAsked.open}");
            Shoot("back");
            if (!endless)
            {
                // Each screen reads the collection by itself, and the pause of the room stays as it is.
                keys.Enqueue(PlayerAction.ActionR);
                yield return new WaitForSecondsRealtime(0.4f);
                bool opened = RogueHud.Reading;
                keys.Enqueue(PlayerAction.ActionB);
                yield return new WaitForSecondsRealtime(0.4f);
                bool closed = !RogueHud.Reading;
                keys.Enqueue(PlayerAction.ActionR);
                yield return new WaitForSecondsRealtime(0.4f);
                bool still = RogueHud.Reading && GamePauseController.IsPaused;
                Shoot("shelves");
                while (GamePauseController.IsPaused) yield return null;
                yield return new WaitForSecondsRealtime(0.3f);
                Say($"client shelves opened={opened} closed={closed} paused={still} after={RogueHud.Reading}");
            }
            while (endless ? EndlessRun.Active && EndlessRun.State.Phase != EndlessPhase.Lost : RogueRun.Active && RogueRun.State.Phase != RoguePhase.Lost) yield return null;
            yield return new WaitForSecondsRealtime(2f);
            Say($"client kept={RogueSave.Load(true, endless).Length > 0}");
        }

        IEnumerator ReportStar()
        {
            string told = "";
            while (true)
            {
                yield return new WaitForSecondsRealtime(0.1f);
                if (!RogueRun.Active || RogueRun.State.reroll < 0 || RogueRun.State.doors.Count == 0) continue;
                string now = $"client star room={RogueRun.State.room} cell={RogueRun.State.reroll} doors={string.Join("/", RogueRun.State.doors.ConvertAll(door => door.cell))}";
                if (now != told) Say(told = now);
            }
        }

        IEnumerator Report()
        {
            StartCoroutine(ReportRise());
            StartCoroutine(ReportReturn());
            StartCoroutine(ReportStar());
            int runs = 0;
            bool answered = false;
            while (true)
            {
                yield return new WaitForSecondsRealtime(0.1f);
                string scene = SceneManager.GetActiveScene().name;
                if (!RogueRun.Active)
                {
                    if (scene != last) Say("client scene=" + (last = scene) + " selection=" + (BomberSkinSelectMenu.Embedded != null));
                    continue;
                }
                var state = RogueRun.State;
                string key = $"{state.seed}/{state.room}/{state.stop}/{state.phase}/{state.prizes.Count}/{state.doors.Count}";
                if (key == last || scene != AdventureSession.SceneName) continue;
                last = key;
                yield return new WaitForSecondsRealtime(state.room == 0 && state.Phase == RoguePhase.Fight ? 1f : state.doors.Count > 0 ? RogueDirector.DoorsAfter + 0.6f : 0.5f); // The doors open late.
                int foes = 0, bars = 0;
                foreach (var sprite in FindObjectsByType<SpriteRenderer>())
                {
                    if (!sprite.enabled || !sprite.sprite) continue;
                    if (sprite.sprite.name == "RogueSheet_80") bars++;
                    if (sprite.sprite.name.StartsWith("RogueSheet_", StringComparison.Ordinal)) foes++;
                }
                if (state.stop != 0)
                {
                    Say($"client stop={state.Stop} world={RogueRun.World} prizes={state.prizes.Count} stage={Hash(AdventureSession.Stage.ToJson())} rogueSprites={foes} coins={string.Join("/", state.players.ConvertAll(build => build.Coins))}");
                    Shoot($"stop{RogueRun.World}-{state.Stop}-{state.prizes.Count}");
                    continue;
                }
                if (state.room == 0 && state.Phase == RoguePhase.Prize && state.prizes.Count > 0) Say($"client first room prizes={Offers(state)} doors={state.doors.Count}");
                Say($"client room={state.room} phase={state.Phase} hash={Hash(RogueRun.Capture())} stage={Hash(AdventureSession.Stage.ToJson())} hud={FindAnyObjectByType<RogueHud>() != null} rogueSprites={foes} barPieces={bars} levels={string.Join("/", state.players.ConvertAll(build => string.Join("+", build.bombs.ConvertAll(bomb => bomb.level))))}");
                Shoot($"room{state.room + 1:00}-{state.Phase}-{state.doors.Count}");
                if (state.Phase is not (RoguePhase.Lost or RoguePhase.Won) || answered && runs > 1) continue;
                runs++;
                answered = true;
                yield return new WaitForSecondsRealtime(3f);
                Say($"client result counted={RogueRun.Counted} opened={RogueRun.Opened.Count} wallet={RogueRun.Own.wallet} runs={RogueRun.Own.tally.runs}");
                Shoot("result" + runs);
                yield return new WaitForSecondsRealtime(1f);
                if (BombermanNetworkManager.IsRoomAdmin) NetworkClient.Send(new RogueChoice { again = runs == 1 });
            }
        }

        void Shoot(string name)
        {
            if (pictures.Length == 0) return;
            Directory.CreateDirectory(pictures);
            ScreenCapture.CaptureScreenshot(Path.Combine(pictures, name + ".png"));
        }

        static string Hash(string text)
        {
            uint value = 2166136261;
            foreach (byte part in Encoding.UTF8.GetBytes(text)) value = (value ^ part) * 16777619;
            return value.ToString("x8");
        }
    }
}
#endif
