#if UNITY_EDITOR || DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using StageAssets;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Assets.Scripts.Netcode
{
    // Opt-in Development probe, the same offline and with a dedicated server and its clients.
    // "-campaign-probe passage": everybody walks up through the opening of stage 3-2 and a bomb fires through it.
    // "-campaign-probe glove": the barrel of stage 3-4 falls on players who hold a bomb with the Power Glove.
    // "-campaign-probe custom" goes with "-arena-smoke 0:0": a stage of the editor with two passages that close in the end.
    // "-campaign-probe demo": the title screen alone starts the demonstration twice. Start ends the first, its time the second.
    public sealed class LocalCampaignProbe : MonoBehaviour
    {
        static readonly string kind = Read();
        internal static bool Enabled => kind != null;

        readonly Dictionary<MovementController, (Vector2 place, bool flat)> last = new();
        readonly Dictionary<MovementController, float> bombSince = new();
        readonly HashSet<Vector2Int> fire = new();
        string folder;
        int pictures;

        static string Read()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-campaign-probe");
            return Debug.isDebugBuild && index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        static void Say(string text) => Debug.Log("[CampaignProbe] " + (NetSync.IsOnline ? NetSync.ShouldSimulateLocally ? "server " : "client " : "offline ") + text);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (kind == null) return;
            var item = new GameObject("Campaign probe");
            DontDestroyOnLoad(item);
            var probe = item.AddComponent<LocalCampaignProbe>();
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-campaign-probe-pictures");
            if (index >= 0) System.IO.Directory.CreateDirectory(probe.folder = args[index + 1]);
            index = Array.IndexOf(args, "-load-test-mount-captures");
            if (index >= 0) probe.folder = args[index + 1];
        }

        IEnumerator Start()
        {
            if (kind != "demo") yield break;
            Application.runInBackground = true;
            TitleDemo.HurryUp(4f);
            string before = JsonUtility.ToJson(global::SaveSystem.Data);
            for (int round = 0; round < 2; round++)
            {
                while (!TitleDemo.Active) yield return null;
                while (!SceneManager.GetActiveScene().name.StartsWith("BattleMode_", StringComparison.Ordinal)) yield return null;
                float since = Time.unscaledTime;
                yield return new WaitForSecondsRealtime(12f);
                int coms = 0;
                foreach (var player in World3RoomProgressionController.GetPlayers()) if (player && player.TryGetComponent<BattleModeComController>(out _)) coms++;
                Say($"demo scene={SceneManager.GetActiveScene().name} coms={coms}");
                Picture("demo");
                yield return null;
                if (round == 0)
                {
                    var keys = UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys, new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.Enter));
                    yield return new WaitForSecondsRealtime(0.2f);
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys, new UnityEngine.InputSystem.LowLevel.KeyboardState());
                }
                while (SceneManager.GetActiveScene().name != "TitleScreen") yield return null;
                yield return new WaitForSecondsRealtime(1.5f);
                Say($"demo back after={Time.unscaledTime - since:0} active={TitleDemo.Active} copy={(global::SaveSystem.HasOnlineBattleSettings)} sameSave={(JsonUtility.ToJson(global::SaveSystem.Data) == before)} paused={GamePauseController.IsPaused}");
                Picture("title");
            }
            Say("completed");
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit(0);
        }

        static bool Mine(MovementController player) => !NetSync.IsOnline || player.TryGetComponent<Mirror.NetworkIdentity>(out var identity) && identity.isLocalPlayer;

        void Picture(string name)
        {
            if (folder == null || pictures++ >= 24) return;
            string file = System.IO.Path.Combine(folder, $"probe-{System.Diagnostics.Process.GetCurrentProcess().Id}-{pictures:00}-{name}.png");
            if (!Application.isBatchMode) { ScreenCapture.CaptureScreenshot(file); return; }
            // Batch clients never show their window: the camera draws the picture.
            var camera = Camera.main;
            if (!camera) return;
            var target = RenderTexture.GetTemporary(1024, 896, 24, RenderTextureFormat.ARGB32);
            var before = RenderTexture.active;
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            System.IO.File.WriteAllBytes(file, pixels.EncodeToPNG());
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            Destroy(pixels);
        }

        internal static void ChooseStage()
        {
            var stage = CustomStage.Blank("Passages");
            stage.density = 0;
            stage.gimmicks = CustomStage.Set(stage.gimmicks, CustomStage.Index(0, 0), StageGimmick.PassageAcross);
            stage.gimmicks = CustomStage.Set(stage.gimmicks, CustomStage.Index(12, 10), StageGimmick.PassageUpright);
            // Two trails on one row that never touch.
            foreach (int x in new[] { 3, 4, 5, 8, 9, 10 }) stage.gimmicks = CustomStage.Set(stage.gimmicks, CustomStage.Index(x, 4), StageGimmick.Powder);
            global::SaveSystem.UseCustomStage(stage.Normalize());
            global::SaveSystem.BattleConfigurationData.battleModeStageIndex = BattleArenaLayout.CustomStage;
            global::SaveSystem.BattleConfigurationData.battleVariant = 0;
            global::SaveSystem.SetBattleModeRoundTimerMode(BattleModeRules.RoundTimerMode.OneMinute);
            global::SaveSystem.SetBattleModeSuddenDeathSetting(BattleModeSuddenDeathSetting.On);
        }

        static readonly Vector3Int[] gates = { new(-1, 0, 0), new(13, 0, 0), new(12, -1, 0), new(12, 11, 0) };
        int shut = -1;
        bool fired, burnt;
        float burning;
        readonly SortedSet<int> lit = new();

        // Fire on one trail leaves the other alone, on every screen.
        void WatchPowder(GameManager game)
        {
            if (burnt) return;
            var powder = FindAnyObjectByType<BattleMode3PowderTrailController>(FindObjectsInactive.Include);
            if (!powder) return;
            var floor = game.groundTilemap;
            var places = new List<Vector2>();
            powder.CopyTrailWorldPositions(places);
            var fires = new HashSet<UnityEngine.Tilemaps.TileBase>(powder.ExplosionTiles());
            foreach (var place in places)
                if (floor.GetTile(floor.WorldToCell(place)) is { } tile && fires.Contains(tile)) lit.Add(powder.TrailAt(place));
            if (lit.Count > 0 && burning == 0f) { burning = Time.time; Picture("powder"); }
            if (burning > 0f && Time.time > burning + 1.5f) { burnt = true; Say($"powder trails={powder.TrailCount} lit={string.Join("/", lit)}"); }
            if (!NetSync.ShouldSimulateLocally || burning > 0f || places.Count == 0) return;
            var cell = floor.WorldToCell(places[0]);
            powder.OnExplosionHit(FindAnyObjectByType<BombController>(), places[0], cell, floor.GetTile(cell));
        }

        void WatchCustom()
        {
            var game = GameManager.Instance;
            if (!game || Time.timeSinceLevelLoad < 3f) return;
            int closed = 0;
            for (int i = 0; i < 4; i++)
                if (game.indestructibleTilemap.HasTile(BattleArenaLayout.Origin + new Vector3Int(gates[i].x, -gates[i].y, 0))) closed |= 1 << i;
            if (closed != shut) { Say("closed gates=" + closed); shut = closed; Picture("gates-" + closed); }
            WatchPowder(game);
            if (!NetSync.ShouldSimulateLocally) return;
            foreach (var player in World3RoomProgressionController.GetPlayers())
                if (player && player.PlayerId <= 2 && player.TryGetComponent<CharacterHealth>(out var health)) { health.life = 200; health.SetExternalInvulnerability(true); }
            if (fired || Time.timeSinceLevelLoad < 8f) return;
            foreach (var player in World3RoomProgressionController.GetPlayers())
                if (!fired && player && player.TryGetComponent<BombController>(out var bomber) && (bomber.explosionRadius = 6) > 0 && bomber.TryPlaceBombAtIgnoringInputLock(BattleArenaLayout.CellCenter(2, 0), out _, consumeBomb: false))
                {
                    fired = true;
                    Say("bomb");
                }
        }

        void LateUpdate()
        {
            bool custom = kind == "custom";
            if (!SceneManager.GetActiveScene().name.StartsWith(custom ? "BattleMode_" : "Stage_", StringComparison.Ordinal)) return;
            if (custom) WatchCustom();
            foreach (var player in World3RoomProgressionController.GetPlayers())
            {
                if (!player) continue;
                Vector2 place = player.transform.position;
                bool flat = player.TryGetComponent<StunReceiver>(out var stun) && stun.IsStunned || LooksFlat(player);
                if (last.TryGetValue(player, out var before))
                {
                    if (Vector2.Distance(place, before.place) > 5f) { Say($"player {player.PlayerId} mine={Mine(player)} jumped {before.place} -> {place}"); Picture("jump"); }
                    if (flat != before.flat) { Say($"player {player.PlayerId} mine={Mine(player)} flat={flat}"); if (flat) StartCoroutine(Later(player.PlayerId)); }
                }
                last[player] = (place, flat);
                if (Mine(player) && !(NetSync.IsOnline && NetSync.ShouldSimulateLocally)) Drive(player, place);
            }
            if (kind == "glove") return;
            foreach (var part in ComSceneObjects<BombExplosion>.Get())
                if (part && part.IsLive && Mathf.Abs(custom ? part.transform.position.y - 4f : part.transform.position.x - 5f) < 0.1f && fire.Add(Vector2Int.RoundToInt(part.transform.position)))
                {
                    Say($"fire at {(Vector2)part.transform.position}");
                    if (fire.Count is 1 or 6) Picture("fire");
                }
        }

        IEnumerator Later(int id)
        {
            for (int i = 0; i < 4; i++) { Picture("flat-" + id); yield return new WaitForSecondsRealtime(0.25f); }
        }

        static bool LooksFlat(MovementController player)
        {
            foreach (var part in player.GetComponentsInChildren<SpriteRenderer>())
                if (part.enabled && part.sprite && !part.forceRenderingOff && Mathf.Abs(part.transform.lossyScale.y) < 0.5f * Mathf.Abs(part.transform.lossyScale.x)) return true;
            return false;
        }

        // The real input of whoever plays here. Online only the own player has one.
        void Drive(MovementController player, Vector2 place)
        {
            int slot = NetSync.IsOnline ? 1 : player.PlayerId;
            var input = PlayerInputManager.Instance;
            if (!input) return;
            if (kind == "custom") { if (player.PlayerId <= 2) input.SetSyntheticHeld(slot, player.PlayerId == 1 ? PlayerAction.MoveLeft : PlayerAction.MoveUp, true); return; }
            if (kind == "passage") { input.SetSyntheticHeld(slot, PlayerAction.MoveUp, Mathf.Abs(place.x - 5f) < 0.5f && place.y < 20f && place.y > -20f); return; }
            bool near = false;
            foreach (var bomb in Bomb.ActiveBombs) near |= bomb && !bomb.HasExploded && Vector2.Distance(bomb.transform.position, place) < 0.3f;
            if (near && !bombSince.ContainsKey(player)) bombSince[player] = Time.unscaledTime;
            float age = bombSince.TryGetValue(player, out float since) ? Time.unscaledTime - since : 0f;
            input.SetSyntheticHeld(slot, PlayerAction.ActionA, age is > 0.3f and < 12f);
            // A short step with the bomb overhead: it must fly to the side, not down.
            input.SetSyntheticHeld(slot, PlayerAction.MoveRight, age is > 1.2f and < 1.25f);
        }

        // Only the authority prepares the scene.
        public static IEnumerator Run()
        {
            if (!NetSync.ShouldSimulateLocally) yield break;
            if (kind == "passage")
            {
                var wrap = FindAnyObjectByType<Stage32Room1VerticalWrap>();
                if (!wrap) throw new InvalidOperationException("No opening in this stage");
                LocalEnvironmentSmoke.PlacePlayers(World3RoomProgressionController.FindRoomBoundsContaining(new Vector2(5f, 2f)), new Vector3(4f, 2f));
                yield return new WaitForSecondsRealtime(9f);
                var bomber = FrameObjectCache<PlayerIdentity>.Any().GetComponent<BombController>();
                bomber.explosionRadius = 6;
                if (!bomber.TryPlaceBombAtIgnoringInputLock(new Vector2(5f, 4f), out _)) throw new InvalidOperationException("No bomb");
                yield return new WaitForSecondsRealtime(6f);
                Say("completed");
                yield break;
            }
            var barrel = FindAnyObjectByType<BarrelPillarTrap>();
            var room = World3RoomProgressionController.FindRoomBoundsContaining(barrel.transform.position) ?? World3RoomProgressionController.FindRoomBounds("Room 2");
            // Two cells side by side on the way of the barrel, without walls.
            var game = GameManager.Instance;
            Vector3? floor = null;
            for (int y = 3; y < 10 && floor == null; y++)
            for (int x = -1; x <= 0 && floor == null; x++)
            {
                Vector3 place = game.groundTilemap.GetCellCenterWorld(game.groundTilemap.WorldToCell(barrel.transform.position + new Vector3(x, -y)));
                bool open = true;
                for (int side = 0; side < 2; side++)
                {
                    var cell = game.groundTilemap.WorldToCell(place + Vector3.right * side);
                    open &= game.groundTilemap.HasTile(cell) && !game.indestructibleTilemap.HasTile(cell);
                }
                if (open) floor = place;
            }
            if (floor == null) throw new InvalidOperationException("No floor under the barrel");
            for (int side = 0; side < 2; side++) game.destructibleTilemap.SetTile(game.destructibleTilemap.WorldToCell(floor.Value + Vector3.right * side), null);
            LocalEnvironmentSmoke.PlacePlayers(room, floor);
            yield return new WaitForSecondsRealtime(1f);
            var bombs = new List<(MovementController player, Bomb bomb)>();
            foreach (var player in World3RoomProgressionController.GetPlayers())
            {
                player.GetComponent<AbilitySystem>().Enable(PowerGloveAbility.AbilityId);
                if (!player.GetComponent<BombController>().TryPlaceBombAtIgnoringInputLock(player.transform.position, out var bomb)) throw new InvalidOperationException("No bomb for the glove");
                bombs.Add((player, bomb.GetComponent<Bomb>()));
            }
            yield return new WaitForSecondsRealtime(2.5f);
            foreach (var (player, bomb) in bombs)
                Say($"before player={player.PlayerId} held={bomb.IsBeingHeldByPowerGlove} looks={player.FacingDirection} at={(Vector2)player.transform.position}");
            foreach (var pillar in barrel.GetComponentsInChildren<BarrelPillarTrapPillar>()) pillar.TryDestroyByExplosion(BombExplosion.ExplosionPart.Start);
            var thrown = new HashSet<Bomb>();
            for (float end = Time.realtimeSinceStartup + 8f; Time.realtimeSinceStartup < end;)
            {
                foreach (var (player, bomb) in bombs)
                    if (bomb && !bomb.IsBeingHeldByPowerGlove && thrown.Add(bomb))
                        Say($"thrown player={player.PlayerId} punched={bomb.IsBeingPunched} flat={player.GetComponent<StunReceiver>() is { IsStunned: true }} locked={player.InputLocked}");
                yield return null;
                foreach (var (player, bomb) in bombs)
                    if (bomb && thrown.Contains(bomb) && !bomb.IsBeingPunched && !bomb.HasExploded && player.TryGetComponent<StunReceiver>(out var stun) && stun.IsStunned && thrown.Add(null))
                        Say($"landed bomb={(Vector2)bomb.transform.position}");
            }
            foreach (var (player, _) in bombs)
                Say($"after player={player.PlayerId} flat={player.GetComponent<StunReceiver>() is { IsStunned: true }} locked={player.InputLocked} glove={player.GetComponent<PowerGloveAbility>().IsProtectingFromStun} bombs={player.GetComponent<BombController>().enabled}");
            Say("completed");
        }
    }
}
#endif
