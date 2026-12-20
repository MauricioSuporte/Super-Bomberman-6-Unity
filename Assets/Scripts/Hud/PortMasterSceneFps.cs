#if SB6_PORTMASTER_FPS
using System;
using System.Globalization;
using System.IO;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

[DefaultExecutionOrder(-500)]
public sealed class PortMasterSceneFps : MonoBehaviour
{
    readonly double[] frames = new double[8192];
    readonly MovementController[] players = new MovementController[6];
    readonly BattleModeComController[] bots = new BattleModeComController[6];
    int playerCount;
    bool Battle => playerCount == 6;
    internal static bool IntermediateDistortion { get; private set; }
    internal static bool MeasureWithoutRefraction { get; private set; }
    internal static bool RefractionCopy { get; private set; }
    [Flags]
    internal enum Effect { Rain = 1, Heat = 2, Ripple = 4, Sand = 8, Darkness = 16, Snow = 32, ShadowSpans = 64, ParticleMesh = 128 }
    internal static Effect ObservedEffects { get; set; }
    public static int LastBlastFrame = -1;
    bool placeBlastBomb;
    int wideBlastPlayers;
    static bool Stress;

    void Update()
    {
        // Coroutine continuations run after BombController.Update. Deliver the
        // one-frame edge before the next input read, for P1 only.
        if (wideBlastPlayers > 0 && PlayerInputManager.Instance)
            for (int id = 1; id <= wideBlastPlayers; id++)
                PlayerInputManager.Instance.TapSynthetic(id, PlayerAction.ActionA);
        wideBlastPlayers = 0;
        if (!placeBlastBomb) return;
        placeBlastBomb = false;
        if (PlayerInputManager.Instance)
            PlayerInputManager.Instance.TapSynthetic(1, PlayerAction.ActionA);
    }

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
                // Wide stress blasts would otherwise end Battle runs early.
                if ((!Battle || Stress) && id.TryGetComponent<CharacterHealth>(out var health))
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

    // Development builds only: average time of every script, physics, animation and
    // render marker while a scene is measured, to rank what the main thread spends.
    sealed class MarkerTrace
    {
        readonly System.Collections.Generic.List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle> handles = new();
        readonly System.Collections.Generic.List<(string name, string category, Unity.Profiling.ProfilerRecorder recorder)> recorders = new();
        double[] totals = Array.Empty<double>();
        long[] calls = Array.Empty<long>();
        int frames;

        // Development builds create the per-script markers (Class.Update() and so on)
        // only while the profiler runs; no capture is written anywhere.
        public MarkerTrace()
        {
            if (Debug.isDebugBuild && !UnityEngine.Profiling.Profiler.enabled)
                UnityEngine.Profiling.Profiler.enabled = true;
        }

        public void Begin()
        {
            Stop();
            handles.Clear();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
            // Scripts first: the render category alone has hundreds of markers.
            handles.Sort((a, b) =>
                (Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(a).Category == Unity.Profiling.ProfilerCategory.Scripts ? 0 : 1)
                .CompareTo(Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(b).Category == Unity.Profiling.ProfilerCategory.Scripts ? 0 : 1));
            foreach (var handle in handles)
            {
                var description = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(handle);
                var category = description.Category;
                if (category != Unity.Profiling.ProfilerCategory.Scripts && category != Unity.Profiling.ProfilerCategory.Physics &&
                    category != Unity.Profiling.ProfilerCategory.Animation && category != Unity.Profiling.ProfilerCategory.Render &&
                    category != Unity.Profiling.ProfilerCategory.Gui && category != Unity.Profiling.ProfilerCategory.Particles)
                    continue;
                if (description.UnitType != Unity.Profiling.ProfilerMarkerDataUnit.TimeNanoseconds) continue;
                var recorder = Unity.Profiling.ProfilerRecorder.StartNew(category, description.Name, 1,
                    Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame | Unity.Profiling.ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
                if (recorder.Valid) recorders.Add((description.Name, category.Name, recorder));
                else recorder.Dispose();
                if (recorders.Count >= 4000) break;
            }
            totals = new double[recorders.Count];
            calls = new long[recorders.Count];
            frames = 0;
        }

        public void FinishFrame()
        {
            for (int i = 0; i < recorders.Count; i++)
            {
                var recorder = recorders[i].recorder;
                if (recorder.Count == 0) continue;
                var sample = recorder.GetSample(0);
                totals[i] += sample.Value;
                calls[i] += sample.Count;
            }
            frames++;
        }

        public void Write(string path)
        {
            using var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false));
            writer.WriteLine(FormattableString.Invariant($"marker,category,ms_per_frame,calls_per_frame,frames={frames}"));
            for (int i = 0; i < recorders.Count; i++)
            {
                if (totals[i] <= 0 || frames == 0) continue;
                writer.WriteLine(FormattableString.Invariant(
                    $"{recorders[i].name.Replace(',', ';')},{recorders[i].category},{totals[i] / frames / 1e6:F4},{(double)calls[i] / frames:F2}"));
            }
            Stop();
        }

