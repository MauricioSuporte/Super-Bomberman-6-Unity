#if UNITY_EDITOR || DEBUG
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.Netcode
{
    // Development only: "-arena-smoke 22:0,24:1" goes through battle arenas with two COMs and writes what every peer sees.
    // Without a room it plays them offline. Tools/BattleArenas/smoke_arenas.py compares the reports.
    sealed class LocalArenaSmoke : MonoBehaviour
    {
        const float Seconds = 24f;

        (int stage, int variant)[] arenas;
        string pictures;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-arena-smoke");
            if (!Debug.isDebugBuild || index < 0) return;
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SB6_SAVE_DIRECTORY"))) throw new InvalidOperationException("-arena-smoke needs an isolated SB6_SAVE_DIRECTORY");
            var smoke = new GameObject("Arena Smoke").AddComponent<LocalArenaSmoke>();
            smoke.arenas = args[index + 1].Split(',').Select(item => item.Split(':')).Select(item => (int.Parse(item[0]), int.Parse(item[1]))).ToArray();
            int folder = Array.IndexOf(args, "-arena-smoke-pictures");
            smoke.pictures = folder >= 0 ? args[folder + 1] : "";
            DontDestroyOnLoad(smoke.gameObject);
        }

        static void Say(string text) => Debug.Log("[ArenaSmoke] " + text);

        IEnumerator Start()
        {
            bool offline = Array.IndexOf(Environment.GetCommandLineArgs(), "-arena-smoke-offline") >= 0;
            while (!offline && !NetSync.IsOnline) yield return null;
            Application.runInBackground = true;
            if (!NetSync.IsServer && !offline) { yield return Watch(); yield break; }
            if (offline) yield return new WaitForSecondsRealtime(2f);
            else while (BombermanNetworkManager.RoomPlayers.Length < 2 || NetworkServer.connections.Values.Any(peer => !peer.isReady)) yield return null;
            yield return new WaitForSecondsRealtime(1f);
            // Only for the choice: the clients stay with their own locked profile.
            UnlockProgress.EarnEverything(global::SaveSystem.Data);
            PlayerPersistentStats.ResetToDefaultsAll();
            var modes = global::SaveSystem.GetBattleModePlayerControlModes();
            for (int i = 0; i < modes.Length; i++) modes[i] = i < 2 ? offline && !LocalCampaignProbe.Enabled ? BattleModePlayerControlMode.Com : BattleModePlayerControlMode.Man : i < 4 ? BattleModePlayerControlMode.Com : BattleModePlayerControlMode.Off;
            global::SaveSystem.SetBattleModePlayerControlModes(modes);
            global::SaveSystem.SetBattleModeComputerLevel(BattleModeComputerLevel.Hard);
            foreach (var (stage, variant) in arenas)
            {
                var before = SceneManager.GetActiveScene();
                global::SaveSystem.SetBattleModeStageIndex(stage, variant);
                if (stage == BattleArenaLayout.CustomStage) LocalCampaignProbe.ChooseStage();
                if (!offline) global::SaveSystem.BeginOnlineArenaRound();
                GameSession.Instance?.SetActivePlayerIds(new[] { 1, 2, 3, 4 });
                if (offline) SceneManager.LoadScene("BattleMode_" + stage);
                else BombermanNetworkManager.ServerLaunchConfiguredBattle("BattleMode_" + stage);
                for (float end = Time.realtimeSinceStartup + 40f; before == SceneManager.GetActiveScene() || !Fighting(stage);)
                {
                    if (Time.realtimeSinceStartup > end) { Say($"FAILED timeout {stage}:{variant}"); Application.Quit(3); yield break; }
                    yield return null;
                }
                yield return Look(offline ? "offline" : "server", stage, variant, true);
                if (offline && stage == BuiltInArenas.Ice && variant == 0) yield return WalkAroundTheIgloo();
            }
            Say("done");
            Application.Quit(0);
        }

        static bool Fighting(int stage) => SceneManager.GetActiveScene().name == "BattleMode_" + stage && GameManager.Instance && !GameManager.Instance.IntroIsRunning &&
            Time.timeSinceLevelLoad > 2f && FindObjectsByType<MovementController>().Count(body => body.CompareTag("Player")) >= 2;

        IEnumerator Watch()
        {
            Scene seen = default;
            while (true)
            {
                yield return null;
                var scene = SceneManager.GetActiveScene();
                if (scene == seen || !scene.name.StartsWith("BattleMode_", StringComparison.Ordinal)) continue;
                int stage = int.Parse(scene.name.Substring(11));
                if (!Fighting(stage)) continue;
                seen = scene;
                yield return Look("client", stage, global::SaveSystem.BattleConfigurationData.battleVariant, false);
            }
        }

        IEnumerator Look(string who, int stage, int variant, bool decides)
        {
            var game = GameManager.Instance;
            var scene = SceneManager.GetActiveScene();
            Say($"{who} arena={stage}:{variant} walls={Tiles(game.indestructibleTilemap)} ground={Tiles(game.groundTilemap)} chosen={(global::SaveSystem.GetBattleModeStageIndex())}");
            string last = "", shown = "";
            // One picture without the bar on top, for Docs/discord.
            var covers = FindObjectsByType<Canvas>().Where(canvas => canvas.enabled).ToArray();
            foreach (var canvas in covers) canvas.enabled = false;
            Shoot(who, stage, variant, 0);
            yield return null;
            yield return null;
            foreach (var canvas in covers) if (canvas) canvas.enabled = true;
            for (int second = 0; second < Seconds; second++)
            {
                for (float end = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < end;)
                {
                    if (scene != SceneManager.GetActiveScene()) yield break;
                    // The arena must stay in play for the whole look.
                    if (decides) foreach (var body in FindObjectsByType<MovementController>())
                        if (body.CompareTag("Player") && body.TryGetComponent<CharacterHealth>(out var health) && health.life > 0) health.life = 200;
                    yield return null;
                }
                if (!BattleFoes.Current) { if (second is 6 or 14) Shoot(who, stage, variant, second); continue; }
                string places = string.Join(" ", BattleFoes.Current.Places().Select(place => $"{place.x:0.00}/{place.y:0.00}"));
                string names = BattleFoes.Current.Names();
                if (names != shown) Say($"{who} kinds={stage}:{variant} {shown = names}");
                if (places != last) Say($"{who} foes={stage}:{variant} time={NetworkTime.time:0.00} count={BattleFoes.Current.Places().Count()} at={places}");
                last = places;
                if (second is 1 or 6 or 14) Shoot(who, stage, variant, second);
            }
        }

        // A player on each side of the igloo of the original ice arena, which has its middle at (4, 4).
        IEnumerator WalkAroundTheIgloo()
        {
            var body = FindObjectsByType<MovementController>().First(item => item.CompareTag("Player") && !item.isDead);
            foreach (var mind in FindObjectsByType<BattleModeComController>()) mind.enabled = false;
            var cells = new[] { (3, 2), (2, 3), (4, 3), (3, 4), (4, 4), (2, 5), (4, 5), (3, 6) };
            for (int i = 0; i < cells.Length; i++)
            {
                for (int frame = 0; frame < 6; frame++)
                {
                    body.GetComponent<Rigidbody2D>().position = body.transform.position = BattleArenaLayout.CellCenter(cells[i].Item1, cells[i].Item2);
                    if (frame == 4) Shoot("igloo", cells[i].Item1, cells[i].Item2, i);
                    yield return null;
                }
            }
        }

        static string Tiles(UnityEngine.Tilemaps.Tilemap map)
        {
            uint value = 2166136261;
            for (int y = 4; y > -7; y--)
            for (int x = -7; x < 6; x++)
                foreach (byte part in Encoding.UTF8.GetBytes(map.GetTile(new Vector3Int(x, y, 0)) is { } tile && tile ? tile.name : "-")) value = (value ^ part) * 16777619;
            return value.ToString("x8");
        }

        void Shoot(string who, int stage, int variant, int second)
        {
            if (pictures.Length == 0) return;
            Directory.CreateDirectory(pictures);
            ScreenCapture.CaptureScreenshot(Path.Combine(pictures, $"{who}-{stage}-{variant}-{second}.png"));
        }
    }
}
#endif
