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
    sealed class LocalRogueSmoke : MonoBehaviour
    {
        string pictures, last = "";
        int rooms;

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
            smoke.pictures = folder >= 0 && folder + 1 < args.Length ? args[folder + 1] : "";
            DontDestroyOnLoad(smoke.gameObject);
        }

        static void Say(string text) => Debug.Log("[RogueSmoke] " + text);

        IEnumerator Start()
        {
            while (!NetSync.IsOnline) yield return null;
            bool endless = BombermanNetworkManager.RoomMode == OnlineRoomMode.Endless;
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

        IEnumerator Decide()
        {
            yield return Until(() => RogueRun.Active, 180f, "start");
            for (int room = 0; room < rooms; room++)
            {
                int now = room;
                yield return Until(() => Ready(now), 40f, "room " + room);
                yield return new WaitForSecondsRealtime(2f);
                Say($"server room={room} foes={RogueFoeBody.All.Count}");
                if (room == 1) { yield return LeaveAndGoOn(); yield return FallOnce(); }
                float end = Time.realtimeSinceStartup + 25f;
                while (RogueRun.State.Phase == RoguePhase.Fight && Time.realtimeSinceStartup < end)
                {
                    foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All))
                        if (foe && foe.Health && !foe.Health.IsDead) { foe.Health.StopInvulnerability(); RogueCombat.Kill(foe.Health); }
                    yield return new WaitForSecondsRealtime(0.1f);
                }
                yield return Until(() => RogueRun.State.Phase == RoguePhase.Prize && RogueRun.State.prizes.Count > 0, 10f, "prize " + room);
                yield return new WaitForSecondsRealtime(1f);
                // After a rival the deals follow its prize.
                for (int round = 0; round < 2 && RogueRun.State.doors.Count == 0 || round == 0; round++)
                {
                    if (round > 0) yield return new WaitForSecondsRealtime(1f);
                    foreach (var build in new List<RoguePlayer>(RogueRun.State.players))
                    {
                        var prizes = RogueRun.State.prizes;
                        if (prizes.Count > 0) RogueRun.Pick(build.id, prizes[build.id % prizes.Count], RogueDirector.Body(build.id));
                    }
                }
                yield return Until(() => RogueRun.State.doors.Count > 0, 5f, "doors " + room);
                yield return new WaitForSecondsRealtime(1.5f);
                if (room == rooms - 1) break;
                // One of them goes first, so the countdown for the other shows up.
                // Before the first rival to the shop, before the second one to the free item.
                var way = RogueRun.State.doors[0].stop == 0 ? RogueRun.State.doors[0] : RogueRun.State.doors.Find(offer => (offer.Stop == RogueStop.Shop) == (RogueRun.World != 2));
                bool stops = way.stop != 0;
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
            yield return Until(() => SceneManager.GetActiveScene().name == RogueRun.HubScene, 30f, "hub");
            yield return new WaitForSecondsRealtime(3f);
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
            yield return new WaitForSecondsRealtime(2f);
            GamePauseController.ForceUnpause();
            yield return new WaitForSecondsRealtime(1f);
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
            yield return Until(() => SceneManager.GetActiveScene().name == EndlessRun.HubScene, 30f, "hub");
            yield return new WaitForSecondsRealtime(3f);
            Say("server done");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(0);
        }

        // ----- Clients -----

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
                yield return new WaitForSecondsRealtime(state.Phase == EndlessPhase.Clear ? 1f : 0.4f);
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
            while (!BombermanNetworkManager.RogueAsked.open) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            Say($"client question room={BombermanNetworkManager.RogueAsked.room} owner={BombermanNetworkManager.IsRoomAdmin} kept={RogueSave.Load(true, BombermanNetworkManager.RogueAsked.endless).Length > 0}");
            Shoot("question");
            yield return new WaitForSecondsRealtime(0.5f);
            if (BombermanNetworkManager.IsRoomAdmin) NetworkClient.Send(new RogueRunAnswer { goOn = true });
            while (!GamePauseController.IsPaused || !QuickRooms.Active) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            bool endless = EndlessRun.Active;
            Say($"client back room={(endless ? EndlessRun.State.round : RogueRun.State.room)} paused={GamePauseController.IsPaused} question={BombermanNetworkManager.RogueAsked.open}");
            Shoot("back");
            while (endless ? EndlessRun.Active && EndlessRun.State.Phase != EndlessPhase.Lost : RogueRun.Active && RogueRun.State.Phase != RoguePhase.Lost) yield return null;
            yield return new WaitForSecondsRealtime(2f);
            Say($"client kept={RogueSave.Load(true, endless).Length > 0}");
        }

        IEnumerator Report()
        {
            StartCoroutine(ReportRise());
            StartCoroutine(ReportReturn());
            int runs = 0;
            bool answered = false;
            while (true)
            {
                yield return new WaitForSecondsRealtime(0.1f);
                string scene = SceneManager.GetActiveScene().name;
                if (!RogueRun.Active)
                {
                    if (scene != last) Say("client scene=" + (last = scene) + " selection=" + (BomberSkinSelectMenu.Embedded != null));
                    if (scene == RogueRun.HubScene && BomberSkinSelectMenu.Embedded != null && last != "chosen") { last = "chosen"; Say("client characters"); Shoot("characters"); }
                    continue;
                }
                var state = RogueRun.State;
                string key = $"{state.seed}/{state.room}/{state.stop}/{state.phase}/{state.prizes.Count}/{state.doors.Count}";
                if (key == last || scene != AdventureSession.SceneName) continue;
                last = key;
                yield return new WaitForSecondsRealtime(0.5f);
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
                Say($"client room={state.room} phase={state.Phase} hash={Hash(RogueRun.Capture())} stage={Hash(AdventureSession.Stage.ToJson())} hud={FindAnyObjectByType<RogueHud>() != null} rogueSprites={foes} barPieces={bars} build={JsonUtility.ToJson(state.players)}");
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
