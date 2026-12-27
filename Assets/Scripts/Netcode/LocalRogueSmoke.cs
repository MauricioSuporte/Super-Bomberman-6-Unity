#if UNITY_EDITOR || DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
            yield return NetSync.IsServer ? Decide() : Report();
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

        static bool Ready(int room) => RogueRun.Active && RogueRun.State.room == room && SceneManager.GetActiveScene().name == AdventureSession.SceneName &&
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
                float end = Time.realtimeSinceStartup + 25f;
                while (RogueRun.State.Phase == RoguePhase.Fight && Time.realtimeSinceStartup < end)
                {
                    foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All))
                        if (foe && foe.Health && !foe.Health.IsDead) { foe.Health.StopInvulnerability(); RogueCombat.Kill(foe.Health); }
                    yield return new WaitForSecondsRealtime(0.1f);
                }
                yield return Until(() => RogueRun.State.Phase == RoguePhase.Prize && RogueRun.State.prizes.Count > 0, 10f, "prize " + room);
                yield return new WaitForSecondsRealtime(1f);
                foreach (var build in new List<RoguePlayer>(RogueRun.State.players))
                {
                    var prizes = RogueRun.State.prizes;
                    if (prizes.Count > 0) RogueRun.Pick(build.id, prizes[build.id % prizes.Count], RogueDirector.Body(build.id));
                }
                yield return Until(() => RogueRun.State.doors.Count > 0, 5f, "doors " + room);
                yield return new WaitForSecondsRealtime(1.5f);
                if (room == rooms - 1) break;
                // One of them goes first, so the countdown for the other shows up.
                var door = RogueRun.State.doors[0];
                foreach (var build in RogueRun.State.players)
                {
                    if (RogueDirector.Body(build.id) is { } body && body)
                    {
                        var place = BattleArenaLayout.CellCenter(door.cell % CustomStage.Width, door.cell / CustomStage.Width);
                        if (body.TryGetComponent<NetworkTransformReliable>(out var sync)) sync.ServerTeleport(place, Quaternion.identity);
                        else body.transform.position = place;
                    }
                    if (room == 1) yield return new WaitForSecondsRealtime(0.8f);
                }
                RogueRun.State.players.ForEach(build => build.door = 0);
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

        // ----- Clients -----

        IEnumerator Report()
        {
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
                string key = $"{state.seed}/{state.room}/{state.phase}/{state.prizes.Count}/{state.doors.Count}";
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
