#if SB6_PORTMASTER_FPS
using System;
using System.Globalization;
using System.IO;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class PortMasterSceneFps : MonoBehaviour
{
    readonly double[] frames = new double[8192];
    readonly MovementController[] players = new MovementController[6];
    readonly BattleModeComController[] bots = new BattleModeComController[6];
    int playerCount;
    bool Battle => playerCount == 6;
    internal static bool MeasureWithoutRefraction { get; private set; }
    [Flags]
    internal enum Effect { Rain = 1, Heat = 2, Ripple = 4, Sand = 8, Darkness = 16, Snow = 32, ShadowSpans = 64, ParticleMesh = 128 }
    internal static Effect ObservedEffects { get; set; }
    const double SampleSeconds = 2.25;
    const string Quick = "Stage_1-1,BattleMode_1";
    static readonly PlayerAction[] directions = {
        PlayerAction.MoveRight, PlayerAction.MoveDown, PlayerAction.MoveLeft, PlayerAction.MoveUp
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!MobileControlsAutoBootstrap.IsPortMaster) return;
        var go = new GameObject(nameof(PortMasterSceneFps));
        DontDestroyOnLoad(go);
        go.AddComponent<PortMasterSceneFps>();
    }

    bool Ready()
    {
        if (Time.timeScale <= 0 || BossIntroFlowBase.BossIntroRunning || PlayerInputManager.Instance == null)
            return false;
        if (StageIntroTransition.Instance != null && StageIntroTransition.Instance.IntroRunning)
            return false;
        for (int i = 0; i < playerCount; i++)
        {
            bool isBot = bots[i] != null && bots[i].isActiveAndEnabled;
            if (isBot != (Battle && i > 0)) return false;
            var player = players[i];
            // Springs, ropes and the world 3 hall can own movement after the intro.
            if (!player || !player.gameObject.activeInHierarchy || player.isDead)
                return false;
        }
        return true;
    }

    void BindPlayers()
    {
        Array.Clear(players, 0, players.Length);
        Array.Clear(bots, 0, bots.Length);
        foreach (var id in PlayerIdentity.ActivePlayers)
            if (id && id.playerId >= 1 && id.playerId <= playerCount && id.CompareTag("Player"))
            {
                players[id.playerId - 1] = id.GetComponent<MovementController>();
                bots[id.playerId - 1] = id.GetComponent<BattleModeComController>();
                if (!Battle && id.TryGetComponent<CharacterHealth>(out var health))
                    health.SetExternalInvulnerability(true);
            }
    }

    static System.Collections.Generic.IEnumerable<(int index, string scene)> Routes()
    {
        for (int index = 0; index < SceneManager.sceneCountInBuildSettings; index++)
        {
            string scene = Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(index));
            yield return (index, scene);
            if (scene == StageAssets.World3HallPortalSelectionController.SceneName)
            {
                yield return (index, "Stage_3-7");
                yield return (index, "Stage_3-8");
            }
        }
    }

    IEnumerator Start()
    {
        string root = Application.persistentDataPath;
        MeasureWithoutRefraction = File.Exists(Path.Combine(root, "fps-no-refraction.flag"));
        bool capture = File.Exists(Path.Combine(root, "fps-world3-images.flag"));
        string config = Path.Combine(root, "fps-scenes.txt");
        string selection = File.Exists(config) ? File.ReadAllText(config).Trim() : "quick";
        if (selection == "rooms" || selection.StartsWith("Stage_3-", StringComparison.Ordinal))
        {
            var video = SaveSystem.GetVideoSettings();
            if (video.displayMode != 2) SaveSystem.SetVideoPresentation(2, video.background);
        }
        if (selection == "quick") selection = Quick;
        string[] names = selection.Split(',');
        for (int i = 0; i < names.Length; i++) names[i] = names[i].Trim();
        string output = Path.Combine(root, (MeasureWithoutRefraction ? "fps-no-refraction-" : "fps-") + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".csv");
        File.WriteAllText(output, "scene,mode,status,setup_s,frames,seconds,fps,p95_ms,p99_ms,max_ms,over_budget,over_25ms,players,hard_com,pan,travel_px\n");
        yield return new WaitForSecondsRealtime(1);
        int tested = 0;
        foreach (var (index, scene) in Routes())
        {
            bool duel = scene == "Stage_3-7" || scene == "Stage_3-8";
            bool stage = scene.StartsWith("Stage_", StringComparison.Ordinal);
            bool battle = scene.StartsWith("BattleMode_", StringComparison.Ordinal);
            bool gameplay = stage || battle;
            bool multi = !duel && scene.StartsWith("Stage_3-", StringComparison.Ordinal);
            bool rooms = selection == "rooms" && (multi || duel);
            bool subset = multi && Array.Exists(names, n => n.StartsWith(scene + "#", StringComparison.Ordinal));
            if (!rooms && !subset && selection != "all" && !(selection == "gameplay" && gameplay) &&
                !(selection == "campaign" && stage) && !(selection == "battle" && battle) &&
                Array.IndexOf(names, scene) < 0) continue;

            playerCount = battle ? 6 : stage ? 4 : 0;
            if (gameplay)
            {
                if (!GameSession.Instance) new GameObject("GameSession").AddComponent<GameSession>();
                GameSession.Instance.EndBattleMatch();
                GameSession.Instance.ResetNormalGameLivesSession();
                GameSession.Instance.SetActivePlayerCount(playerCount);
                PlayerPersistentStats.ResetToDefaultsAll();
                if (battle)
                {
                    var modes = new BattleModePlayerControlMode[6];
                    modes[0] = BattleModePlayerControlMode.Man;
                    for (int i = 1; i < modes.Length; i++) modes[i] = BattleModePlayerControlMode.Com;
                    SaveSystem.SetBattleModePlayerControlModes(modes);
                    SaveSystem.SetBattleModeComputerLevel(BattleModeComputerLevel.Hard);
                }
                StageIntroTransition.SkipPreIntroWalkOnNextLoad();
            }
            Time.timeScale = 1;
            double load = Time.realtimeSinceStartupAsDouble;
            if (duel || SceneManager.GetActiveScene().buildIndex != index)
                yield return SceneManager.LoadSceneAsync(index);
            yield return new WaitForSecondsRealtime(gameplay ? .25f : 2f);
            if (multi)
            {
                var textures = new System.Collections.Generic.HashSet<Texture2D>();
                foreach (var map in FindObjectsByType<UnityEngine.Tilemaps.Tilemap>())
                {
                    var tiles = new UnityEngine.Tilemaps.TileBase[map.GetUsedTilesCount()];
                    map.GetUsedTilesNonAlloc(tiles);
                    foreach (var tile in tiles)
                        if (tile is UnityEngine.Tilemaps.Tile item && item.sprite) textures.Add(item.sprite.texture);
                }
                Debug.Log($"SB6 tiles {scene} textures={textures.Count}");
            }
            if (gameplay)
            {
                do
                {
                    BindPlayers();
                    if (Ready())
                    {
                        yield return new WaitForSecondsRealtime(.35f);
                        if (Ready()) break;
                    }
                    yield return new WaitForSecondsRealtime(0.25f);
                } while (Time.realtimeSinceStartupAsDouble - load < 25 && SceneManager.GetActiveScene().buildIndex == index);
            }

            bool arrived = true;
            StageAssets.World3HallStageSevenSequence sequence = null;
            if (duel)
            {
                var hall = FindAnyObjectByType<StageAssets.World3HallPortalSelectionController>();
                sequence = FindAnyObjectByType<StageAssets.World3HallStageSevenSequence>();
                arrived = hall && sequence && Ready() && hall.TryBenchmarkDuel(scene == "Stage_3-8");
                while (arrived && sequence && !sequence.DuelActive && Time.realtimeSinceStartupAsDouble - load < 65)
                    yield return null;
                yield return new WaitForSecondsRealtime(.35f);
                BindPlayers();
                arrived = arrived && sequence && sequence.DuelActive && Ready();
            }
            for (int room = 1; room <= (multi ? 3 : 1); room++)
            {
                string label = multi ? scene + "#" + room : scene;
                if (room > 1)
                {
                    load = Time.realtimeSinceStartupAsDouble;
                    StageAssets.World3RoomTwoTransition exit = null;
                    foreach (var door in FindObjectsByType<StageAssets.World3RoomTwoTransition>(FindObjectsInactive.Include))
                        if (door.CanBenchmark) { exit = door; break; }
                    if (exit && arrived)
                    {
                        yield return exit.BenchmarkTransition();
                        yield return new WaitForSecondsRealtime(.35f);
                        BindPlayers();
                        arrived = exit && exit.Arrived;
                    }
                    else arrived = false;
                }
                if (subset && Array.IndexOf(names, scene) < 0 && Array.IndexOf(names, label) < 0) continue;
                CameraFollowClamp2D follow = null;
                if (multi || scene.StartsWith("Stage_2-", StringComparison.Ordinal))
                    foreach (var candidate in FindObjectsByType<CameraFollowClamp2D>())
                        if (candidate.isActiveAndEnabled && candidate.GetComponent<Camera>().isActiveAndEnabled)
                        {
                            follow = candidate;
                            break;
                        }
                Vector3 origin = follow ? follow.transform.position : Vector3.zero;
                bool pan = follow && Vector2.Distance(origin, follow.PanTarget()) > .1f;
                if (pan) follow.BenchmarkPan = true;
                Debug.Log($"SB6 FPS {label} {Screen.width}x{Screen.height} displayMode={SaveSystem.GetVideoSettings().displayMode}");
                float travel = 0;
                ObservedEffects = 0;
                double start = Time.realtimeSinceStartupAsDouble;
                double previous = start;
                int count = 0, over = 0, slow = 0, step = -1;
                string status = "OK";
                while (previous - start < SampleSeconds && count < frames.Length)
                {
                    if (SceneManager.GetActiveScene().buildIndex != index || (gameplay && !Ready()))
                    {
                        status = "INVALID";
                        break;
                    }
                    int next = (int)((previous - start) / 0.75);
                    if (arrived && gameplay && scene != "Stage_World3Hall" && step != next)
                    {
                        var input = PlayerInputManager.Instance;
                        for (int id = 1; id <= (battle ? 1 : 4); id++)
                        {
                            input.ClearSyntheticPlayer(id);
                            input.SetSyntheticHeld(id, directions[(next + id - 1) % 4], true);
                            if (next == 1) input.TapSynthetic(id, PlayerAction.ActionA);
                        }
                        step = next;
                    }
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    double ms = (now - previous) * 1000;
                    previous = now;
                    if (follow) travel = Mathf.Max(travel, 16 * Vector2.Distance(origin, follow.transform.position));
                    frames[count++] = ms;
                    if (ms > 1000d / 60) over++;
                    if (ms > 25) slow++;
                }
                if (follow) follow.BenchmarkPan = false;
                if (!arrived || (duel && (!sequence || !sequence.DuelActive)) || (pan && travel < 1)) status = "INVALID";
                if (gameplay && PlayerInputManager.Instance) PlayerInputManager.Instance.ClearAllSyntheticInputs();
                double seconds = previous - start;
                double fps = seconds > 0 ? count / seconds : 0;
                if (seconds < SampleSeconds || SceneManager.GetActiveScene().buildIndex != index || (gameplay && !Ready()))
                    status = "INVALID";
                if (multi)
                {
                    var samples = new System.Text.StringBuilder();
                    for (int i = 0; i < count; i++)
                        samples.Append(i == 0 ? "" : ",").Append(frames[i].ToString("F2", CultureInfo.InvariantCulture));
                    Debug.Log($"SB6 times {label} {samples}");
                }
                Array.Sort(frames, 0, count);
                double Percentile(double q) => count == 0 ? 0 : frames[(int)Math.Ceiling(q * count) - 1];
                if (status == "OK" && (fps < 59.5 || Percentile(.99) > 20 || slow > 0)) status = "SLOW";
                int active = 0, hard = 0;
                for (int i = 0; i < playerCount; i++)
                {
                    if (players[i] && players[i].gameObject.activeInHierarchy && !players[i].isDead) active++;
                    if (bots[i] && bots[i].isActiveAndEnabled &&
                        SaveSystem.GetBattleModeComputerLevel() == BattleModeComputerLevel.Hard) hard++;
                }
                if (active != playerCount || hard != (battle ? 5 : 0)) status = "INVALID";
                string mode = battle ? "6P" : stage ? "4P" : "idle";
                File.AppendAllText(output, string.Format(CultureInfo.InvariantCulture,
                    "{0},{1},{2},{3:F3},{4},{5:F3},{6:F3},{7:F3},{8:F3},{9:F3},{10},{11},{12},{13},{14},{15:F1}\n",
                    label, mode, status, start - load, count, seconds, fps, Percentile(.95), Percentile(.99),
                    Percentile(1), over, slow, active, hard, pan ? 1 : 0, travel));
                Debug.Log($"SB6 effects {label} {ObservedEffects}");
                if (multi && capture)
                {
                    yield return new WaitForEndOfFrame();
                    var image = ScreenCapture.CaptureScreenshotAsTexture();
                    if (image)
                    {
                        File.WriteAllBytes(Path.Combine(root, label + ".png"), image.EncodeToPNG());
                        Destroy(image);
                    }
                }
                tested++;
            }
        }
        if (tested > 0) File.WriteAllText(output + ".done", tested.ToString(CultureInfo.InvariantCulture));
        Application.Quit();
    }
}
#endif