        void Stop()
        {
            foreach (var entry in recorders) entry.recorder.Dispose();
            recorders.Clear();
        }
    }

    // Release builds: the game's own GameplayPerformanceCapture phases (COM, pathfinding,
    // danger, player, bombs, HUD, animation) averaged over the measured frames.
    static void WriteGameplayPhases(string path, int firstFrame, int lastFrame)
    {
        int count = (int)GameplayPerformancePhase.Count;
        var totals = new double[count];
        var calls = new long[count];
        var worst = new double[count];
        var expensive = new System.Collections.Generic.Dictionary<string, (int n, double ms)>(StringComparer.Ordinal);
        int frames = 0;
        for (int number = Math.Max(firstFrame, lastFrame - GameplayPerformanceCapture.Capacity + 1); number <= lastFrame; number++)
        {
            var frame = GameplayPerformanceCapture.GetFrame(number);
            frames++;
            for (int i = 0; i < count; i++)
            {
                totals[i] += frame.Phases[i].Milliseconds;
                calls[i] += frame.Phases[i].Calls;
                worst[i] = Math.Max(worst[i], frame.Phases[i].MaximumMilliseconds);
            }
            foreach (var call in frame.ExpensiveCalls)
            {
                if (string.IsNullOrEmpty(call.Operation)) continue;
                expensive.TryGetValue(call.Operation, out var e);
                expensive[call.Operation] = (e.n + 1, e.ms + call.Milliseconds);
            }
        }
        using var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false));
        writer.WriteLine(FormattableString.Invariant($"phase,ms_per_frame,calls_per_frame,worst_ms,frames={frames}"));
        for (int i = 0; i < count; i++)
            writer.WriteLine(FormattableString.Invariant(
                $"{(GameplayPerformancePhase)i},{(frames > 0 ? totals[i] / frames : 0):F4},{(frames > 0 ? (double)calls[i] / frames : 0):F2},{worst[i]:F3}"));
        foreach (var pair in expensive)
            writer.WriteLine(FormattableString.Invariant($"expensive:{pair.Key.Replace(',', ';')},{pair.Value.ms / Math.Max(1, frames):F4},{pair.Value.n},"));
        foreach (var pair in GameplayPerformanceCapture.Sections)
            writer.WriteLine(FormattableString.Invariant(
                $"section:{pair.Key},{pair.Value.ticks * 1000d / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, frames):F4},{(double)pair.Value.calls / Math.Max(1, frames):F2},"));
    }

    sealed class TimingTrace
    {
        readonly FrameTiming[] latest = new FrameTiming[1];
        readonly FrameTiming[] samples = new FrameTiming[8192];
        readonly double[] cameraMs = new double[8192];
        readonly int[] cameras = new int[8192];
        // Release players expose these render counters without profiler markers.
        static readonly string[] counterNames = { "Batches Count", "Draw Calls Count", "SetPass Calls Count", "Vertices Count" };
        readonly Unity.Profiling.ProfilerRecorder[] counters = new Unity.Profiling.ProfilerRecorder[4];
        readonly long[,] counterValues = new long[8192, 4];
        // Wall-clock window, to match GPU utilisation sampled outside the game.
        long startUnixMs;
        int index;
        double cameraStart;
        ulong lastTimestamp;
        bool collecting;

        public void Begin()
        {
            index = 0;
            startUnixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            lastTimestamp = FrameTimingManager.GetLatestTimings(1, latest) > 0 ? latest[0].frameStartTimestamp : 0;
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
            for (int i = 0; i < counters.Length; i++)
                counters[i] = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, counterNames[i]);
            collecting = true;
        }

        public void Stop()
        {
            if (!collecting) return;
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            for (int i = 0; i < counters.Length; i++) counters[i].Dispose();
            collecting = false;
        }

        // Group what any camera drew in the last frame, to compare rooms.
        public static void WriteRenderers(string path)
        {
            var groups = new System.Collections.Generic.SortedDictionary<string, int>(StringComparer.Ordinal);
            var areas = new System.Collections.Generic.Dictionary<string, float>(StringComparer.Ordinal);
            int total = 0;
            float totalArea = 0f;
            Camera view = Camera.main;
            Rect viewRect = default;
            if (view != null && view.orthographic)
            {
                float h = view.orthographicSize, w = h * view.aspect;
                Vector3 c = view.transform.position;
                viewRect = new Rect(c.x - w, c.y - h, 2 * w, 2 * h);
            }
            foreach (var renderer in FindObjectsByType<Renderer>())
            {
                if (!renderer.enabled || !renderer.isVisible || !renderer.gameObject.activeInHierarchy) continue;
                total++;
                // Screen fraction the renderer shades: its bounds clipped to the
                // camera, or for a tilemap the visible cells that hold a tile.
                float area = 0f;
                if (viewRect.width > 0f)
                {
                    if (renderer is UnityEngine.Tilemaps.TilemapRenderer && renderer.TryGetComponent(out UnityEngine.Tilemaps.Tilemap map))
                    {
                        Vector3Int lo = map.WorldToCell(new Vector3(viewRect.xMin, viewRect.yMin));
                        Vector3Int hi = map.WorldToCell(new Vector3(viewRect.xMax, viewRect.yMax));
                        Vector3 cell = Vector3.Scale(map.cellSize, map.transform.lossyScale);
                        int used = 0;
                        for (int y = lo.y; y <= hi.y; y++)
                            for (int x = lo.x; x <= hi.x; x++)
                                if (map.HasTile(new Vector3Int(x, y, 0))) used++;
                        area = Mathf.Min(1f, used * Mathf.Abs(cell.x * cell.y) / (viewRect.width * viewRect.height));
                    }
                    else
                    {
                        Bounds b = renderer.bounds;
                        float ix = Mathf.Max(0f, Mathf.Min(b.max.x, viewRect.xMax) - Mathf.Max(b.min.x, viewRect.xMin));
                        float iy = Mathf.Max(0f, Mathf.Min(b.max.y, viewRect.yMax) - Mathf.Max(b.min.y, viewRect.yMin));
                        area = ix * iy / (viewRect.width * viewRect.height);
                    }
                }
                totalArea += area;
                var material = renderer.sharedMaterial;
                string texture = renderer is SpriteRenderer sprite && sprite.sprite ? sprite.sprite.texture.name : "";
                string key = string.Join("|", renderer.GetType().Name, renderer.sortingLayerName,
                    renderer.sortingOrder.ToString(CultureInfo.InvariantCulture),
                    material ? material.shader.name : "-", material ? material.name : "-", texture,
                    renderer.forceRenderingOff ? "off" : "on");
                key += "|" + renderer.name;
                groups.TryGetValue(key, out int n);
                groups[key] = n + 1;
                areas.TryGetValue(key, out float a);
                areas[key] = a + area;
            }
            using var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false));
            writer.WriteLine("count,type,layer,order,shader,material,texture,rendering,name,screens");
            writer.WriteLine(FormattableString.Invariant($"{total},TOTAL,,,,,,,,{totalArea:F3}"));
            foreach (var pair in groups)
                writer.WriteLine(pair.Value.ToString(CultureInfo.InvariantCulture) + "," + pair.Key.Replace(',', ';').Replace('|', ',') +
                    "," + areas[pair.Key].ToString("F3", CultureInfo.InvariantCulture));
        }

        void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            cameraStart = Time.realtimeSinceStartupAsDouble;
        }

        void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (index >= cameraMs.Length) return;
            cameraMs[index] += (Time.realtimeSinceStartupAsDouble - cameraStart) * 1000;
            cameras[index]++;
        }

        public void Capture()
        {
            cameras[index] = 0;
            cameraMs[index] = 0;
            FrameTimingManager.CaptureFrameTimings();
        }

        public void FinishFrame()
        {
            samples[index] = default;
            if (FrameTimingManager.GetLatestTimings(1, latest) > 0 && latest[0].frameStartTimestamp > lastTimestamp)
            {
                lastTimestamp = latest[0].frameStartTimestamp;
                samples[index] = latest[0];
            }
            for (int i = 0; i < counters.Length; i++)
                counterValues[index, i] = counters[i].Valid ? counters[i].LastValue : -1;
            index++;
        }

        public void Write(string path, double[] intervals)
        {
            Stop();
            File.WriteAllText(path + ".window", FormattableString.Invariant($"{startUnixMs},{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"));
            // Hardware timings arrive late. The row is the readout frame, not
            // the source frame. Keep timestamps and missing samples explicit.
            using var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false));
            writer.WriteLine("readout,interval_ms,cameras,camera_cpu_ms,source_timestamp,cpu_ms,main_ms,present_wait_ms,render_ms,gpu_ms,batches,draw_calls,setpass,vertices");
            for (int i = 0; i < index; i++)
            {
                FrameTiming f = samples[i];
                writer.Write(FormattableString.Invariant($"{i},{intervals[i]:F4},{cameras[i]},{cameraMs[i]:F4},"));
                if (f.frameStartTimestamp == 0)
                    writer.Write(",,,,,,");
                else
                {
                    writer.Write(FormattableString.Invariant($"{f.frameStartTimestamp},{f.cpuFrameTime:F4},{f.cpuMainThreadFrameTime:F4},{f.cpuMainThreadPresentWaitTime:F4},{f.cpuRenderThreadFrameTime:F4},"));
                    writer.Write(f.gpuFrameTime > 0 ? f.gpuFrameTime.ToString("F4", CultureInfo.InvariantCulture) + "," : ",");
                }
                writer.WriteLine(FormattableString.Invariant($"{counterValues[i, 0]},{counterValues[i, 1]},{counterValues[i, 2]},{counterValues[i, 3]}"));
            }
        }
    }

    TimingTrace trace;
    void OnDisable() => trace?.Stop();

    static void HideNamed(string[] names)
    {
        foreach (var renderer in FindObjectsByType<Renderer>())
            foreach (string name in names)
                if (name.Length > 0 && (renderer.name.StartsWith(name, StringComparison.Ordinal) ||
                    renderer.GetType().Name == name || (renderer is SpriteRenderer sr && sr.sprite && sr.sprite.texture.name.StartsWith(name, StringComparison.Ordinal))))
                    renderer.forceRenderingOff = true;
    }

    // Times every PlayerLoop subsystem with markers inserted between them.
    static class PhaseTimer
    {
        static readonly System.Collections.Generic.List<string> names = new();
        static double[] totals = Array.Empty<double>();
        static long last;
        static int frames;
        public static bool Collecting;
        // Per-frame breakdown of the slowest frames: phases, timed scripts and GC.
        static double[] frameTicks = Array.Empty<double>();
        static long frameStart;
        static int frameGc;
        static readonly System.Collections.Generic.List<string> spikes = new();

        public static void Install()
        {
            var root = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
            var top = root.subSystemList;
            for (int t = 0; t < top.Length; t++)
            {
                var subs = top[t].subSystemList;
                if (subs == null || subs.Length == 0) continue;
                var wrapped = new System.Collections.Generic.List<UnityEngine.LowLevel.PlayerLoopSystem>();
                foreach (var sub in subs)
                {
                    wrapped.Add(Marker(names.Count));
                    names.Add(top[t].type.Name + "." + sub.type.Name);
                    wrapped.Add(sub);
                }
                wrapped.Add(Marker(names.Count));
                names.Add(top[t].type.Name + ".<between>");
                top[t].subSystemList = wrapped.ToArray();
            }
            totals = new double[names.Count];
            frameTicks = new double[names.Count];
            root.subSystemList = top;
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(root);
        }

        static UnityEngine.LowLevel.PlayerLoopSystem Marker(int slot) => new()
        {
            type = typeof(PhaseTimer),
            updateDelegate = () =>
            {
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                // The interval since the previous marker belongs to the previous slot.
                if (Collecting && slot > 0 && last != 0) { totals[slot - 1] += now - last; frameTicks[slot - 1] += now - last; }
                else if (Collecting && slot == 0 && last != 0) { totals[totals.Length - 1] += now - last; frameTicks[totals.Length - 1] += now - last; }
                if (slot == 0 && Collecting)
                {
                    if (frameStart != 0) FinishFrame(now);
                    frames++;
                    frameStart = now;
                    frameGc = GC.CollectionCount(0);
                    Array.Clear(frameTicks, 0, frameTicks.Length);
                    frameScripts.Clear();
                }
                last = now;
            }
        };

        static void FinishFrame(long now)
        {
            double toMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            double total = (now - frameStart) * toMs;
            if (total < 25 || spikes.Count >= 40) return;
            var line = new System.Text.StringBuilder();
            line.Append(FormattableString.Invariant($"spike,frame={frames - 1},ms={total:F1},gc={GC.CollectionCount(0) - frameGc}"));
            for (int i = 0; i < names.Count; i++)
                if (frameTicks[i] * toMs >= 0.8)
                    line.Append(FormattableString.Invariant($",{names[i]}={frameTicks[i] * toMs:F1}"));
            foreach (var pair in frameScripts)
                if (pair.Value * toMs >= 0.3)
                    line.Append(FormattableString.Invariant($",script.{pair.Key}={pair.Value * toMs:F1}"));
            spikes.Add(line.ToString());
        }

        public static void Begin()
        {
            spikes.Clear();
            frameStart = 0;
            Array.Clear(totals, 0, totals.Length);
            scriptTicks.Clear();
            ObstacleProbeStats.Reset();
            frames = 0;
            last = 0;
            Collecting = true;
        }

        public static void Write(string path)
        {
            Collecting = false;
            double scale = 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, frames);
            using var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false));
            writer.WriteLine("phase,ms_per_frame,frames=" + frames);
            for (int i = 0; i < names.Count; i++)
                if (totals[i] * scale >= 0.02)
                    writer.WriteLine(names[i] + "," + (totals[i] * scale).ToString("F3", CultureInfo.InvariantCulture));
            foreach (var pair in scriptTicks)
                writer.WriteLine("script." + pair.Key + "," + (pair.Value * scale).ToString("F3", CultureInfo.InvariantCulture));
            writer.WriteLine(FormattableString.Invariant(
                $"probe,hits={ObstacleProbeStats.Hits},misses={ObstacleProbeStats.Misses},verify={ObstacleProbeStats.Verify},mismatches={ObstacleProbeStats.Mismatches},order={ObstacleProbeStats.OrderMismatches}"));
            foreach (string spike in spikes)
                writer.WriteLine(spike);
        }
    }

    // Experiment only: per-script time inside a timed sample (instrumented QA copies).
    static readonly System.Collections.Generic.Dictionary<string, long> scriptTicks = new();
    static readonly System.Collections.Generic.Dictionary<string, long> frameScripts = new();
    internal readonly struct ClockScope : IDisposable
    {
        readonly string name;
        readonly long start;
        internal ClockScope(string name) { this.name = name; start = ClockStart(); }
        public void Dispose() => ClockStop(name, start);
    }
    internal static ClockScope Scope(string name) => new(name);
    internal static long ClockStart() => PhaseTimer.Collecting ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
    internal static void ClockStop(string name, long start)
    {
        if (start == 0) return;
        long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
        scriptTicks.TryGetValue(name, out long total);
        scriptTicks[name] = total + elapsed;
        frameScripts.TryGetValue(name, out long frame);
        frameScripts[name] = frame + elapsed;
    }

    internal static bool HideDarknessMesh { get; private set; }
    internal static bool HideEdgeMarkers { get; private set; }
    internal static bool HideReveals { get; private set; }
    // A/B only: the heat and the water compute their waves per pixel again (pass 0).
    internal static bool LegacyDistortion { get; private set; }
    // Profiling: 20 s per room instead of 2.25 s.
    static bool LongSample;
    // Headroom: no vsync and no frame cap while measuring, so the FPS shows the
    // scene's real capacity instead of the panel's 60 Hz.
    static bool Uncapped;
    static readonly System.Collections.Generic.HashSet<string> seenUses = new();

    // Logs shaders, keyword sets and textures the first time a renderer using them is visible.
    static void LogFirstUses(string label, int frame)
    {
        foreach (var renderer in FindObjectsByType<Renderer>())
        {
            if (!renderer.isVisible) continue;
            var material = renderer.sharedMaterial;
            if (!material) continue;
            string variant = material.shader.name + "|" + string.Join(" ", material.shaderKeywords);
            if (seenUses.Add(variant)) Debug.Log($"SB6 first {label} frame={frame} variant={variant} by={renderer.name}");
            Texture texture = renderer is SpriteRenderer sprite && sprite.sprite ? sprite.sprite.texture : material.mainTexture;
            if (texture && seenUses.Add("tex|" + texture.name))
                Debug.Log($"SB6 first {label} frame={frame} texture={texture.name} {texture.width}x{texture.height} by={renderer.name}");
        }
    }
    internal static bool AnalyticDarkness { get; private set; }

    // A/B experiments for the 3-4 rooms. Not a game feature.
    static Material unifiedSprite;
    static string unifyShader;
    static int UnifySpriteMaterials()
    {
        if (!unifiedSprite)
        {
            var shader = Shader.Find(unifyShader);
            if (!shader) return -1;
            unifiedSprite = new Material(shader) { name = "SB6 unified sprite" };
        }
        int changed = 0;
        foreach (var renderer in FindObjectsByType<Renderer>())
        {
            if (!(renderer is SpriteRenderer) && !(renderer is TilemapRenderer)) continue;
            var material = renderer.sharedMaterial;
            if (!material || material == unifiedSprite) continue;
            string name = material.shader.name;
            if (name != "Sprites/Default" && name != "Universal Render Pipeline/2D/Sprite-Lit-Default" &&
                name != "Universal Render Pipeline/2D/Sprite-Unlit-Default") continue;
            renderer.sharedMaterial = unifiedSprite;
            changed++;
        }
        return changed;
    }

    IEnumerator Start()
    {
        string root = Application.persistentDataPath;
        MeasureWithoutRefraction = File.Exists(Path.Combine(root, "fps-no-refraction.flag"));
        IntermediateDistortion = File.Exists(Path.Combine(root, "fps-world3-intermediate.flag"));
        RefractionCopy = File.Exists(Path.Combine(root, "fps-refraction-copy.flag"));
        bool blasts = File.Exists(Path.Combine(root, "fps-world3-explosions.flag"));
        bool prefetch = File.Exists(Path.Combine(root, "fps-world3-prefetch.flag"));
        bool chunks = File.Exists(Path.Combine(root, "fps-chunks.flag"));
        // fps-timing.flag records the per-thread breakdown in every gameplay scene.
        bool timingEverywhere = File.Exists(Path.Combine(root, "fps-timing.flag"));
        if (timingEverywhere || File.Exists(Path.Combine(root, "fps-world3-timing.flag")))
        {
            trace = new TimingTrace();
            PhaseTimer.Install();
        }
        HideDarknessMesh = File.Exists(Path.Combine(root, "fps-hide-darkness-mesh.flag"));
        HideEdgeMarkers = File.Exists(Path.Combine(root, "fps-hide-markers.flag"));
        HideReveals = File.Exists(Path.Combine(root, "fps-hide-reveals.flag"));
        LongSample = File.Exists(Path.Combine(root, "fps-long.flag"));
        Uncapped = File.Exists(Path.Combine(root, "fps-uncapped.flag"));
        MarkerTrace markers = File.Exists(Path.Combine(root, "fps-scripts.flag")) ? new MarkerTrace() : null;
        bool gameplayPhases = File.Exists(Path.Combine(root, "fps-gameplay.flag"));
        // Stress by default: every player (campaign humans, the Battle human and COMs) has
        // Pierce Bomb + Full Fire and the humans plant every 3 s. fps-no-stress.flag measures
        // the plain walk of older reports.
        bool bigBlast = !File.Exists(Path.Combine(root, "fps-no-stress.flag"));
        Stress = bigBlast;
        LegacyDistortion = File.Exists(Path.Combine(root, "fps-legacy-distortion.flag"));
        AnalyticDarkness = File.Exists(Path.Combine(root, "fps-analytic-darkness.flag"));
        unifyShader = File.Exists(Path.Combine(root, "fps-unify-legacy.flag")) ? "Sprites/Default" :
            "Universal Render Pipeline/2D/Sprite-Unlit-Default";
        Debug.Log($"SB6 diagnostic timing={trace != null} uncapped={Uncapped} intermediate={IntermediateDistortion} chunks={chunks} prefetch={prefetch}");
        bool capture = File.Exists(Path.Combine(root, "fps-world3-images.flag"));
        // A screenshot after every scene sample, to check overlays such as edge markers.
        bool shotEveryScene = File.Exists(Path.Combine(root, "fps-shot.flag"));
        bool breakShot = File.Exists(Path.Combine(root, "fps-break-shot.flag"));
        // fps-real-flow.flag: campaign stages as a player starts them, one player and the
        // pre-intro walk, to check what the shortcut path could hide.
        bool realFlow = File.Exists(Path.Combine(root, "fps-real-flow.flag"));
        // fps-probe-verify.flag: every reused movement probe is asked to Box2D again and compared.
        ObstacleProbeStats.Verify = File.Exists(Path.Combine(root, "fps-probe-verify.flag"));
        // fps-no-probe-cache.flag: A/B without the per-step movement probe cache.
        typeof(MovementController).GetField("obstacleProbeCacheDisabled",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(null, File.Exists(Path.Combine(root, "fps-no-probe-cache.flag")));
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

            playerCount = battle ? 6 : stage ? (realFlow ? 1 : 4) : 0;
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
                if (!realFlow) StageIntroTransition.SkipPreIntroWalkOnNextLoad();
                // The world map and battle menu prefetch skin sheets while the player navigates.
                double menu = Time.realtimeSinceStartupAsDouble;
                PlayerBomberSkinController.PrefetchActivePlayers(battle);
                while (PlayerBomberSkinController.PendingSheetPrefetches > 0 &&
                       Time.realtimeSinceStartupAsDouble - menu < 8)
                    yield return null;
                Debug.Log($"[SceneLoad] harness menu prefetch scene={scene} s={Time.realtimeSinceStartupAsDouble - menu:F3}");
            }
            Time.timeScale = 1;
            double load = Time.realtimeSinceStartupAsDouble;
            if (duel || SceneManager.GetActiveScene().buildIndex != index)
            {
                // Same synchronous path as the menus and stage flow use in the game.
                SceneManager.LoadScene(index);
                yield return null;
            }
            yield return new WaitForSecondsRealtime(gameplay ? .25f : 2f);
            if (multi)
            {
                var textures = new System.Collections.Generic.HashSet<Texture2D>();
                foreach (var map in FindObjectsByType<UnityEngine.Tilemaps.Tilemap>())
                {
                    if ((chunks || prefetch) && map.TryGetComponent<TilemapRenderer>(out var tileRenderer))
                    {
                        if (chunks && map.name == "Destructibles")
                            tileRenderer.mode = TilemapRenderer.Mode.Chunk;
                        if (prefetch && tileRenderer.mode == TilemapRenderer.Mode.Chunk)
                        {
                            // Cover one extra screen of travel without changing camera or tile geometry.
                            var extra = Vector3.Max(tileRenderer.chunkCullingBounds, new Vector3(16, 14, 0));
                            tileRenderer.detectChunkCullingBounds = TilemapRenderer.DetectChunkCullingBounds.Manual;
                            tileRenderer.chunkCullingBounds = extra;
                            Debug.Log($"SB6 prefetch {scene} {map.name} {tileRenderer.chunkCullingBounds}");
                        }
                    }
                    var tiles = new UnityEngine.Tilemaps.TileBase[map.GetUsedTilesCount()];
                    map.GetUsedTilesNonAlloc(tiles);
                    foreach (var tile in tiles)
                        if (tile is UnityEngine.Tilemaps.Tile item && item.sprite) textures.Add(item.sprite.texture);
                }
                Debug.Log($"SB6 tiles {scene} textures={textures.Count}");
            }
            Debug.Log($"[SceneLoad] harness scene={scene} loaded_s={Time.realtimeSinceStartupAsDouble - load:F3}");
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
                bool unify = scene == "Stage_3-4" && (File.Exists(Path.Combine(root, "fps-unify-sprites.flag")) ||
                    File.Exists(Path.Combine(root, "fps-unify-legacy.flag")));
                if (scene == "Stage_3-4" && File.Exists(Path.Combine(root, "fps-hide-reveal.flag")))
                    foreach (var reveal in FindObjectsByType<BlackoutVisibleParts>()) reveal.enabled = false;
                if (unify) Debug.Log($"SB6 unify {label} {UnifySpriteMaterials()}");
                bool firstUses = File.Exists(Path.Combine(root, "fps-first-use.flag"));
                if (scene == "Stage_3-4" && StageBlackout.Instance && File.Exists(Path.Combine(root, "fps-no-darkness.flag")))
                    StageBlackout.Instance.SetBlackoutActive(false);
                TimingTrace timing = multi || duel || timingEverywhere ? trace : null;
                if (Uncapped)
                {
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = 1000;
                }
                timing?.Begin();
                markers?.Begin();
                int gameplayFirstFrame = Time.frameCount + 1;
                if (gameplayPhases) GameplayPerformanceCapture.Start();
                if (timing != null) PhaseTimer.Begin();
                double start = Time.realtimeSinceStartupAsDouble;
                double previous = start;
                int count = 0, over = 0, slow = 0, step = -1;
                string status = "OK";
                bool blastTest = blasts && label == "Stage_3-4#2";
                bool geyserTest = label == "Stage_3-3#3" && File.Exists(Path.Combine(root, "fps-world3-geyser.flag"));
                float highestY = float.NegativeInfinity;
                if (geyserTest && Ready())
                {
                    var body = players[0].Rigidbody;
                    var lower = new Vector2(37, -3);
                    body.linearVelocity = Vector2.zero;
                    body.position = lower;
                    players[0].transform.position = lower;
                    Physics2D.SyncTransforms();
                }
                bool captureBlast = blastTest && File.Exists(Path.Combine(root, "fps-blast-image.flag"));
                // Experiment only: a second bomb after the first blast tells warm-up from steady cost.
                bool secondBomb = blastTest && File.Exists(Path.Combine(root, "fps-second-bomb.flag"));
                bool wideBlast = bigBlast && gameplay && !blastTest && scene != "Stage_World3Hall";
                var alive = new int[frames.Length];
                int breakFrames = 0, breakWaves = 0;
                if (wideBlast)
                    for (int i = 0; i < playerCount; i++)
                        if (players[i] && players[i].TryGetComponent<AbilitySystem>(out var abilities))
                        {
                            abilities.Enable(PierceBombAbility.AbilityId);
                            abilities.Enable(FullFireAbility.AbilityId);
                        }
                double duration = blastTest ? (secondBomb ? 8 : 6) : LongSample ? 20 : wideBlast ? 6 : SampleSeconds;
                // Experiment only: fps-hide.txt lists renderer name prefixes (or type
                // names) to skip while measuring, one per line.
                string hidePath = Path.Combine(root, "fps-hide.txt");
                string[] hidden = File.Exists(hidePath) ? File.ReadAllLines(hidePath) : null;
                int litFrames = 0, litSlow = 0;
                double litMs = 0, worstLit = 0;
                while (previous - start < duration && count < frames.Length)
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
                            input.SetSyntheticHeld(id, geyserTest && id == 1
                                ? PlayerAction.MoveDown : directions[(next + id - 1) % 4], true);
                            if ((next == 1 || secondBomb && next == 5) && blastTest && id == 1) placeBlastBomb = true;
                            // First bomb at 0.75 s explodes at ~3 s, then one every 3 s.
                            else if (next % 4 == 1 && wideBlast) wideBlastPlayers = battle ? 1 : playerCount;
                            else if (next == 1 && !blastTest) input.TapSynthetic(id, PlayerAction.ActionA);
                        }
                        step = next;
                    }
                    if (unify && count % 30 == 29) UnifySpriteMaterials();
                    if (hidden != null && count % 30 == 0) HideNamed(hidden);
                    if (firstUses) LogFirstUses(label, count);
                    timing?.Capture();
                    yield return null;
                    timing?.FinishFrame();
                    markers?.FinishFrame();
                    double now = Time.realtimeSinceStartupAsDouble;
                    double ms = (now - previous) * 1000;
                    previous = now;
                    if (follow) travel = Mathf.Max(travel, 16 * Vector2.Distance(origin, follow.transform.position));
                    if (geyserTest && players[0]) highestY = Mathf.Max(highestY, players[0].Rigidbody.position.y);
                    if (blastTest && LastBlastFrame == Time.frameCount - 1)
                    {
                        litFrames++;
                        if (captureBlast && litFrames == 3)
                        {
                            // Screenshot readback stalls rendering. Never score this run.
                            status = "INVALID";
                            yield return new WaitForEndOfFrame();
                            var shot = ScreenCapture.CaptureScreenshotAsTexture();
                            File.WriteAllBytes(Path.Combine(root, label + ".blast.png"), shot.EncodeToPNG());
                            Destroy(shot);
                        }
                        litMs += ms;
                        worstLit = System.Math.Max(worstLit, ms);
                        if (ms > 25) litSlow++;
                    }
                    if (wideBlast && count < alive.Length)
                    {
                        int breaking = ComSceneObjects<Destructible>.Get().Length;
                        alive[count] = ComSceneObjects<BombExplosion>.Get().Length * 1000 + breaking;
                        // fps-break-shot.flag: one picture while blocks break, to check the animation.
                        if (breaking == 0) breakFrames = 0;
                        else if (breakShot && ++breakFrames == 6 && breakWaves < 3)
                        {
                            // One picture per wave: the first uses new instances, later ones reuse them.
                            breakWaves++;
                            yield return new WaitForEndOfFrame();
                            var shot = ScreenCapture.CaptureScreenshotAsTexture();
                            File.WriteAllBytes(Path.Combine(root, label + ".break" + breakWaves + ".png"), shot.EncodeToPNG());
                            Destroy(shot);
                        }
                    }
                    frames[count++] = ms;
                    if (ms > 1000d / 60) over++;
                    if (ms > 25) slow++;
                }
                if (geyserTest)
                {
                    if (highestY < 4 || !players[0]) status = "INVALID";
                    else Debug.Log($"SB6 geyser 37,-3 down peak={highestY} final={players[0].Rigidbody.position}");
                }
                if (blastTest)
                {
                    if (litFrames == 0) status = "INVALID";
                    File.WriteAllText(Path.Combine(root, label + ".blast"),
                        FormattableString.Invariant($"frames={litFrames} ms={litMs:F3} over25={litSlow} worst={worstLit:F3}"));
                }
                if (wideBlast)
                {
                    var series = new System.Text.StringBuilder();
                    for (int i = 0; i < count; i++)
                        series.Append(i == 0 ? "" : ",").Append(frames[i].ToString("F2", CultureInfo.InvariantCulture))
                            .Append(':').Append(alive[i] / 1000).Append(':').Append(alive[i] % 1000);
                    File.WriteAllText(Path.Combine(root, label + ".frames"), series.ToString());
                }
                timing?.Write(Path.Combine(root, label + ".timing"), frames);
                markers?.Write(Path.Combine(root, label + ".markers"));
                if (gameplayPhases)
                {
                    GameplayPerformanceCapture.Stop();
                    WriteGameplayPhases(Path.Combine(root, label + ".gameplay"), gameplayFirstFrame, Time.frameCount - 1);
                }
                if (timing != null)
                {
                    PhaseTimer.Write(Path.Combine(root, label + ".phases"));
                    TimingTrace.WriteRenderers(Path.Combine(root, label + ".renderers"));
                }
                if (follow) follow.BenchmarkPan = false;
                if (!arrived || (duel && (!sequence || !sequence.DuelActive)) || (pan && travel < 1)) status = "INVALID";
                if (gameplay && PlayerInputManager.Instance) PlayerInputManager.Instance.ClearAllSyntheticInputs();
                double seconds = previous - start;
                double fps = seconds > 0 ? count / seconds : 0;
                if (seconds < duration || SceneManager.GetActiveScene().buildIndex != index || (gameplay && !Ready()))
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
                if ((multi && capture) || shotEveryScene)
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
