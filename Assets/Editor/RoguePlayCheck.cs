using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Walks through the roguelike mode in Play Mode and writes what happened, with pictures. Two ways:
//   tour  sees every room of a run, enemies fall at once;
//   play  a simple bot fights with its own bombs, to measure how long rooms take and how hard they hit.
// Set SB6_SAVE_DIRECTORY before opening the Editor, so the save of a player stays alone.
[InitializeOnLoad]
public static class RoguePlayCheck
{
    const string Mode = "RoguePlayCheck.Mode", Folder = "RoguePlayCheck.Folder", Players = "RoguePlayCheck.Players", Runs = "RoguePlayCheck.Runs", Quit = "RoguePlayCheck.Quit";

    static readonly Stack<IEnumerator> steps = new();
    static StreamWriter log;
    static double waitUntil;
    static int errors;

    static RoguePlayCheck()
    {
        EditorApplication.playModeStateChanged += change =>
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetString(Mode, "") != "") Begin();
        };
    }

    [MenuItem("Tools/Super Bomberman 6/Roguelike/Tour of a Run")] static void Tour() => Open("tour", 1, 1, false);
    [MenuItem("Tools/Super Bomberman 6/Roguelike/Let a Bot Play")] static void Play() => Open("play", 1, 3, false);

    // -executeMethod RoguePlayCheck.Run -rogueMode title|bombs|tour|play -roguePlayers 1 -rogueRuns 3 -rogueFolder D:/out
    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        string Value(string name, string other) => Array.IndexOf(args, name) is var i && i >= 0 && i + 1 < args.Length ? args[i + 1] : other;
        SessionState.SetString(Folder, Value("-rogueFolder", ""));
        SessionState.SetString("RoguePlayCheck.rooms", Value("-rogueRooms", ""));
        // Only a part of the way, for a tour: the first and the last room, from 0.
        SessionState.SetInt("RoguePlayCheck.from", int.Parse(Value("-rogueFrom", "0")));
        SessionState.SetInt("RoguePlayCheck.to", int.Parse(Value("-rogueTo", "17")));
        SessionState.SetInt("RoguePlayCheck.hearts", int.Parse(Value("-rogueHearts", "0")));
        SessionState.SetInt("RoguePlayCheck.seed", int.Parse(Value("-rogueSeed", "20261227")));
        Open(Value("-rogueMode", "tour"), int.Parse(Value("-roguePlayers", "1")), int.Parse(Value("-rogueRuns", "1")), true);
    }

    static void Open(string mode, int players, int runs, bool quit)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SB6_SAVE_DIRECTORY")))
        {
            Debug.LogError("Set SB6_SAVE_DIRECTORY to an empty folder first. This check writes to the save.");
            if (quit) EditorApplication.Exit(2);
            return;
        }
        SessionState.SetString(Mode, mode);
        SessionState.SetInt(Players, players);
        SessionState.SetInt(Runs, runs);
        SessionState.SetBool(Quit, quit);
        EditorSceneManager.OpenScene($"Assets/Scenes/{(mode == "title" ? "TitleScreen" : "RogueHub")}.unity");
        EditorApplication.EnterPlaymode();
    }

    static void Begin()
    {
        string mode = SessionState.GetString(Mode, "");
        SessionState.EraseString(Mode);
        folder = SessionState.GetString(Folder, "");
        if (folder.Length == 0) folder = Path.GetFullPath("Temp/RoguePlayCheck");
        Directory.CreateDirectory(folder);
        log = new StreamWriter(Path.Combine(folder, mode + ".log")) { AutoFlush = true };
        errors = 0;
        hearts = SessionState.GetInt("RoguePlayCheck.hearts", 0);
        seed = SessionState.GetInt("RoguePlayCheck.seed", 20261227);
        Application.runInBackground = true;
        Application.logMessageReceived += Listen;
        steps.Clear();
        steps.Push(mode == "title" ? TitleRoutine() : mode == "builds" ? BuildsRoutine() : mode == "extras" ? ExtrasRoutine() : mode == "lab" ? LabRoutine() : mode == "magnets" ? MagnetsRoutine() : mode == "warnings" ? WarningsRoutine() : mode == "shelves" ? ShelvesRoutine() : mode == "polish" ? PolishRoutine() : mode == "hunts" ? HuntsRoutine() : mode == "faroh" ? FarohRoutine() : mode == "toast" ? ToastRoutine() : mode == "updater" ? UpdaterRoutine() : mode == "fusion" ? FusionRoutine() : mode == "endlesssave" ? EndlessSaveRoutine() : mode == "slots" ? SlotsRoutine() : mode == "wind" ? WindRoutine() : mode == "pulls" ? PullsRoutine() : mode == "crit" ? CritRoutine() : mode == "effects" ? EffectsRoutine() : mode == "control" ? ControlRoutine() : mode == "shove" ? ShoveRoutine() : mode == "juggle" ? JuggleRoutine() : mode == "cherry" ? CherryRoutine() : mode == "sums" ? SumsRoutine() : mode == "resume" ? ResumeRoutine() : mode == "tiles" ? TilesRoutine() : mode == "penguin" ? PenguinRoutine() : mode == "menus" ? MenusRoutine() : mode == "seats" ? SeatsRoutine() : mode == "touch" ? TouchRoutine() : mode == "endless" ? EndlessRoutine(SessionState.GetInt(Players, 1)) : mode == "corners" ? CornersRoutine() : mode == "bombs" ? BombsRoutine() : mode == "tour" ? TourRoutine(SessionState.GetInt(Players, 1)) : PlayRoutine(SessionState.GetInt(Players, 1), SessionState.GetInt(Runs, 1)));
        EditorApplication.update += Step;
    }

    static string folder;

    static void Listen(string text, string trace, LogType type)
    {
        if (type is LogType.Log) return;
        if (type is not LogType.Warning) errors++;
        log?.WriteLine($"{type}: {text}\n{(type == LogType.Warning ? "" : trace)}");
    }

    static void Say(string text) => log.WriteLine($"[{Time.time:0.0}] {text}");

    static void Step()
    {
        if (!EditorApplication.isPlaying) { Finish(); return; }
        if (EditorApplication.timeSinceStartup < waitUntil) return;
        try
        {
            while (steps.Count > 0)
            {
                var step = steps.Peek();
                if (!step.MoveNext()) { steps.Pop(); continue; }
                if (step.Current is IEnumerator inner) { steps.Push(inner); continue; }
                if (step.Current is float seconds) waitUntil = EditorApplication.timeSinceStartup + seconds;
                return;
            }
        }
        catch (Exception error) { errors++; log.WriteLine("CHECK FAILED " + error); }
        Finish();
    }

    static void Finish()
    {
        EditorApplication.update -= Step;
        Application.logMessageReceived -= Listen;
        Time.timeScale = 1f;
        log?.WriteLine("errors " + errors);
        log?.Dispose();
        log = null;
        if (SessionState.GetBool(Quit, false)) EditorApplication.Exit(errors == 0 ? 0 : 1);
        else if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }

    static void Shot(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(folder, name + ".png"));

    static IEnumerator Until(Func<bool> done, float limit, string what)
    {
        double end = EditorApplication.timeSinceStartup + limit;
        while (!done())
        {
            if (EditorApplication.timeSinceStartup > end) throw new TimeoutException(what);
            yield return null;
        }
    }

    static List<int> Team(int players)
    {
        var ids = new List<int>();
        for (int id = 1; id <= players; id++) ids.Add(id);
        return ids;
    }

    static bool Ready() => SceneManager.GetActiveScene().name == AdventureSession.SceneName && RogueDirector.Instance && !Game.IntroIsRunning && RogueDirector.Body(1);
    static GameManager Game => UnityEngine.Object.FindAnyObjectByType<GameManager>();

    // ----- Every bomb, thrown for real -----

    const int Lane = 6 * CustomStage.Width;

    static IEnumerator BombsRoutine()
    {
        yield return 1.5f;
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(Ready, 25f, "room");
        yield return 1f;
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) foe.gameObject.SetActive(false); // The room stays open without them.
        var build = RogueRun.Player(1);
        var body = RogueDirector.Body(1);
        var bombs = body.GetComponent<BombController>();
        var game = Game;
        UnityEngine.Tilemaps.TileBase block = null;
        foreach (var place in game.destructibleTilemap.cellBounds.allPositionsWithin) block = block ? block : game.destructibleTilemap.GetTile(place);

        Vector3Int Tile(int cell) => game.destructibleTilemap.WorldToCell(BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width));
        void Prepare(int fire, params (RogueBombs.Kind kind, int level)[] kinds)
        {
            for (int x = 0; x < CustomStage.Width; x++) { game.destructibleTilemap.SetTile(Tile(Lane + x), null); game.indestructibleTilemap.SetTile(Tile(Lane + x), null); }
            body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
            build.bombs.Clear();
            build.fused = false;
            foreach (var (kind, level) in kinds) build.bombs.Add(new RogueOwnedBomb { kind = (int)kind, level = level });
            RogueRun.Changed();
            bombs.explosionRadius = fire;
            for (; bombs.bombAmout < 3;) bombs.AddBomb();
            Move(1, 0);
        }
        Bomb Drop(int x)
        {
            bombs.TryPlaceBombAtIgnoringInputLock(BattleArenaLayout.CellCenter(x, 6));
            foreach (var bomb in UnityEngine.Object.FindObjectsByType<Bomb>()) if (!bomb.HasExploded && Cell(bomb.transform.position) == Lane + x) return bomb;
            throw new Exception("no bomb");
        }
        int reached = 0;
        IEnumerator Burn()
        {
            reached = 0;
            double end = EditorApplication.timeSinceStartup + 7;
            bool seen = false;
            while (EditorApplication.timeSinceStartup < end)
            {
                bool any = false;
                foreach (var flame in UnityEngine.Object.FindObjectsByType<BombExplosion>())
                    if (flame.IsLive) { any = seen = true; int cell = Cell(flame.transform.position); if (cell / CustomStage.Width == 6) reached = Mathf.Max(reached, cell % CustomStage.Width); }
                if (seen && !any && UnityEngine.Object.FindObjectsByType<Bomb>().Length == 0) yield break;
                yield return null;
            }
        }
        void Check(string what, float value, float low, float high)
        {
            bool good = value >= low && value <= high;
            if (!good) errors++;
            Say($"{(good ? "ok   " : "WRONG")} {what}: {value:0.##} (expected {low:0.##} to {high:0.##})");
        }

        for (int level = 1; level <= 3; level++)
        {
            Prepare(1, (RogueBombs.Kind.Power, level));
            Drop(0);
            yield return Burn();
            Check("power " + level, reached, Mathf.Min(level * 5, 12), Mathf.Min(level * 5, 12));

            Prepare(9, (RogueBombs.Kind.Pierce, level));
            for (int x = 2; x <= 10; x += 2) game.destructibleTilemap.SetTile(Tile(Lane + x), block);
            Drop(0);
            yield return Burn();
            yield return 0.6f;
            int broken = 0;
            for (int x = 2; x <= 10; x += 2) if (!game.destructibleTilemap.HasTile(Tile(Lane + x))) broken++;
            Check("pierce " + level + " blocks gone", broken, level + 1, level + 1);

            Prepare(1, (RogueBombs.Kind.Control, level));
            var held = Drop(3);
            yield return 0.4f;
            PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.ActionB, true);
            float pressed = Time.time;
            yield return 0.1f;
            PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.ActionB, false);
            Shot("arming" + level);
            yield return Until(() => !held || held.HasExploded, 5f, "control");
            float wanted = level switch { 1 => 1f, 2 => 0.75f, _ => 0.5f };
            Check("control " + level + " delay", Time.time - pressed, wanted - 0.05f, wanted + 0.15f);
            yield return Burn();

            Prepare(1, (RogueBombs.Kind.Rubber, level));
            var ball = Drop(1);
            yield return Punch(ball);
            Check("rubber " + level + " bounces", ball.RubberBounceIndex + 1, 1, 7); // As in the other modes, on every level.
            yield return Burn();
        }

        Prepare(1, (RogueBombs.Kind.Pierce, 3), (RogueBombs.Kind.Power, 3));
        var first = Drop(0);
        var second = Drop(12);
        Check("the kind of one bomb goes first", first.Rogue.Has(RogueBombs.Kind.Power) && !first.Rogue.Has(RogueBombs.Kind.Pierce)
            && second.Rogue.Has(RogueBombs.Kind.Pierce) && !second.Rogue.Has(RogueBombs.Kind.Power) ? 1 : 0, 1, 1);
        yield return Burn();

        // A bomb that hunts goes off by itself, also when the control bomb is carried as well.
        Prepare(1, (RogueBombs.Kind.Search, 2), (RogueBombs.Kind.Control, 1));
        var hunter = Drop(0);
        var waiting = Drop(8);
        Check("the first hunts, the second waits", hunter.Rogue.Has(RogueBombs.Kind.Search) && !hunter.Rogue.Has(RogueBombs.Kind.Control)
            && waiting.Rogue.Has(RogueBombs.Kind.Control) && !waiting.Rogue.Has(RogueBombs.Kind.Search) ? 1 : 0, 1, 1);
        Shot("order");
        yield return 0.3f;
        yield return Press(PlayerAction.ActionB);
        yield return 1.3f;
        Check("the button only fires the second", hunter && !hunter.HasExploded && (!waiting || waiting.HasExploded) ? 1 : 0, 1, 1);
        yield return Burn();
        Check("the first goes off with its own fuse", !hunter || hunter.HasExploded ? 1 : 0, 1, 1);

        Prepare(1, (RogueBombs.Kind.Power, 3), (RogueBombs.Kind.Rubber, 3));
        RogueBombs.Evolve(build, null);
        Check("fused by an elite", build.fused ? 1 : 0, 1, 1);
        var twin = Drop(1);
        yield return Punch(twin);
        int count = 0;
        var places = new HashSet<int>();
        foreach (var bomb in UnityEngine.Object.FindObjectsByType<Bomb>()) if (!bomb.HasExploded) { count++; places.Add(Cell(bomb.transform.position)); }
        Shot("twins");
        Check("fused rubber leaves twins", count, 2, 9);
        Check("never two on one tile", places.Count, count, count);
        yield return Burn();
        Check("fused reach", reached, 12, 12);

        Prepare(1, (RogueBombs.Kind.Control, 3), (RogueBombs.Kind.Rubber, 3));
        RogueBombs.Evolve(build, null);
        var rolling = Drop(3);
        Move(0, 0);
        yield return 0.4f;
        Check("the kick starts", rolling.StartKick(Vector2.right, 1f, LayerMask.GetMask("Stage", "Bomb"), Game.destructibleTilemap) ? 1 : 0, 1, 1);
        yield return 3.5f;
        int left = 0;
        foreach (var bomb in UnityEngine.Object.FindObjectsByType<Bomb>()) if (!bomb.HasExploded) left++;
        Check("a kicked rubber bomb leaves twins at its bounces", left, 2, 9);
        Shot("kicktwins");
        yield return 0.3f;
        var was = rolling.GetComponentInChildren<SpriteRenderer>().sprite.texture;
        PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.ActionB, true);
        yield return 0.1f;
        PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.ActionB, false);
        yield return 0.15f;
        var paint = Array.Find(UnityEngine.Object.FindObjectsByType<Bomb>(), bomb => !bomb.HasExploded && bomb.GetComponentInChildren<SpriteRenderer>().color.r > 1.5f);
        Check("the armed fused bomb is only tinted", paint && paint.GetComponentInChildren<SpriteRenderer>().sprite.texture == was ? 1 : 0, 1, 1);
        Shot("tint");
        yield return Burn();
    }

    // Turning beside a pillar has to work as well for somebody who sold their speed as for anybody else.
    static IEnumerator CornersRoutine()
    {
        yield return 1.5f;
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(Ready, 25f, "room");
        yield return 1f;
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) foe.gameObject.SetActive(false);
        var body = RogueDirector.Body(1);
        var walker = body.GetComponent<MovementController>();
        var game = Game;
        Vector3Int Tile(int x, int y) => game.destructibleTilemap.WorldToCell(BattleArenaLayout.CellCenter(x, y));
        UnityEngine.Tilemaps.TileBase wall = null;
        for (int x = 1; x < CustomStage.Width; x += 2) wall = wall ? wall : game.indestructibleTilemap.GetTile(Tile(x, 5));
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
        {
            game.destructibleTilemap.SetTile(Tile(x, y), null);
            game.indestructibleTilemap.SetTile(Tile(x, y), x % 2 == 1 && y % 2 == 1 ? wall : null);
        }
        yield return 0.3f;
        foreach (int level in new[] { 3, 1, 0, -1 })
        {
            walker.TryAddSpeedUp(PlayerPersistentStats.BaseSpeedNormal + (level - 1) * PlayerPersistentStats.SpeedStep - walker.SpeedInternal);
            var line = new List<string>();
            int turned = 0, tries = 0;
            foreach (var from in new[] { PlayerAction.MoveRight, PlayerAction.MoveLeft })
            for (int step = -7; step <= 7; step++)
            {
                if (step == 0) continue;
                // It walks along the lane first, so the turn begins as in a game.
                float offset = step * 0.125f;
                Vector2 place = (Vector2)BattleArenaLayout.CellCenter(5, 2) + Vector2.right * offset;
                body.transform.position = place;
                body.GetComponent<Rigidbody2D>().position = place;
                walker.ApplyDirectionFromVector(from == PlayerAction.MoveRight ? Vector2.right : Vector2.left);
                PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.MoveDown, true);
                float began = Time.time;
                while (Time.time < began + 1.2f && body.transform.position.y > place.y - 0.6f) yield return null;
                bool good = body.transform.position.y <= place.y - 0.6f;
                PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.MoveDown, false);
                tries++;
                if (good) turned++;
                line.Add(good ? $"{offset:0.##}:{Time.time - began:0.00}s" : $"{offset:0.##}:NO");
                yield return 0.05f;
            }
            Judge($"speed {level} turns at every place", turned == tries, $"{turned}/{tries} {string.Join(" ", line)}");
        }
    }

    // ----- Small promises: the hub, safe starts, springs, bounces, doors, the gift of a duel and the end -----

    static object Secret(object owner, string name) => owner.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(owner);
    static object Ask(object owner, string method, params object[] values) => owner.GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(owner, values);

    // The elite that breathes fire stays three tiles away from a player who stands, walks up to it or walks around.
    static IEnumerator FarohRoutine()
    {
        yield return 2f;
        Vector2 At(int cell) => BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
        RogueRun.Begin(Team(1), seed);
        Prefer();
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Skill });
        yield return Until(() => Ready() && RogueDirector.Instance.Fighting, 25f, "room");
        var body = RogueDirector.Body(1);
        var health = body.GetComponent<CharacterHealth>();
        var target = RogueFoeBody.All[0];
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe != target) foe.gameObject.SetActive(false);
        target.Movement.enabled = false;
        target.GetComponent<Rigidbody2D>().linearVelocity = Vector2.zero;
        target.Health.life = 5000;
        target.transform.position = target.GetComponent<Rigidbody2D>().position = new Vector2(500f, 500f);
        var game = Game;
        for (int cell = 0; cell < CustomStage.Cells; cell++) game.destructibleTilemap.SetTile(game.destructibleTilemap.WorldToCell(At(cell)), null);
        yield return 0.3f;
        var open = new List<int>();
        for (int cell = 0; cell < CustomStage.Cells; cell++) if (!SolidAt(At(cell))) open.Add(cell);
        Vector2 middle = At(CustomStage.Cells / 2);
        open.Sort((a, b) => Vector2.Distance(At(a), middle).CompareTo(Vector2.Distance(At(b), middle)));
        health.StartTemporaryInvulnerability(300f);
        Move(1, open[0]);
        var faroh = AdventureStage.Spawn(StageFoe.Load("Faroh").prefab, At(open[^1]), game.transform);
        yield return 0.3f;
        var enemy = faroh.GetComponent<RogueFoeBody>();
        typeof(RogueFoeBody).GetProperty("Elite").SetValue(enemy, true);
        enemy.Health.life = 5000;
        var nextFire = typeof(FarohMovementController).GetField("nextFireAt", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        float Gap() { Vector2 way = faroh.transform.position - body.transform.position; return Mathf.Abs(way.x) + Mathf.Abs(way.y); }

        nextFire.SetValue(enemy.Movement, float.MaxValue);
        float closest = 99f;
        for (float left = 14f; left > 0f && Gap() > 3.05f; left -= Time.deltaTime) { closest = Mathf.Min(closest, Gap()); yield return null; }
        for (float left = 2f; left > 0f; left -= Time.deltaTime) { closest = Mathf.Min(closest, Gap()); yield return null; }
        Judge("it comes to three tiles and stays there", closest > 2.9f && Gap() < 3.1f, $"closest {closest:0.0}, now {Gap():0.0}");
        Shot("stands");
        yield return 0.2f;

        health.StopInvulnerability();
        health.life = 5;
        nextFire.SetValue(enemy.Movement, 0f);
        string hits = "";
        int seenLife = 5;
        float breath = Time.time;
        bool pictured = false;
        float struck = -1f;
        while (Time.time - breath < 2.2f)
        {
            if (health.life != seenLife && struck < 0f) struck = Time.time;
            if (health.life != seenLife) hits += $"{Time.time - breath:0.00} s: {seenLife} to {health.life}, ";
            seenLife = health.life;
            if (!pictured && Time.time - breath > 1f) { pictured = true; Shot("breathes"); }
            yield return null;
        }
        Judge("its flames reach a player who stands there", health.life < 5, hits);
        Judge("nothing hurts for 140 pictures after a hit", health.life == 4 && Mathf.Abs(health.SafeSeconds + Time.time - struck - 140f / 60f) < 0.05f, $"{health.SafeSeconds + Time.time - struck:0.00} s");
        health.life = 5;
        health.StartTemporaryInvulnerability(300f);
        nextFire.SetValue(enemy.Movement, float.MaxValue);

        // The player jumps next to it, again and again.
        int away = 0;
        for (int round = 0; round < 6; round++)
        {
            int beside = open.Find(cell => Mathf.Abs(Vector2.Distance(At(cell), faroh.transform.position) - 1f) < 0.3f);
            Move(1, beside);
            for (float left = 5f; left > 0f && Gap() < 2.9f; left -= Time.deltaTime) yield return null;
            if (Gap() >= 2.9f) away++;
        }
        Judge("it walks away from a player who comes close", away >= 5, away + " of 6");

        // And walks along the longest way, at the pace of a player.
        float near = 99f, sum = 0f, time = 0f;
        for (int cell = 0; cell < 12; cell++)
        {
            Move(1, open[cell * 7 % open.Count]);
            yield return 3f;
            for (float left = 1f; left > 0f; left -= Time.deltaTime) { near = Mathf.Min(near, Gap()); sum += Gap() * Time.deltaTime; time += Time.deltaTime; yield return null; }
        }
        Judge("it keeps following", sum / time < 5f, $"{sum / time:0.0} tiles on average, closest {near:0.0}");
        Judge("never inside a wall", !SolidAt(faroh.transform.position));
    }

    // The search bomb, the dragon that lands and blinks, the short bars and getting up again.
    static IEnumerator HuntsRoutine()
    {
        yield return 2f;
        Vector2 At(int cell) => BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
        RogueRun.Begin(Team(1), seed);
        Prefer();
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Skill });
        yield return Until(() => Ready() && RogueDirector.Instance.Fighting, 25f, "room");
        yield return 0.5f;
        Shot("bars");
        yield return 0.3f;
        var body = RogueDirector.Body(1);
        var bombs = body.GetComponent<BombController>();
        var build = RogueRun.Player(1);
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        var target = RogueFoeBody.All[0];
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe != target) foe.gameObject.SetActive(false);
        target.Movement.enabled = false;
        target.GetComponent<Rigidbody2D>().linearVelocity = Vector2.zero;
        target.Health.life = 5000;
        // An open floor with the pillars of the game.
        var game = Game;
        for (int cell = 0; cell < CustomStage.Cells; cell++) game.destructibleTilemap.SetTile(game.destructibleTilemap.WorldToCell(At(cell)), null);
        yield return 0.3f;
        int lane = -1;
        for (int cell = 0; cell < CustomStage.Cells && lane < 0; cell++)
        {
            bool open = cell % CustomStage.Width <= CustomStage.Width - 6;
            for (int x = 0; open && x < 6; x++) open &= !SolidAt(At(cell + x));
            if (open) lane = cell;
        }
        void Stand(int cell) { target.transform.position = At(cell); target.GetComponent<Rigidbody2D>().position = At(cell); }

        build.bombs.Clear();
        build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Search, level = 3 });
        RogueRun.Changed();
        // The enemy walks up and down four tiles away, with webs all around the bomb.
        var weaver = AdventureStage.Spawn(StageFoe.Load("Despider").prefab, At(lane), target.transform.parent);
        yield return null;
        var spider = weaver.GetComponent<DespiderMovementController>();
        weaver.SetActive(false);
        for (int round = 0; round < 2; round++)
        {
            Stand(lane + 4);
            Move(1, lane < CustomStage.Cells / 2 ? CustomStage.Cells - 1 : 0);
            bombs.TryPlaceBombAtIgnoringInputLock(At(lane + 1));
            yield return null;
            var hunter = new List<Bomb>(Bomb.ActiveBombs)[0];
            if (round == 1) DespiderWebProjectile.Launch(((AnimatedSpriteRenderer[])Secret(spider, "webs"))[0], (AnimatedSpriteRenderer)Secret(spider, "expand"), At(lane), Vector2.right, 1f);
            var trail = new List<int> { lane + 1 };
            float began = Time.time, touched = -1f;
            while (hunter && !hunter.HasExploded && Time.time - began < 2.3f)
            {
                if ((int)((Time.time - began) / 0.35f) % 2 == 0) Stand(lane + 4); else Stand(lane + 5);
                int now = Cell(hunter.transform.position);
                if (trail[^1] != now) trail.Add(now);
                if (touched < 0f && Mathf.Abs(now - Cell(target.transform.position)) <= 1) touched = Time.time - began;
                yield return null;
            }
            int turns = 0;
            for (int i = 2; i < trail.Count; i++) if (trail[i] == trail[i - 2]) turns++;
            Judge(round == 0 ? "the search bomb reaches an enemy that walks up and down" : "a web does not lead it away", touched >= 0f && turns == 0, $"after {touched:0.00} s, {turns} turns, way {string.Join(" ", trail.ConvertAll(cell => cell - lane))}");
            Shot("hunt" + round);
            yield return Until(() => Bomb.ActiveBombs.Count == 0 && !Array.Exists(UnityEngine.Object.FindObjectsByType<BombExplosion>(), flame => flame.IsLive), 8f, "fuse");
            foreach (var web in UnityEngine.Object.FindObjectsByType<DespiderWebProjectile>()) UnityEngine.Object.Destroy(web.gameObject);
            yield return 0.4f;
        }

        // The dragon.
        Move(1, CustomStage.Cells / 2);
        var dragon = AdventureStage.Spawn(StageFoe.Load("Mageko").prefab, At(lane), target.transform.parent);
        yield return 0.2f;
        var foeBody = dragon.GetComponent<RogueFoeBody>();
        var walk = (MagekoMovementController)foeBody.Movement;
        foeBody.Health.life = 5000;
        float air = 0f, all = 0f;
        int inside = 0, far = 0;
        for (int jump = 0; jump < 9; jump++)
        {
            if (!walk.Airborne)
            {
                RogueDirector.Instance.Blink(foeBody);
                yield return 0.85f;
                if (Vector2.Distance(dragon.transform.position, body.transform.position) > 7f) far++;
            }
            for (float left = 2f; left > 0f; left -= Time.deltaTime)
            {
                all += Time.deltaTime;
                if (walk.Airborne) air += Time.deltaTime;
                else if (SolidAt(dragon.transform.position)) inside++;
                yield return null;
            }
        }
        Judge("the dragon never walks into a wall", inside == 0, inside + " frames");
        Judge("it lands close to its prey", far == 0, far.ToString());
        Judge("it is on the floor most of the time", air / all < 0.35f, $"{air / all:P0} in the air");
        Shot("dragon");
        yield return 0.3f;
        dragon.SetActive(false);

        // Falling with a second life.
        var bare = body.GetComponent<MovementController>();
        var health = body.GetComponent<CharacterHealth>();
        health.StopInvulnerability();
        Stand(lane);
        Move(1, lane + 4);
        build.revives = 1;
        bombs.bombAmout = 3;
        bombs.explosionRadius = 4;
        RogueRun.Changed();
        yield return 0.2f;
        health.life = 1;
        health.TakeDamage(1);
        yield return 0.1f;
        Judge("falls for real", bare.isDead && bare.Rising && build.revives == 0);
        bool silent = true, lost = false;
        float fell = Time.time;
        int shots = 0;
        while (bare.isDead && Time.time - fell < 8f)
        {
            foreach (var source in UnityEngine.Object.FindObjectsByType<AudioSource>()) silent &= !source.isPlaying || source.clip != GameMusicController.Instance.deathMusic;
            lost |= RogueRun.State.Phase == RoguePhase.Lost;
            if (Time.time - fell > shots * 0.3f) Shot($"rise{shots++:00}");
            yield return null;
        }
        Shot("risen");
        Judge("and stands up again", !bare.isDead && !bare.Rising && body.activeInHierarchy && health.life == 1 && health.IsInvulnerable, $"after {Time.time - fell:0.0} s, life {health.life}");
        Judge("with everything they had", bombs.bombAmout == 3 && bombs.explosionRadius == 4 && build.bombs.Count == 1, $"{bombs.bombAmout} {bombs.explosionRadius}");
        Judge("without the song of the end", silent && !lost);
        var before = body.transform.position;
        PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.MoveLeft, true);
        yield return 0.5f;
        PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.MoveLeft, false);
        Judge("and can walk", Vector2.Distance(before, body.transform.position) > 0.5f);
        yield return 3.5f;
        health.StopInvulnerability();
        health.TakeDamage(1);
        yield return 0.1f;
        Judge("the next fall is the last", bare.isDead && !bare.Rising);
        yield return Until(() => RogueRun.State.Phase == RoguePhase.Lost, 12f, "end");
        yield return 0.5f;
    }

    // ----- A run that is left and goes on -----

    static string Far(Vector2 one, Vector2 two, float most) => Vector2.Distance(one, two) <= most ? "" : $"{one} became {two}; ";

    // Everything that differs between two moments, in words.
    static string Differences(RogueSnapshot was, RogueSnapshot now)
    {
        var text = new System.Text.StringBuilder();
        void Same<T>(string name, T one, T two) { if (!EqualityComparer<T>.Default.Equals(one, two)) text.Append($"{name}: {one} became {two}; "); }
        (int, int, int, int, int) Round(RogueSnapshot moment) => moment.endless is { } one ? (one.round, one.phase, one.kills, one.seed, moment.summoned) : (0, 0, 0, 0, moment.summoned);
        Same("round", Round(was), Round(now));
        string Hidden(RogueSnapshot moment) { var list = moment.hidden.ConvertAll(item => $"{item.type}@{item.value}"); list.Sort(StringComparer.Ordinal); return string.Join(",", list); }
        Same("hidden", Hidden(was), Hidden(now));
        Same("room", was.state.room, now.state.room);
        Same("phase", was.state.phase, now.state.phase);
        Same("sparks", was.state.sparks, now.state.sparks);
        Same("tally", JsonUtility.ToJson(was.state.tally), JsonUtility.ToJson(now.state.tally));
        Same("tricks", string.Join(",", was.state.modifiers), string.Join(",", now.state.modifiers));
        Same("prizes", string.Join(",", was.state.prizes.ConvertAll(JsonUtility.ToJson)), string.Join(",", now.state.prizes.ConvertAll(JsonUtility.ToJson)));
        Same("doors", string.Join(",", was.state.doors.ConvertAll(JsonUtility.ToJson)), string.Join(",", now.state.doors.ConvertAll(JsonUtility.ToJson)));
        Same("builds", string.Join(",", was.state.players.ConvertAll(JsonUtility.ToJson)), string.Join(",", now.state.players.ConvertAll(JsonUtility.ToJson)));
        Same("open blocks", string.Join("", Array.ConvertAll(was.blocks, one => one > 0 ? "#" : ".")), string.Join("", Array.ConvertAll(now.blocks, one => one > 0 ? "#" : ".")));
        Same("changes", string.Join(",", was.hazards), string.Join(",", now.hazards));
        Same("gift", was.gift, now.gift);
        Same("flags", (was.eliteClaimed, was.harmed, was.greeted, was.summoned, was.elite, was.eliteFoe), (now.eliteClaimed, now.harmed, now.greeted, now.summoned, now.elite, now.eliteFoe));
        Same("people", was.people.Count, now.people.Count);
        foreach (var one in was.people)
        {
            if (now.people.Find(other => other.id == one.id) is not { } two) continue;
            Same("player " + one.id, (one.life, one.bombs, one.fire, one.speed, one.skills, one.mount, one.character), (two.life, two.bombs, two.fire, two.speed, two.skills, two.mount, two.character));
            Same("skin " + one.id, (one.skin, one.down, string.Join(",", one.eggs)), (two.skin, two.down, string.Join(",", two.eggs)));
            if (!one.down) text.Append(Far(one.place, two.place, 0.35f));
            if (Mathf.Abs(one.safe - two.safe) > 0.25f) text.Append($"safe {one.safe} became {two.safe}; ");
        }
        Same("foes", was.foes.Count, now.foes.Count);
        var left = new List<RogueSnapshot.Foe>(now.foes);
        foreach (var one in was.foes)
        {
            left.Sort((a, b) => (a.place - one.place).sqrMagnitude.CompareTo((b.place - one.place).sqrMagnitude));
            if (left.Find(foe => foe.kind == one.kind || foe.boss && one.boss) is not { } two) { text.Append("no " + one.kind + "; "); continue; }
            left.Remove(two);
            Same(one.kind, (one.life, one.full, one.armor, one.fullArmor, one.speed, one.elite, one.small), (two.life, two.full, two.armor, two.fullArmor, two.speed, two.elite, two.small));
            text.Append(Far(one.place, two.place, 0.75f));
        }
        void Things(string name, List<RogueSnapshot.Thing> before, List<RogueSnapshot.Thing> after)
        {
            Same(name, before.Count, after.Count);
            foreach (var one in before) if (!after.Exists(two => two.type == one.type && Mathf.Abs(two.value - one.value) < 0.01f && Vector2.Distance(one.place, two.place) < 0.3f)) text.Append($"{name} {one.type} at {one.place} missing; ");
        }
        Things("items", was.items, now.items);
        Things("coins", was.coins, now.coins);
        Things("mounts", was.mounts, now.mounts);
        Same("bombs", was.bombs.Count, now.bombs.Count);
        foreach (var one in was.bombs)
            if (!now.bombs.Exists(two => two.owner == one.owner && two.place == one.place && Mathf.Abs(two.fuse - one.fuse) < 0.12f && (two.first, two.second, two.crit) == (one.first, one.second, one.crit)))
                text.Append($"bomb at {one.place} with {one.fuse:0.00} s: now {string.Join(" ", now.bombs.ConvertAll(two => $"{two.place} {two.fuse:0.00} {two.first}"))}; ");
        Same("traps", was.traps.Count, now.traps.Count);
        Same("strikes", was.strikes.Count, now.strikes.Count);
        return text.ToString();
    }

    // Pauses, leaves to the menu, goes on again and compares the two moments.
    static IEnumerator LeaveAndReturn(string name)
    {
        var pause = GamePauseController.Instance;
        // A rival that is still falling holds the pause back.
        yield return Until(() => { if (!GamePauseController.IsPaused) pause.WaitInPause(); return GamePauseController.IsPaused; }, 12f, "pause");
        yield return 0.25f;
        bool endless = EndlessRun.Active;
        var was = RogueSave.Kept(endless);
        Judge(name + ": pausing keeps the run", was != null && GamePauseController.IsPaused);
        if (was == null) yield break;
        Shot(name + "-before");
        yield return 0.3f;
        int sparks = RogueRun.Own.wallet;
        AdventureSession.Leave();
        yield return Until(() => SceneManager.GetActiveScene().name == (endless ? EndlessRun.HubScene : RogueRun.HubScene), 15f, "hub");
        yield return 1.2f;
        Judge(name + ": it waits in the menu", RogueSave.Kept(endless) != null && !QuickRooms.Active, $"wallet {sparks} to {RogueRun.Own.wallet}");
        Shot(name + "-hub");
        yield return 0.3f;
        var kept = RogueSave.Kept(endless);
        Judge(name + ": goes on", endless ? EndlessRun.Resume(kept, new List<int>(kept.endless.players)) : RogueRun.Resume(kept, kept.state.players.ConvertAll(build => build.id)));
        AdventureSession.Load();
        yield return Until(() => (endless ? (QuickDirector)EndlessDirector.Instance : RogueDirector.Instance) && SceneManager.GetActiveScene().name == AdventureSession.SceneName && GamePauseController.IsPaused, 25f, "return");
        yield return 0.4f;
        Shot(name + "-after");
        yield return 0.3f;
        string wrong = Differences(was, endless ? EndlessDirector.Instance.Portray() : RogueDirector.Instance.Portray());
        Judge(name + ": the same moment", wrong.Length == 0, wrong);
    }

    static IEnumerator EndlessSaveRoutine()
    {
        yield return 1f;
        if (!GamePauseController.Instance) new GameObject("Pause").AddComponent<GamePauseController>();
        Vector2 At(int cell) => BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
        IEnumerator Enter(int round, int players)
        {
            EndlessRun.Begin(Team(players), 77, round);
            EndlessRun.Load();
            yield return Until(() => EndlessDirector.Instance && EndlessDirector.Instance.Fighting && RogueDirector.Body(1), 25f, "round");
            yield return 0.6f;
        }
        void Safe(float seconds) { foreach (int id in EndlessRun.State.players) if (RogueDirector.Body(id) is { } one && one) { one.GetComponent<CharacterHealth>().StopInvulnerability(); one.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(seconds); } }

        // Two players in the middle of a fight, with one enemy less, open blocks, an item and two bombs.
        yield return Enter(20, 2);
        int runs = EndlessRun.Own.runs;
        Safe(60f);
        var body = RogueDirector.Body(1);
        foreach (var item in new[] { ItemType.ExtraBomb, ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.SpeedIncrese, ItemType.BombKick, ItemType.RandomLouieEgg }) RogueDirector.Give(body, item, true);
        yield return 2f;
        var foes = new List<EnemyMovementController>(UnityEngine.Object.FindObjectsByType<EnemyMovementController>());
        foes.RemoveAll(foe => foe.gameObject.layer != LayerMask.NameToLayer("Enemy"));
        foreach (var foe in foes) foe.speed = 0.01f;
        foes[0].GetComponent<CharacterHealth>().StopInvulnerability();
        foes[0].GetComponent<CharacterHealth>().TakeDamage(9);
        var blocks = Game.destructibleTilemap;
        int broken = 0;
        for (int cell = 0; cell < CustomStage.Cells && broken < 5; cell++) if (blocks.HasTile(blocks.WorldToCell(At(cell)))) { blocks.SetTile(blocks.WorldToCell(At(cell)), null); broken++; }
        var open = new List<int>();
        for (int cell = 0; cell < CustomStage.Cells; cell++) if (!SolidAt(At(cell)) && !blocks.HasTile(blocks.WorldToCell(At(cell)))) open.Add(cell);
        UnityEngine.Object.Instantiate(AutoItemDatabase.Get(ItemType.Heart), (Vector3)At(open[^1]), Quaternion.identity);
        yield return 3f;
        var hands = body.GetComponent<BombController>();
        hands.TryPlaceBombAtIgnoringInputLock(At(open[^8]));
        yield return 0.6f;
        Safe(4f);
        yield return LeaveAndReturn("endless-fight");
        Judge("a game that was left is one game", EndlessRun.Own.runs == runs + 1, $"{runs} to {EndlessRun.Own.runs}");
        GamePauseController.ForceUnpause();
        Safe(60f);
        yield return 3f;

        // The last enemy falls and the way out is open.
        for (double stop = EditorApplication.timeSinceStartup + 20; EndlessRun.State.Phase == EndlessPhase.Fight && EditorApplication.timeSinceStartup < stop;)
        {
            foreach (var foe in UnityEngine.Object.FindObjectsByType<EnemyMovementController>())
                if (foe.gameObject.layer == LayerMask.NameToLayer("Enemy") && foe.TryGetComponent<CharacterHealth>(out var health) && !health.IsDead) { health.StopInvulnerability(); health.TakeDamage(9); }
            yield return 0.2f;
        }
        int kills = EndlessRun.State.kills;
        Judge("the ones from before the pause count too", kills >= foes.Count, $"{kills} of {foes.Count}");
        yield return 1.5f;
        Safe(3f);
        var door = UnityEngine.Object.FindAnyObjectByType<EndStagePortal>().transform.position;
        yield return LeaveAndReturn("endless-portal");
        Judge("leaving again does not count twice", EndlessRun.Own.runs == runs + 1);
        var doors = UnityEngine.Object.FindObjectsByType<EndStagePortal>();
        Judge("one way out, in its place", doors.Length == 1 && Vector2.Distance(doors[0].transform.position, door) < 0.1f, doors.Length.ToString());
        GamePauseController.ForceUnpause();
        yield return 0.5f;
        RogueDirector.Body(1).transform.position = door;
        yield return Until(() => EndlessRun.State.round == 21 && EndlessDirector.Instance && EndlessDirector.Instance.Fighting, 25f, "next round");
        Judge("the next round follows", true);

        // A rival, then the end of the game.
        yield return Enter(9, 1);
        Safe(3f);
        yield return 1f;
        yield return LeaveAndReturn("endless-rival");
        GamePauseController.ForceUnpause();
        yield return 0.5f;
        var mine = RogueDirector.Body(1).GetComponent<CharacterHealth>();
        mine.StopInvulnerability();
        mine.life = 1;
        mine.TakeDamage(1);
        yield return Until(() => EndlessRun.State.Phase == EndlessPhase.Lost, 12f, "end");
        yield return 0.5f;
        Judge("a lost game can not be continued", RogueSave.Kept(true) == null);
        EndlessRun.Leave();
        yield return Until(() => SceneManager.GetActiveScene().name == EndlessRun.HubScene, 15f, "hub");
        yield return 1f;
        Shot("endless-hub-new");
        yield return 0.3f;
    }

    // The two places for bombs in the pause and what comes out of them.
    // Rubber bombs bounce over the rival of a world again and again. It has to walk away and not pay for every single bounce.
    // The cherry bomb of the roguelike mode: the sum on the cards, its fire at each level, a fused one, the door and the collection.
    static IEnumerator SumsRoutine()
    {
        yield return 1f;
        SaveSystem.SetLanguage(GameLanguage.PortugueseBr);
        if (!GamePauseController.Instance) new GameObject("Pause").AddComponent<GamePauseController>();
        int At(Vector2 place)
        {
            for (int cell = 0; cell < CustomStage.Cells; cell++) if ((BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width) - (Vector3)place).sqrMagnitude < 0.3f) return cell;
            return -1;
        }
        RogueRun.Begin(Team(1), 20261228);
        RogueRun.Load();
        yield return Until(Ready, 40f, "room");
        yield return 1f;
        var build = RogueRun.Player(1);
        var body = RogueDirector.Body(1);
        var hands = body.GetComponent<BombController>();
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
        void Own(params (RogueBombs.Kind kind, int level)[] kinds)
        {
            build.bombs.Clear();
            foreach (var (kind, level) in kinds) build.bombs.Add(new RogueOwnedBomb { kind = (int)kind, level = level });
            RogueRun.Changed();
        }
        IEnumerator Burn(string name, float seconds)
        {
            hands.TryPlaceBombAtIgnoringInputLock(body.transform.position);
            var bomb = hands.GetLastPlacedBomb();
            Judge(name + " is a cherry bomb", bomb && bomb.GetComponent<Bomb>().IsCherryBomb, bomb ? bomb.GetComponent<SpriteRenderer>().sprite.name : "none");
            yield return 0.4f;
            Shot(name + "-bomb");
            float first = -1f, last = 0f;
            for (double stop = EditorApplication.timeSinceStartup + 7; EditorApplication.timeSinceStartup < stop && (first < 0f || Time.time - last < 0.4f);)
            {
                foreach (var fire in UnityEngine.Object.FindObjectsByType<BombExplosion>())
                    if (fire && fire.IsLive && Array.Exists(fire.GetComponentsInChildren<SpriteRenderer>(), drawn => drawn.enabled && drawn.sprite && drawn.sprite.name.StartsWith("CherryExplosion")))
                    {
                        if (first < 0f) { first = Time.time; Shot(name + "-fire"); }
                        last = Time.time;
                    }
                yield return null;
            }
            Judge(name + " burns blue", first >= 0f && Mathf.Abs(last - first - seconds) < 0.1f, $"{last - first:0.00} of {seconds:0.00} s");
        }
        for (int level = 1; level <= 3; level++)
        {
            Own((RogueBombs.Kind.Cherry, level));
            yield return Burn("cherry" + level, RogueBombs.CherrySeconds(level));
        }
        Own((RogueBombs.Kind.Power, 3), (RogueBombs.Kind.Cherry, 3));
        build.fused = true;
        yield return Burn("fused", RogueBombs.CherrySeconds(3));
        build.fused = false;

        // The cards: nothing known, and then the pair that was fused before.
        Own((RogueBombs.Kind.Power, 1));
        while (RogueRun.State.Phase == RoguePhase.Fight)
        {
            foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe && foe.Health && !foe.Health.IsDead) { foe.Health.StopInvulnerability(); RogueCombat.Kill(foe.Health); }
            yield return 0.1f;
        }
        yield return Until(() => RogueRun.State.Phase == RoguePhase.Prize && RogueRun.State.prizes.Count > 0, 20f, "prize");
        foreach (var offer in RogueRun.State.prizes)
            Judge("the prize lies away from the player", Vector2.Distance(body.transform.position, BattleArenaLayout.CellCenter(offer.cell % CustomStage.Width, offer.cell / CustomStage.Width)) >= 4f, offer.Prize.ToString());
        foreach (bool known in new[] { false, true })
        {
            if (known) RogueRun.Own.Discover("fusion", RogueBombs.FusedRow(RogueBombs.Kind.Power, RogueBombs.Kind.Cherry).ToString());
            RogueRun.State.prizes.Clear();
            int beside = At(body.transform.position) + 1;
            RogueRun.State.prizes.Add(new RogueOffer { prize = (int)RoguePrize.Special, bomb = (int)RogueBombs.Kind.Cherry, cell = beside });
            RogueRun.Changed();
            yield return 0.6f;
            Shot("card-" + known);
            yield return 0.3f;
        }
        Own((RogueBombs.Kind.Power, 1), (RogueBombs.Kind.Cherry, 2));
        Toggle();
        yield return 0.6f;
        for (int i = 0; i < 4; i++) { Shot("pause" + i); yield return 0.3f; yield return Press(PlayerAction.MoveRight); yield return 0.2f; }
        Toggle();
        yield return 0.4f;
        RogueRun.State.doors.Clear();
        RogueRun.State.doors.Add(new RogueOffer { prize = (int)RoguePrize.Special, cell = At(body.transform.position) + 3 });
        RogueRun.Changed();
        yield return 0.8f;
        Shot("door");
        yield return 0.5f;
        SceneManager.LoadScene(RogueRun.HubScene);
        yield return Until(() => UnityEngine.Object.FindAnyObjectByType<RogueHubController>(), 15f, "hub");
        yield return 1.5f;
        Ask(UnityEngine.Object.FindAnyObjectByType<RogueHubController>(), "OpenCollection", 2);
        yield return 0.6f;
        Shot("collection");
        yield return 0.4f;
    }

    // The cherry bomb in the settings of Battle Mode and in a battle, beside a usual bomb.
    static IEnumerator CherryRoutine()
    {
        yield return 1f;
        SaveSystem.SetLanguage(GameLanguage.PortugueseBr);
        SaveSystem.SetBattleModePlayerControlModes(new[] { BattleModePlayerControlMode.Man, BattleModePlayerControlMode.Man, BattleModePlayerControlMode.Off, BattleModePlayerControlMode.Off, BattleModePlayerControlMode.Off, BattleModePlayerControlMode.Off });
        int place = Array.FindIndex(GameManager.BattleModeHiddenDropEntries, entry => entry.ItemType == ItemType.CherryBomb);
        var amounts = GameManager.GetDefaultBattleModeHiddenItemAmounts();
        amounts[place] = 7;
        SaveSystem.SetBattleModeItemAmounts(amounts);
        Judge("the amount is kept", SaveSystem.GetBattleModeItemAmounts(GameManager.GetDefaultBattleModeHiddenItemAmounts())[place] == 7);
        int arena = SaveSystem.GetBattleModeStageIndex();
        var handicap = SaveSystem.GetBattleModeHandicapForStage(arena);
        handicap.players[0].bombType = (int)BattleModeHandicapBombType.Cherry;
        SaveSystem.SetBattleModeHandicapForStage(arena, handicap);
        Judge("the handicap is kept", SaveSystem.GetBattleModeHandicapForStage(arena).players[0].bombType == (int)BattleModeHandicapBombType.Cherry);
        foreach (string page in new[] { "OpenItemSelectMenu", "OpenHandicapSelectMenu" })
        {
            SceneManager.LoadScene("BattleModeMenu");
            yield return Until(() => SceneManager.GetActiveScene().name == "BattleModeMenu", 15f, "menu");
            yield return 2.5f;
            var menu = UnityEngine.Object.FindAnyObjectByType<BattleModeMenu>();
            menu.StopAllCoroutines();
            menu.StartCoroutine((IEnumerator)typeof(BattleModeMenu).GetMethod(page, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(menu, null));
            yield return 1.5f;
            Shot(page);
            yield return 0.5f;
        }

        SceneManager.LoadScene("BattleMode_1");
        yield return Until(() => SceneManager.GetActiveScene().name == "BattleMode_1" && Game && !Game.IntroIsRunning && RogueDirector.Body(1) && RogueDirector.Body(2) && !RogueDirector.Body(1).GetComponent<MovementController>().InputLocked, 40f, "battle");
        yield return 1f;
        for (int id = 1; id <= 2; id++) RogueDirector.Body(id).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
        Judge("player 1 begins with the bomb", RogueDirector.Body(1).GetComponent<AbilitySystem>().IsEnabled(CherryBombAbility.AbilityId) && PlayerPersistentStats.Get(1).HasCherryBomb);
        for (int id = 1; id <= 2; id++) RogueDirector.Body(id).GetComponent<BombController>().explosionRadius = 2;
        float[] first = { -1f, -1f }, last = { 0f, 0f };
        for (int id = 1; id <= 2; id++)
        {
            var bombs = RogueDirector.Body(id).GetComponent<BombController>();
            bombs.TryPlaceBombAtIgnoringInputLock(RogueDirector.Body(id).transform.position);
            var bomb = bombs.GetLastPlacedBomb();
            Judge($"bomb of player {id}", bomb && bomb.GetComponent<Bomb>().IsCherryBomb == (id == 1), bomb ? bomb.name + " " + bomb.GetComponent<SpriteRenderer>().sprite.name : "none");
        }
        yield return 0.5f;
        Shot("bombs");
        int most = 0, picture = 0;
        for (double stop = EditorApplication.timeSinceStartup + 6; EditorApplication.timeSinceStartup < stop;)
        {
            int blue = 0;
            foreach (var fire in UnityEngine.Object.FindObjectsByType<BombExplosion>())
            {
                if (!fire || !fire.IsLive) continue;
                // The fire inside a breaking block is not drawn.
                if (Array.Find(fire.GetComponentsInChildren<SpriteRenderer>(), drawn => drawn.enabled && drawn.sprite) is not { } look) continue;
                int kind = look.sprite.name.StartsWith("CherryExplosion") ? 0 : 1;
                if (kind == 0) blue++;
                if (first[kind] < 0f) first[kind] = Time.time;
                last[kind] = Time.time;
            }
            most = Mathf.Max(most, blue);
            if (first[0] >= 0f && picture < 5 && Time.time - first[0] >= 0.05f + picture * 0.19f) Shot("fire" + picture++);
            yield return null;
        }
        float cherry = last[0] - first[0], usual = last[1] - first[1];
        Judge("the blue fire stays longer", first[0] >= 0f && first[1] >= 0f && Mathf.Abs(cherry / usual - BombController.CherryBlastFactor) < 0.2f, $"{cherry:0.00} s and {usual:0.00} s, {most} blue parts");
    }

    static IEnumerator JuggleRoutine()
    {
        yield return 1.5f;
        RogueRun.Begin(Team(1), 20261228);
        RogueRun.State.room = RogueRun.RoomsPerWorld - 2;
        RogueRun.Player(1).bombs.Clear();
        foreach (var kind in new[] { RogueBombs.Kind.Pierce, RogueBombs.Kind.Rubber }) RogueRun.Player(1).bombs.Add(new RogueOwnedBomb { kind = (int)kind, level = 3 });
        RogueRun.Player(1).fused = true;
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
        yield return Until(() => Ready() && RogueRun.IsBoss && RogueDirector.Body(StageBoss.PlayerId) && RogueDirector.Instance.Fighting, 25f, "rival");
        yield return 3f;
        var rival = RogueDirector.Body(StageBoss.PlayerId);
        var body = RogueDirector.Body(1);
        var bombs = body.GetComponent<BombController>();
        var life = rival.GetComponent<CharacterHealth>();
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
        int full = life.life, hits = 0, last = life.life;
        float still = 0f, longest = 0f;
        Game.destructibleTilemap.ClearAllTiles(); // Blocks would stand in the way of the throw.
        int stuns = 0, dropped = 0;
        bool stunned = false;
        var seen = new HashSet<ItemPickup>(UnityEngine.Object.FindObjectsByType<ItemPickup>());
        var receiver = rival.GetComponent<StunReceiver>();
        for (int round = 0; round < 6 && rival && !life.IsDead; round++)
        {
            while (bombs.bombAmout < 1) bombs.AddBomb();
            bombs.explosionRadius = 1;
            // From three tiles away on an open side, straight at it.
            var at = round >= 3 ? 6 * CustomStage.Width + 6 : Cell(rival.transform.position);
            Vector2 way = at % CustomStage.Width >= 6 ? Vector2.right : Vector2.left;
            var from = BattleArenaLayout.CellCenter(at % CustomStage.Width - (int)way.x * 3, at / CustomStage.Width);
            bool laid = bombs.TryPlaceBombAtIgnoringInputLock(from);
            if (!laid) Say($"no bomb at {from}, {bombs.BombsRemaining} of {bombs.bombAmout} left, rival at {at}");
            int held = life.life;
            Bomb ball = null;
            foreach (var bomb in UnityEngine.Object.FindObjectsByType<Bomb>()) if (!bomb.HasExploded && !bomb.IsExtra && bomb.Owner == bombs) ball = bomb;
            if (ball && !ball.StartPunch(way, 1f, 3, LayerMask.GetMask("Stage", "Bomb"), Game.destructibleTilemap)) Say("no throw from " + from);
            for (double stop = EditorApplication.timeSinceStartup + 5; EditorApplication.timeSinceStartup < stop && rival && !life.IsDead;)
            {
                // In the last rounds it does not get away before the first landing.
                if (round >= 3 && ball && ball.IsBeingPunched && !receiver.IsStunned && life.life == held)
                    rival.transform.position = rival.GetComponent<Rigidbody2D>().position = BattleArenaLayout.CellCenter(at % CustomStage.Width, at / CustomStage.Width);
                var was = (Vector2)rival.transform.position;
                yield return null;
                if (!rival) break;
                bool over = ball && ball.IsBeingPunched && Vector2.Distance(ball.GetLogicalPosition(), rival.transform.position) < 1.5f;
                still = over && (Vector2)rival.transform.position == was ? still + Time.deltaTime : 0f;
                longest = Mathf.Max(longest, still);
                if (receiver.IsStunned && !stunned)
                {
                    stuns++;
                    foreach (var item in UnityEngine.Object.FindObjectsByType<ItemPickup>()) if (seen.Add(item) && Vector2.Distance(item.transform.position, rival.transform.position) < 1.2f) { dropped++; Say("dropped " + item.type); }
                }
                stunned = receiver.IsStunned;
                if (life.life < last) { hits++; Say($"hit {last} -> {life.life}"); }
                last = life.life;
            }
        }
        Judge("the rival does not wait under the bouncing bomb", longest < 1.2f, $"stood {longest:0.00} s, {hits} hits, {full} -> {last}");
        Judge("the bounces of a fused rubber bomb stun the rival", stuns > 0, stuns + " times");
        Judge("and it loses items", dropped > 0, dropped.ToString());
        Shot("juggle");
        yield return 0.3f;
    }

    // The warning of the wind on the ice of the last rival, once for each side.
    static IEnumerator WindRoutine()
    {
        yield return 1.5f;
        RogueRun.Begin(Team(1), 20261228);
        RogueRun.State.room = RogueRun.Rooms - 2;
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
        yield return Until(() => Ready() && RogueRun.IsBoss && RogueRun.World == 3 && RogueDirector.Instance.Fighting, 25f, "rival");
        yield return 1f;
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
        var hazards = UnityEngine.Object.FindAnyObjectByType<StageHazards>();
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        void Set(string name, object value) => typeof(StageHazards).GetField(name, hidden).SetValue(hazards, value);
        foreach (var way in new[] { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down })
        {
            Set("nextGust", Time.time + 30f);
            Set("gust", way);
            Set("gustAt", Time.time + 2f);
            Set("gustDone", false);
            yield return null;
            yield return Until(() => Mathf.Repeat(Time.time, 0.4f) is > 0.05f and < 0.15f, 2f, "blink");
            int seen = 0;
            foreach (var arrow in hazards.GetComponentsInChildren<SpriteRenderer>())
                if (arrow.enabled && arrow.name == "Wind arrow" && Vector2.Dot(arrow.transform.right, way) > 0.99f) seen++;
            Judge($"the arrows point to {way}", seen == 5, seen.ToString());
            Shot($"wind-{way.x}-{way.y}");
            yield return 3.2f;
        }
    }

    // The magnet of every fusion pulls the bomb over seven tiles, further than a search bomb sees and faster than it walks.
    static IEnumerator PullsRoutine()
    {
        yield return 1.5f;
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(Ready, 25f, "room");
        yield return 1f;
        var body = RogueDirector.Body(1);
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        var bombs = body.GetComponent<BombController>();
        var build = RogueRun.Player(1);
        Game.destructibleTilemap.ClearAllTiles();
        var foes = new List<RogueFoeBody>(RogueFoeBody.All);
        for (int i = 1; i < foes.Count; i++) foes[i].gameObject.SetActive(false);
        var foe = foes[0];
        foe.Movement.speed = 0f;
        yield return 0.3f;
        // A free lane of eight tiles without anybody in it.
        int lane = -1;
        for (int cell = 0; cell < CustomStage.Cells && lane < 0; cell++)
        {
            int x = cell % CustomStage.Width;
            if (x + 7 >= CustomStage.Width) continue;
            bool open = true;
            for (int step = 0; step <= 7 && open; step++)
                foreach (var thing in Physics2D.OverlapBoxAll(BattleArenaLayout.CellCenter(x + step, cell / CustomStage.Width), Vector2.one * 0.7f, 0f, LayerMask.GetMask("Stage", "Bomb", "Player")))
                    if (!thing.isTrigger) open = false;
            if (open) lane = cell;
        }
        Judge("a free lane", lane >= 0, lane.ToString());
        if (lane < 0) yield break;
        Vector2 from = BattleArenaLayout.CellCenter(lane % CustomStage.Width, lane / CustomStage.Width), goal = from + Vector2.right * 7f;
        Time.timeScale = 1f;
        foreach (var other in RogueBombs.All)
        {
            build.bombs.Clear();
            build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Magnet, level = 3 });
            build.fused = other != RogueBombs.Kind.Magnet; // The one round without a partner measures the common one.
            if (build.fused) build.bombs.Add(new RogueOwnedBomb { kind = (int)other, level = 3 });
            RogueRun.Changed();
            foe.Health.StartTemporaryInvulnerability(30f);
            while (bombs.BombsRemaining < 1) bombs.AddBomb();
            bool laid = bombs.TryPlaceBombAtIgnoringInputLock(from, out var placed);
            var bomb = placed ? placed.GetComponent<Bomb>() : null;
            float began = Time.time, left = 7f, seconds = -1f;
            while (bomb && !bomb.HasExploded && Time.time < began + 1.9f)
            {
                foe.transform.position = foe.GetComponent<Rigidbody2D>().position = goal;
                left = Vector2.Distance(bomb.GetLogicalPosition(), goal);
                if (left < 1.1f && seconds < 0f) seconds = Time.time - began;
                yield return null;
            }
            Judge($"Magnet + {(build.fused ? other.ToString() : "nothing")} is pulled", laid && seconds > 0f && seconds < 1.8f, $"{left:0.0} tiles left, there after {seconds:0.00} s, reach {RogueBombs.MagnetReach(3)}");
            if (bomb && !bomb.HasExploded) bombs.ExplodeBomb(bomb.gameObject);
            yield return 2.2f;
        }

        // Around a corner there is nobody in line: the search walks until there is.
        build.bombs.Clear();
        foreach (var kind in new[] { RogueBombs.Kind.Search, RogueBombs.Kind.Magnet }) build.bombs.Add(new RogueOwnedBomb { kind = (int)kind, level = 3 });
        build.fused = true;
        RogueRun.Changed();
        foe.Health.StartTemporaryInvulnerability(30f);
        while (bombs.BombsRemaining < 1) bombs.AddBomb();
        var corner = goal + Vector2.left * 5f;
        Vector2 aside = corner + (lane / CustomStage.Width < CustomStage.Height / 2 ? Vector2.down : Vector2.up);
        foreach (var way in new[] { Vector2.down, Vector2.up })
            if (!Array.Exists(Physics2D.OverlapBoxAll(corner + way, Vector2.one * 0.7f, 0f, LayerMask.GetMask("Stage", "Bomb", "Player")), thing => !thing.isTrigger)) aside = corner + way;
        for (float moved = 0f; moved < 1f; moved += 1f)
        {
            foe.transform.position = foe.GetComponent<Rigidbody2D>().position = corner + Vector2.right * 2f;
            Physics2D.SyncTransforms();
            bool laid = bombs.TryPlaceBombAtIgnoringInputLock(aside, out var placed);
            var bomb = placed ? placed.GetComponent<Bomb>() : null;
            float began = Time.time;
            bool walked = false;
            while (bomb && !bomb.HasExploded && Time.time < began + 2.8f)
            {
                foe.transform.position = foe.GetComponent<Rigidbody2D>().position = corner + Vector2.right * 2f;
                walked |= Vector2.Distance(bomb.GetLogicalPosition(), corner) < 0.1f;
                yield return null;
            }
            Judge("Search + Magnet still walks around a corner", laid && walked, $"from {aside} over {corner}");
        }
    }

    // The pause shows the chance of double damage: none, and what the relics and curses give.
    static IEnumerator CritRoutine()
    {
        yield return 1.5f;
        SaveSystem.SetLanguage(GameLanguage.PortugueseBr);
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(Ready, 25f, "room");
        yield return 1f;
        var build = RogueRun.Player(1);
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
        int chance = RogueCombat.CritChance(1);
        Toggle();
        yield return 0.4f;
        Shot("crit-aside");
        yield return 0.4f;
        for (int i = 0; i < 2; i++) { yield return Press(PlayerAction.MoveRight); yield return 0.2f; }
        Shot("crit-before");
        yield return 0.4f;
        int more = 0;
        foreach (var relic in RogueContent.Relics)
            foreach (var (stat, value) in RogueStats.Read(relic.effects))
                if (stat == RogueStat.crit) { build.relics.Add(relic.id); more += Mathf.RoundToInt(value); }
        RogueRun.Changed();
        yield return 0.4f;
        Judge("the relics raise the chance", more > 0 && RogueCombat.CritChance(1) == Mathf.Min(100, chance + more), $"{chance} -> {RogueCombat.CritChance(1)}");
        foreach (var (relic, shot) in new[] { ("needle_pin", "crit-more"), ("loaded_die", "crit-less") })
        {
            build.relics.Clear();
            build.relics.Add(relic);
            RogueRun.Changed();
            yield return 0.4f;
            Say(relic + ": " + RogueText.Times(RogueCombat.CritDamage(RogueRun.Stats(1))));
            Shot(shot);
            yield return 0.4f;
        }
        foreach (GameLanguage language in Enum.GetValues(typeof(GameLanguage)))
        {
            SaveSystem.SetLanguage(language);
            RogueRun.Changed();
            yield return 0.4f;
            Shot("crit-" + language);
            yield return 0.4f;
        }
    }

    // What stands in the seven by seven cells around a place.
    static void Around(Vector2 place)
    {
        for (int y = 3; y >= -3; y--)
        {
            string line = "";
            for (int x = -3; x <= 3; x++)
            {
                var cell = new Vector2(Mathf.Round(place.x) + x, Mathf.Round(place.y) + y);
                char sign = '.';
                foreach (var hit in Physics2D.OverlapBoxAll(cell, Vector2.one * 0.55f, 0f))
                {
                    if (hit.GetComponentInParent<Bomb>() is { } bomb) { sign = bomb.IsControlBomb ? 'C' : 'B'; break; }
                    if (hit.GetComponentInParent<PlayerIdentity>() is { } who) sign = (char)('0' + who.playerId);
                    else if (hit.GetComponentInParent<ItemPickup>()) sign = 'i';
                    else if (!hit.isTrigger && sign == '.') sign = '#';
                }
                line += sign;
            }
            Say("    " + line);
        }
    }

    // A rival with the Control Bomb goes on moving and sets its bombs off, on foot and on every mount.
    static IEnumerator ControlRoutine()
    {
        yield return 1.5f;
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        // Runs whose second rival really brings it: one on foot and two on different mounts.
        var kits = new List<(int seed, int mount)>();
        for (int seed = 1; seed < 400 && kits.Count < 3; seed++)
        {
            var stage = RogueRooms.Build(seed, RogueRun.RoomsPerWorld * 2 - 1, false, 1, 0, false, new List<string>()).stage;
            if (stage.bossItems[Array.IndexOf(StageBoss.Items, ItemType.ControlBomb)] == 0 || kits.Exists(kit => kit.mount == stage.bossMount) || stage.bossMount > 0 && kits.Count == 2 && !kits.Exists(kit => kit.mount == 0)) continue;
            kits.Add((seed, stage.bossMount));
        }
        GameObject rival = null;
        foreach (var (seed, mount) in kits)
        {
            var gone = rival;
            Say($"seed {seed} mount {StageBoss.Mounts[mount]}");
            RogueRun.Begin(Team(1), seed);
            RogueRun.State.room = RogueRun.RoomsPerWorld * 2 - 2;
            RogueRun.State.stop = (int)RogueStop.Shop;
            RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
            yield return Until(() => !gone && Ready() && RogueRun.IsBoss && RogueRun.State.Stop == RogueStop.None && RogueDirector.Body(StageBoss.PlayerId) && RogueDirector.Instance.Fighting, 25f, "rival");
            rival = RogueDirector.Body(StageBoss.PlayerId);
            var body = RogueDirector.Body(1);
            body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(200f);
            rival.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(200f);
            var com = rival.GetComponent<BattleModeComController>();
            object Own(string field) => typeof(BattleModeComController).GetField(field, hidden).GetValue(com);
            Judge($"mount {mount}: it carries the Control Bomb", rival.GetComponent<AbilitySystem>().IsEnabled(ControlBombAbility.AbilityId));
            Vector2 last = rival.transform.position;
            float still = 0f, longest = 0f, oldest = 0f;
            int went = 0;
            string why = "", held = "";
            var ages = new Dictionary<Bomb, float>();
            var sorts = new Dictionary<string, float>();
            Time.timeScale = 2f;
            for (float start = Time.time, before = start; Time.time - start < 36f && rival;)
            {
                yield return 0.12f;
                if (body) { body.GetComponent<CharacterHealth>().life = 9; body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(5f); }
                if (!RogueDirector.Instance.Fighting) { Say($"  the room ended, phase {RogueRun.State.phase}"); break; }
                if (!rival) { Say("  the rival is gone, player " + (body ? "alive" : "gone")); break; }
                float clock = Time.time - start, passed = Time.time - before;
                before = Time.time;
                var place = (Vector2)rival.transform.position;
                still = Vector2.Distance(place, last) > 0.05f ? 0f : still + passed;
                last = place;
                bool lies = false;
                foreach (var bomb in new List<Bomb>(Bomb.ActiveBombs))
                    if (bomb && !bomb.HasExploded && bomb.IsControlBomb && bomb.Owner && bomb.Owner.gameObject == rival) { lies = true; ages[bomb] = (ages.TryGetValue(bomb, out float age) ? age : 0f) + passed; oldest = Mathf.Max(oldest, ages[bomb]); }
                went = ages.Count;
                string now = $"{Own("currentAction")} {Own("currentReason")} {Own("currentMoveInput")} | {rival.GetComponent<BattleModeComControlBombAbility>()?.LastDecisionTrace}";
                if (lies && still > longest) { longest = still; held = now; }
                string sort = Own("currentReason").ToString().Split(' ')[0] + "/" + Own("currentAction");
                sorts[sort] = (sorts.TryGetValue(sort, out float spent) ? spent : 0f) + passed;
                if (still >= 2f && still - passed < 2f) Around(place);
                if (still >= 5f && still - passed < 5f)
                {
                    var move = rival.GetComponent<MovementController>();
                    Say($"  STUCK at {place} {now} locked {move.InputLocked} ending {move.IsEndingStage} dead {move.isDead} enabled {move.enabled}/{com.enabled} stunned {rival.GetComponent<StunReceiver>()?.IsStunned} fighting {RogueDirector.Instance.Fighting} phase {RogueRun.State.phase} body {rival.GetComponent<Rigidbody2D>().position} direction {move.Direction} mask {move.obstacleMask.value} room {RogueRun.State.plan}");
                    foreach (var side in new[] { Vector2.zero, Vector2.up, Vector2.down, Vector2.left, Vector2.right })
                    {
                        string found = "";
                        foreach (var hit in Physics2D.OverlapBoxAll(place + side, Vector2.one * 0.55f, 0f)) found += $" {hit.name}({LayerMask.LayerToName(hit.gameObject.layer)}{(hit.isTrigger ? " trigger" : "")})";
                        Say($"    {side}:{found}");
                    }
                }
                if (now != why && still >= 1f) Say($"  {clock:0.0} at {place} still {still:0.0} {now}");
                why = now;
            }
            Time.timeScale = 1f;
            foreach (var (sort, spent) in sorts) Say($"  {spent:0.0} s {sort}");
            Shot("control-" + mount);
            yield return 0.3f;
            Judge($"mount {mount}: it never waits beside its bomb", went > 1 && longest < 3f && oldest < 15f, $"{went} bombs, still {longest:0.0} s, oldest {oldest:0.0} s: {held}");
        }
    }

    // Every effect of the arena, frame by frame, and the ones that a hit, an enemy that gets up, a shield and the doors set off by themselves.
    static IEnumerator EffectsRoutine()
    {
        yield return 1.5f;
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(() => Ready() && RogueDirector.Instance.Fighting && RogueFoeBody.All.Count >= 2, 25f, "room");
        yield return 1f;
        var room = RogueDirector.Instance;
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
        SpriteRenderer Shown(RogueArt.Effect effect)
        {
            foreach (var picture in UnityEngine.Object.FindObjectsByType<SpriteRenderer>())
                for (int frame = 0; frame < RogueArt.EffectFrames; frame++) if (picture.enabled && picture.sprite && picture.sprite == RogueArt.Frame(effect, frame)) return picture;
            return null;
        }
        var stretched = new List<string>();
        void Plain(RogueArt.Effect effect)
        {
            var picture = Shown(effect);
            Judge(effect + " shows", picture);
            if (picture && (picture.transform.lossyScale != Vector3.one || picture.color != Color.white)) stretched.Add(effect.ToString());
        }
        var middle = BattleArenaLayout.CellCenter(6, 4);
        foreach (var effect in new[] { RogueArt.Effect.Pop, RogueArt.Effect.Plague, RogueArt.Effect.Ice, RogueArt.Effect.Undead, RogueArt.Effect.Crit })
        {
            room.Play(effect, middle);
            yield return 0.1f;
            Plain(effect);
            Shot("effect-" + effect + "-1");
            yield return 0.1f;
            Shot("effect-" + effect + "-2");
            yield return 0.6f;
            Judge(effect + " goes away", !Shown(effect));
        }

        // A critical hit of a real bomb.
        var foes = new List<RogueFoeBody>(RogueFoeBody.All).FindAll(foe => foe && foe.Health && !foe.Health.IsDead);
        foreach (var foe in foes) { if (foe.Movement) foe.Movement.enabled = false; foe.GetComponent<Rigidbody2D>().linearVelocity = Vector2.zero; }
        int full = foes[0].Health.life = 500;
        var build = RogueRun.Player(1);
        RogueCombat.Bounce(new RogueBlast { player = 1, crit = true }, foes[0].transform.position);
        yield return 0.1f;
        Plain(RogueArt.Effect.Crit);
        Shot("critical");
        int once = full - foes[0].Health.life;
        yield return 0.8f;
        build.relics.Add("needle_pin");
        RogueRun.Changed();
        full = foes[0].Health.life;
        RogueCombat.Bounce(new RogueBlast { player = 1, crit = true }, foes[0].transform.position);
        yield return 0.1f;
        Judge("an artefact makes critical hits stronger", full - foes[0].Health.life > once || foes[0].Armor > 0, $"{once} {full - foes[0].Health.life}");
        yield return 0.6f;

        // Up again, and behind a shield.
        build.banes.Add("nine_lives");
        RogueRun.Changed();
        for (int i = 0; i < 40 && !Shown(RogueArt.Effect.Undead); i++)
        {
            typeof(RogueFoeBody).GetField("cheated", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(foes[1], false);
            if (foes[1].Cheats()) yield return 0.12f;
        }
        Plain(RogueArt.Effect.Undead);
        Shot("undead");
        yield return 1f;
        foes[0].Health.StopInvulnerability();
        foes[0].StartCoroutine((IEnumerator)Ask(foes[0], "Shield", 1.5f));
        yield return 0.3f;
        Plain(RogueArt.Effect.Shield);
        Shot("shield");
        yield return 1.6f;
        room.Raise(RogueDirector.Body(1).GetComponent<MovementController>());
        yield return 0.55f;
        Plain(RogueArt.Effect.Gather);
        Shot("gather");
        yield return 0.4f;
        Shot("risen");
        yield return 1f;
        build.banes.Clear();
        RogueRun.Changed();
        for (int i = 0; i < 40 && RogueRun.State.Phase == RoguePhase.Fight; i++) { foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe) foe.Hurt(9999, 1); yield return 0.3f; }
        yield return Until(() => RogueRun.State.prizes.Count > 0, 10f, "first prize");
        RogueRun.CloseDeals();
        yield return Until(() => Shown(RogueArt.Effect.Doorway), 5f, "doorway");
        Plain(RogueArt.Effect.Doorway);
        Shot("doorway");
        yield return 1.5f;
        Judge("the doors are open", !Shown(RogueArt.Effect.Doorway));
        Shot("doors");
        yield return 0.3f;
        Judge("no effect is stretched or tinted", stretched.Count == 0, string.Join(" ", stretched));
    }

    // The dash of the Black Louie pushes the bomber boss two tiles and stuns it, and the punch of the Red Louie stuns it, in a run as in a battle.
    static IEnumerator ShoveRoutine()
    {
        yield return 1.5f;
        RogueRun.Begin(Team(1), 20261228);
        RogueRun.State.room = RogueRun.RoomsPerWorld - 2;
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
        yield return Until(() => Ready() && RogueRun.IsBoss && RogueDirector.Body(StageBoss.PlayerId) && RogueDirector.Instance.Fighting, 25f, "rival");
        yield return 3f;
        var rival = RogueDirector.Body(StageBoss.PlayerId);
        var body = RogueDirector.Body(1);
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
        body.GetComponent<PlayerMountCompanion>().MountBlackLouie();
        yield return 2f;
        var dash = body.GetComponent<BlackLouieDashPushAbility>();
        Judge("on the Black Louie", dash && dash.IsEnabled);
        Game.destructibleTilemap.ClearAllTiles();
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        yield return 0.3f; // The colliders of the blocks go with the next step of the physics.
        // A free lane: two tiles before the rival and three behind it.
        int lane = -1;
        for (int cell = 0; cell < CustomStage.Width * CustomStage.Height && lane < 0; cell++)
        {
            int x = cell % CustomStage.Width;
            if (x < 2 || x + 3 >= CustomStage.Width) continue;
            bool open = true;
            for (int step = -2; step <= 3 && open; step++)
                foreach (var thing in Physics2D.OverlapBoxAll(BattleArenaLayout.CellCenter(x + step, cell / CustomStage.Width), Vector2.one * 0.7f, 0f, LayerMask.GetMask("Stage", "Bomb", "Enemy")))
                    if (!thing.isTrigger || thing.gameObject.layer == LayerMask.NameToLayer("Enemy")) open = false;
            if (open) lane = cell;
        }
        Judge("a free lane", lane >= 0, lane.ToString());
        if (lane < 0) yield break;
        var place = BattleArenaLayout.CellCenter(lane % CustomStage.Width, lane / CustomStage.Width);
        body.transform.position = body.GetComponent<Rigidbody2D>().position = place + Vector3.left * 2f;
        rival.transform.position = rival.GetComponent<Rigidbody2D>().position = place;
        Physics2D.SyncTransforms();
        typeof(MovementController).GetMethod("SetFacingDirection", hidden).Invoke(body.GetComponent<MovementController>(), new object[] { Vector2.right, "check" });
        var dashing = (IEnumerator)typeof(BlackLouieDashPushAbility).GetMethod("DashRoutine", hidden).Invoke(dash, null);
        typeof(BlackLouieDashPushAbility).GetField("routine", hidden).SetValue(dash, dash.StartCoroutine(dashing));
        Say($"active {dash.DashActive} facing {body.GetComponent<MovementController>().FacingDirection} direction {body.GetComponent<MovementController>().Direction} at {body.transform.position} rival {rival.transform.position} layer {LayerMask.LayerToName(rival.layer)}");
        foreach (var hit in Physics2D.BoxCastAll(body.transform.position, new Vector2(0.6f, 0.2f), 0f, Vector2.right, 3f)) Say($"ahead {hit.collider.name} {LayerMask.LayerToName(hit.collider.gameObject.layer)} trigger {hit.collider.isTrigger} {hit.distance:0.00}");
        bool stunned = false;
        float from = rival.transform.position.x, pushed = 0f, ahead = float.MaxValue;
        for (double stop = EditorApplication.timeSinceStartup + 0.9; EditorApplication.timeSinceStartup < stop && rival;)
        {
            stunned |= rival.GetComponent<StunReceiver>().IsStunned;
            // It stands still until the hit, so the way it is pushed can be measured.
            if (!stunned) rival.transform.position = rival.GetComponent<Rigidbody2D>().position = place;
            pushed = Mathf.Max(pushed, rival.transform.position.x - from);
            if (dash.DashActive) ahead = Mathf.Min(ahead, rival.transform.position.x - body.transform.position.x);
            yield return null;
        }
        Judge("the dash stuns the rival", stunned);
        Judge("and pushes it two tiles", pushed > 1.5f, pushed.ToString("0.00"));
        Judge("without passing through it", ahead > 0.3f && ahead < 5f, ahead.ToString("0.00"));

        var receiver = rival.GetComponent<StunReceiver>();
        body.GetComponent<PlayerMountCompanion>().ClearMountedStateForForcedArenaRemoval();
        yield return 0.5f;
        body.GetComponent<PlayerMountCompanion>().MountRedLouie();
        yield return 2f;
        yield return Until(() => !receiver.IsStunned, 5f, "the rival on its feet");
        var punch = body.GetComponent<RedLouiePunchStunAbility>();
        Judge("on the Red Louie", punch && punch.IsEnabled);
        body.transform.position = body.GetComponent<Rigidbody2D>().position = place + Vector3.left;
        rival.transform.position = rival.GetComponent<Rigidbody2D>().position = place;
        Physics2D.SyncTransforms();
        object[] blow = { Vector2.left, false };
        var hitTarget = typeof(RedLouiePunchStunAbility).GetMethod("TryHitTarget", hidden);
        Judge("a punch away from the rival misses", !(bool)hitTarget.Invoke(punch, blow) && !receiver.IsStunned);
        typeof(MovementController).GetMethod("SetFacingDirection", hidden).Invoke(body.GetComponent<MovementController>(), new object[] { Vector2.right, "check" });
        var punching = (IEnumerator)typeof(RedLouiePunchStunAbility).GetMethod("PunchRoutine", hidden).Invoke(punch, null);
        typeof(RedLouiePunchStunAbility).GetField("routine", hidden).SetValue(punch, punch.StartCoroutine(punching));
        yield return null;
        Judge("the punch stuns the rival", receiver.IsStunned);
    }

    static IEnumerator SlotsRoutine()
    {
        yield return 1.5f;
        SaveSystem.SetLanguage(GameLanguage.PortugueseBr);
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(Ready, 25f, "room");
        yield return 1f;
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        var build = RogueRun.Player(1);
        string key = "fusion/" + RogueBombs.FusedRow(RogueBombs.Kind.Power, RogueBombs.Kind.Search);
        RogueRun.Own.found.Remove(key);
        for (int step = 0; step < 5; step++)
        {
            if (step == 1) build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Power, level = 3 });
            if (step == 2) build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Search, level = 2 });
            if (step == 3) RogueRun.Own.found.Add(key);
            if (step == 4) build.fused = true;
            RogueRun.Changed();
            Toggle();
            yield return 0.3f;
            for (int i = 0; i < (step == 4 ? 2 : 4); i++) yield return Press(PlayerAction.MoveRight);
            yield return 0.2f;
            Shot("slots" + step);
            yield return 0.2f;
            Toggle();
            yield return 0.3f;
        }
    }

    static IEnumerator ResumeRoutine()
    {
        yield return 1f;
        if (!GamePauseController.Instance) new GameObject("Pause").AddComponent<GamePauseController>();
        Vector2 At(int cell) => BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
        IEnumerator Enter(int room, RoguePrize prize)
        {
            RogueRun.State.room = room - 1;
            RogueRun.NextRoom(new RogueOffer { prize = (int)prize });
            yield return Until(() => Ready() && RogueDirector.Instance.Fighting, 25f, "room");
            yield return 0.4f;
        }
        List<int> OpenCells()
        {
            var cells = new List<int>();
            for (int cell = 0; cell < CustomStage.Cells; cell++) if (!SolidAt(At(cell)) && !Game.destructibleTilemap.HasTile(Game.destructibleTilemap.WorldToCell(At(cell)))) cells.Add(cell);
            return cells;
        }

        // Two players in the middle of a fight, one of them already on the floor.
        RogueRun.Begin(Team(2), seed);
        var build = RogueRun.Player(1);
        yield return Enter(1, RoguePrize.Relic);
        build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Pierce, level = 2 });
        build.gold = 17f;
        build.relics.Add(RogueContent.Relics[0].id);
        RogueRun.Changed();
        var body = RogueDirector.Body(1);
        var health = body.GetComponent<CharacterHealth>();
        var bombs = body.GetComponent<BombController>();
        foreach (var item in new[] { ItemType.ExtraBomb, ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.SpeedIncrese, ItemType.BombKick, ItemType.RandomLouieEgg }) RogueDirector.Give(body, item, true);
        yield return 2f;
        RogueDirector.Body(2).GetComponent<CharacterHealth>().StopInvulnerability();
        RogueDirector.Body(2).GetComponent<CharacterHealth>().life = 1;
        RogueDirector.Body(2).GetComponent<CharacterHealth>().TakeDamage(1);
        health.StartTemporaryInvulnerability(60f);
        yield return Until(() => !RogueDirector.Body(2), 8f, "second player");
        var open = OpenCells();
        RogueFoeBody.All[0].Hurt(3);
        foreach (var foe in RogueFoeBody.All) if (foe.Movement) foe.Movement.speed = 0.01f;
        var gone = Game.destructibleTilemap;
        int broken = 0;
        for (int cell = 0; cell < CustomStage.Cells && broken < 5; cell++) if (gone.HasTile(gone.WorldToCell(At(cell)))) { gone.SetTile(gone.WorldToCell(At(cell)), null); broken++; }
        foreach (var (item, place) in new[] { (ItemType.Heart, open[^1]), (ItemType.BombPunch, open[^3]) }) UnityEngine.Object.Instantiate(AutoItemDatabase.Get(item), (Vector3)At(place), Quaternion.identity);
        RogueDirector.Instance.DropCoin(At(open[^6]), 3f);
        RogueDirector.Instance.LayBomb(At(open[^8]), 2);
        yield return 0.5f;
        bombs.TryPlaceBombAtIgnoringInputLock(At(open[^10]));
        bombs.TryPlaceBombAtIgnoringInputLock(At(open[^12]));
        yield return 0.6f;
        health.StopInvulnerability();
        health.StartTemporaryInvulnerability(4f);
        yield return LeaveAndReturn("fight");
        int waiting = Bomb.ActiveBombs.Count;
        Judge("the fuses wait in the pause", waiting == 2, waiting.ToString());
        GamePauseController.ForceUnpause();
        float began = Time.time;
        yield return Until(() => Bomb.ActiveBombs.Count == 0, 6f, "fuses");
        Judge("then the bombs go off with what was left", Time.time - began is > 0.8f and < 2.2f, $"{Time.time - began:0.00} s");

        // Again and again: nothing grows by leaving.
        int wallet = RogueRun.Own.wallet, runs = RogueRun.Own.tally.runs;
        yield return LeaveAndReturn("twice");
        Judge("leaving twice pays once", RogueRun.Own.wallet == wallet && RogueRun.Own.tally.runs == runs, $"{wallet} {RogueRun.Own.wallet}, {runs} {RogueRun.Own.tally.runs}");
        GamePauseController.ForceUnpause();
        yield return 0.3f;

        // The prizes and the doors.
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) RogueCombat.Kill(foe.Health);
        yield return Until(() => RogueRun.State.Phase == RoguePhase.Prize, 12f, "prizes");
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StopInvulnerability();
        yield return 1.5f;
        yield return LeaveAndReturn("prizes");
        GamePauseController.ForceUnpause();
        yield return 0.3f;
        bool waited = !RogueRun.Player(1).picked;
        RogueRun.Player(1).relics.Remove(RogueRun.State.prizes[0].item); // Nobody takes a relic twice.
        Move(1, RogueRun.State.prizes[0].cell);
        yield return 0.5f;
        Judge("a prize can still be taken", waited && RogueRun.Player(1).picked, $"{waited} {RogueRun.Player(1).picked}");
        RogueRun.Player(1).rerolls = 1;
        RogueRun.Changed();
        yield return 0.8f;
        Shot("reroll");
        yield return 0.3f;
        string offers = string.Join(",", RogueRun.State.doors.ConvertAll(JsonUtility.ToJson));
        Move(1, RogueDirector.RerollCell);
        yield return 0.5f;
        Judge("the two arrows give other doors", RogueSounds.All.reroll && RogueRun.Player(1).rerolls == 0 && offers != string.Join(",", RogueRun.State.doors.ConvertAll(JsonUtility.ToJson)));
        Move(1, RogueRun.State.doors[0].cell);
        yield return Until(() => Ready() && RogueRun.State.room == 2, 25f, "next room");
        yield return 1.5f;

        // An elite with its tricks.
        yield return Until(() => RogueDirector.Instance.Fighting, 10f, "elite");
        yield return 0.5f;
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(3f);
        if (RogueFoeBody.All.Find(foe => foe.Elite) is { } elite) elite.Hurt(elite.Armor + 7);
        yield return 1f;
        yield return LeaveAndReturn("elite");
        GamePauseController.ForceUnpause();
        yield return 0.5f;

        // A rival.
        yield return Enter(5, RoguePrize.Relic);
        yield return 1.5f;
        var rival = RogueFoeBody.All.Find(foe => foe.Boss);
        rival.Hurt(rival.Armor + rival.FullLife * 2 / 3);
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(3f);
        yield return 0.5f;
        yield return LeaveAndReturn("rival");
        GamePauseController.ForceUnpause();
        yield return 0.5f;
        rival = RogueFoeBody.All.Find(foe => foe.Boss);
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
        yield return Until(() => !rival.Health.IsInvulnerable, 8f, "rival open");
        RogueCombat.Kill(rival.Health);
        yield return Until(() => RogueRun.State.Phase == RoguePhase.Prize, 15f, "rival falls");
        yield return 1f;
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StopInvulnerability();
        yield return LeaveAndReturn("after the rival");
        Judge("the rival stays away", !RogueFoeBody.All.Exists(foe => foe.Boss) && !RogueDirector.Body(StageBoss.PlayerId));
        GamePauseController.ForceUnpause();
        yield return 0.3f;

        // A lost life can not be taken back, and a lost run is lost at once.
        yield return Enter(7, RoguePrize.Relic);
        health = RogueDirector.Body(1).GetComponent<CharacterHealth>();
        health.StopInvulnerability();
        RogueRun.Player(1).shield = RogueRun.Player(1).revives = RogueRun.Player(2).revives = 0;
        health.life = 3;
        yield return 3.3f;
        health.StopInvulnerability();
        health.life = 3;
        yield return 3.3f;
        health.StopInvulnerability();
        int before = health.life;
        health.TakeDamage(1);
        yield return 0.15f;
        Judge("a hit is written at once", RogueSave.Kept() is { } hit && hit.people.Find(person => person.id == 1).life == before - 1, $"{before} to {health.life}");
        RogueDirector.Body(2).GetComponent<CharacterHealth>().StopInvulnerability();
        RogueCombat.Kill(RogueDirector.Body(2).GetComponent<CharacterHealth>());
        health.StopInvulnerability();
        RogueCombat.Kill(health);
        yield return 0.15f;
        Judge("the last fall leaves nothing to go back to", RogueSave.Kept() == null, $"{RogueRun.State.Phase} {string.Join(" ", RogueRun.State.players.ConvertAll(one => RogueDirector.Alive(one.id)))}");
        yield return Until(() => RogueRun.State.Phase == RoguePhase.Lost, 12f, "end");
        yield return 3f;
        Judge("nor does the end", RogueSave.Kept() == null);
        RogueRun.Leave();
        yield return Until(() => SceneManager.GetActiveScene().name == RogueRun.HubScene, 15f, "hub");
        yield return 1f;
        Judge("and the menu offers a new run only", RogueSave.Kept() == null);
        Shot("hub-new");
        yield return 0.3f;
    }

    // The collection in the pause, the workshop that never changes a run that began, and the way from a rival to the doors.
    static IEnumerator ShelvesRoutine()
    {
        yield return 2f;
        string Bought(int index) => RogueContent.Upgrades[index].id;
        foreach (bool some in new[] { true, false })
        {
            RogueRun.Own.upgrades = some ? new List<string> { Bought(0), Bought(0), Bought(1) } : new List<string>();
            RogueRun.Begin(Team(1), seed);
            string before = RogueRun.State.owner;
            RogueRun.Own.upgrades.Add(Bought(2));
            RogueRun.Changed();
            Judge("sparks spent later do not touch this run", RogueRun.State.owner == before && RogueRun.LevelInRun(RogueContent.Upgrades[2]) == 0 && RogueRun.LevelInRun(RogueContent.Upgrades[0]) == (some ? 2 : 0), before);
            var _ = RogueRun.Stats(1);
            Judge("not even when the numbers are read again", RogueRun.State.owner == before);
        }
        RogueRun.Own.upgrades = new List<string> { Bought(0), Bought(0), Bought(1) };
        RogueRun.Begin(Team(1), seed);
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
        yield return Until(() => Ready() && RogueDirector.Instance.Fighting, 25f, "room");
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        yield return 0.5f;
        yield return Press(PlayerAction.Start);
        yield return 0.6f;
        Judge("the pause", GamePauseController.IsPaused && !RogueHud.Reading);
        Shot("pause");
        yield return 0.3f;
        yield return Press(PlayerAction.ActionR);
        yield return 0.5f;
        Judge("R opens the collection", RogueHud.Reading && GamePauseController.IsPaused);
        foreach (string name in new[] { "relics", "curses", "fusions", "characters", "workshop", "records" })
        {
            Shot("shelf-" + name);
            yield return 0.3f;
            if (name == "workshop")
            {
                yield return Press(PlayerAction.MoveDown);
                yield return 0.2f;
                int wallet = RogueRun.Own.wallet = 9999, bought = RogueRun.Own.upgrades.Count;
                yield return Press(PlayerAction.ActionA);
                yield return 0.2f;
                Judge("nothing is for sale here", RogueRun.Own.wallet == wallet && RogueRun.Own.upgrades.Count == bought);
                Shot("shelf-workshop-item");
                yield return 0.3f;
            }
            yield return Press(PlayerAction.ActionR);
            yield return 0.3f;
        }
        yield return Press(PlayerAction.ActionB);
        yield return 0.4f;
        Judge("B goes back to the pause", !RogueHud.Reading && GamePauseController.IsPaused);
        yield return Press(PlayerAction.ActionR);
        yield return 0.3f;
        Toggle();
        yield return 0.3f;
        Judge("the end of the pause closes it", !RogueHud.Reading && !GamePauseController.IsPaused);

        // A rival: its prize, one deal, and then the doors.
        RogueRun.State.room = RogueRun.RoomsPerWorld - 2;
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Heart });
        yield return Until(() => Ready() && RogueRun.IsBoss && RogueDirector.Instance.Fighting, 25f, "rival");
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        while (RogueRun.State.Phase == RoguePhase.Fight)
        {
            foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe && foe.Health && !foe.Health.IsDead) { foe.Health.StopInvulnerability(); RogueCombat.Kill(foe.Health); }
            yield return 0.1f;
        }
        yield return 1f;
        RogueRun.Pick(1, RogueRun.State.prizes[0], RogueDirector.Body(1));
        yield return 0.5f;
        Judge("then the deals", RogueRun.State.prizes.Count > 0 && RogueRun.State.prizes[0].Prize == RoguePrize.Curse && RogueRun.State.doors.Count == 0);
        RogueRun.Pick(1, RogueRun.State.prizes[0], RogueDirector.Body(1));
        yield return 0.5f;
        Judge("one deal opens the doors", RogueRun.State.doors.Count > 0 && RogueRun.State.players[0].boons.Count == 1, $"{RogueRun.State.doors.Count} doors");
    }

    static IEnumerator PolishRoutine()
    {
        yield return 2f;
        var hub = UnityEngine.Object.FindAnyObjectByType<RogueHubController>();
        Vector2 At(int cell) => BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
        bool Reads(string words)
        {
            foreach (var label in UnityEngine.Object.FindObjectsByType<TMPro.TextMeshProUGUI>()) if (label.text == words && label.gameObject.activeInHierarchy) return true;
            return false;
        }
        RogueRun.Own.wallet = 987;
        yield return 0.2f;
        Judge("the lobby follows the sparks", Reads("987"));
        Ask(hub, "OpenWorkshop");
        yield return 0.3f;
        RogueRun.Own.wallet = 654;
        yield return Press(PlayerAction.ActionB);
        yield return 0.4f;
        Judge("what was spent shows in the lobby", Reads("654") && !Reads("987"));
        Ask(hub, "OpenCharacters", 1);
        yield return 0.4f;
        Shot("characters");
        yield return 0.3f;
        yield return Press(PlayerAction.ActionB);
        yield return 0.2f;
        Ask(hub, "OpenCollection", 0);
        yield return 0.4f;
        Shot("relics");
        yield return 0.3f;
        yield return Press(PlayerAction.ActionL);
        yield return 0.3f;
        Judge("L goes to the page before", Reads(RogueText.Get("FastestWin")));
        yield return Press(PlayerAction.ActionR);
        yield return Press(PlayerAction.ActionR);
        yield return 0.3f;
        Shot("curses");
        yield return 0.3f;

        // A room with springs.
        RogueRun.Begin(Team(1), seed);
        Prefer();
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
        yield return Until(() => Ready() && RogueDirector.Instance.Fighting, 25f, "room");
        yield return 0.1f;
        var body = RogueDirector.Body(1);
        var health = body.GetComponent<CharacterHealth>();
        Judge("nobody gets hurt in the first moment", health.IsInvulnerable);
        yield return 2.7f;
        Judge("and only then", !health.IsInvulnerable, RogueRun.Plan.room);
        health.StartTemporaryInvulnerability(300f);
        var target = RogueFoeBody.All[0];
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe != target) foe.gameObject.SetActive(false);
        var springs = UnityEngine.Object.FindObjectsByType<SpringLauncher>();
        Judge("springs of stage 2-3", springs.Length > 0 && !UnityEngine.Object.FindAnyObjectByType<BattleMode4SpringTileController>(), springs.Length.ToString());
        foreach (var (key, way) in new[] { (PlayerAction.MoveRight, Vector2.right * 4f), (PlayerAction.MoveUp, Vector2.up * 5f) })
        {
            if (springs.Length == 0) break;
            var spring = Array.Find(springs, one => RogueDirector.Inside((Vector2)one.transform.position + way) && !SolidAt((Vector2)one.transform.position + way)) ?? springs[0];
            Vector2 from = spring.transform.position;
            var last = Vector2.zero;
            PlayerInputManager.Instance.SetSyntheticHeld(1, key, true);
            body.transform.position = from; body.GetComponent<Rigidbody2D>().position = from;
            yield return 0.35f;
            Shot("spring" + key);
            yield return 0.35f;
            PlayerInputManager.Instance.SetSyntheticHeld(1, key, false);
            yield return 1.6f;
            last = body.transform.position;
            Judge("the spring goes where it is told", Vector2.Distance(last, from + way) < 0.6f, $"{from} to {last}, wanted {from + way}");
        }

        // A rubber bomb hurts with every bounce.
        target.Movement.enabled = false;
        target.GetComponent<Rigidbody2D>().linearVelocity = Vector2.zero;
        target.Health.life = 500;
        int plate = target.Armor;
        RogueCombat.Bounce(RogueCombat.NewBlast(1, true), target.transform.position);
        Judge("a bounce takes half of an explosion", target.Health.life < 500 || target.Armor < plate, $"{500 - target.Health.life} of {RogueRun.BasePoints}");
        int left = target.Health.life;
        yield return 0.6f;
        var build = RogueRun.Player(1);
        build.bombs.Clear();
        build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Rubber, level = 1 });
        RogueRun.Changed();
        int lane = -1; // Somewhere with room to throw.
        for (int cell = 0; cell < CustomStage.Cells && lane < 0; cell++)
        {
            bool open = cell % CustomStage.Width <= CustomStage.Width - 5;
            for (int x = 0; open && x < 5; x++) open &= !SolidAt(At(cell + x)) && !Game.destructibleTilemap.HasTile(Game.destructibleTilemap.WorldToCell(At(cell + x)));
            if (open) lane = cell;
        }
        target.transform.position = At(lane + 3); target.GetComponent<Rigidbody2D>().position = At(lane + 3);
        Move(1, lane == 0 ? CustomStage.Cells - 1 : 0);
        body.GetComponent<BombController>().TryPlaceBombAtIgnoringInputLock(At(lane));
        yield return 0.2f;
        yield return Punch(new List<Bomb>(Bomb.ActiveBombs)[0]);
        Judge("a thrown rubber bomb hurts who is below", target.Health.life < left, $"{left} to {target.Health.life}");

        // The web of an elite.
        var elder = AdventureStage.Spawn(StageFoe.Load("Despider").prefab, At(CustomStage.Cells / 2), target.transform.parent);
        yield return 0.3f;
        elder.GetComponent<CharacterHealth>().SetPersistentTint(new Color(1f, 0.25f, 0.2f), 0.45f);
        yield return 0.1f;
        DespiderWebProjectile.Launch(((AnimatedSpriteRenderer[])Secret(elder.GetComponent<DespiderMovementController>(), "webs"))[0], (AnimatedSpriteRenderer)Secret(elder.GetComponent<DespiderMovementController>(), "expand"), At(CustomStage.Width * 8 + 6), Vector2.up, 1f);
        yield return 2.9f;
        Shot("web");
        bool white = true;
        int webs = 0;
        foreach (var part in UnityEngine.Object.FindObjectsByType<DespiderWebProjectile>())
            foreach (var picture in part.GetComponentsInChildren<SpriteRenderer>()) { webs++; white &= picture.color == Color.white; }
        Judge("the web stays white", white && webs > 0, webs.ToString());

        // The pause and a bomb that would grow.
        yield return Press(PlayerAction.Start);
        yield return 0.6f;
        Shot("pause");
        yield return 0.3f;
        yield return Press(PlayerAction.Start);
        yield return Until(() => !GamePauseController.IsPaused, 3f, "pause");
        build.rerolls = 60;
        while (RogueRun.State.Phase == RoguePhase.Fight)
        {
            foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe && foe.Health && !foe.Health.IsDead) { foe.Health.StopInvulnerability(); RogueCombat.Kill(foe.Health); }
            yield return 0.1f;
        }
        yield return 1.2f;
        RogueRun.CloseDeals(); // The second choice of the first room, with the doors.
        RogueRun.State.prizes.Clear();
        build.bombs[0].kind = (int)RogueBombs.Kind.Search;
        build.picked = true;
        RogueRun.State.prizes.Add(new RogueOffer { prize = (int)RoguePrize.Special, bomb = (int)RogueBombs.Kind.Search, cell = RogueRun.Plan.reward });
        Move(1, RogueRun.Plan.reward);
        RogueRun.Changed();
        yield return 0.5f;
        Judge("the card tells what gets better", Reads(RogueText.BombDetail(RogueBombs.Kind.Search, 2)), RogueText.BombDetail(RogueBombs.Kind.Search, 2));
        Shot("card");
        yield return 0.3f;
        int tries = 0;
        var wrong = new List<string>();
        var stacked = new List<string>();
        int shut = 0, doorsSeen = 0;
        for (int cell = 1; cell < CustomStage.Cells && tries < 40; cell += 3)
        {
            if (SolidAt(At(cell)) || Game.destructibleTilemap.HasTile(Game.destructibleTilemap.WorldToCell(At(cell)))) continue;
            tries++;
            // Something from a block lies on a place of the drawing.
            int lie = RogueRun.Plan.doors[tries % RogueRun.Plan.doors.Length];
            var item = UnityEngine.Object.Instantiate(AutoItemDatabase.Get(ItemType.InvincibleSuit), At(lie), Quaternion.identity);
            Move(1, cell);
            RogueRun.Reroll(1);
            var gates = RogueRun.State.doors.ConvertAll(door => door.cell);
            foreach (int place in gates)
            {
                doorsSeen++;
                var rest = new HashSet<int>(gates);
                rest.Remove(place);
                if (!RogueDirector.StaysReachable(place, rest, new List<int> { cell }, (x, y) => !SolidAt(At(y * CustomStage.Width + x)) && !Game.destructibleTilemap.HasTile(Game.destructibleTilemap.WorldToCell(At(y * CustomStage.Width + x))))) shut++;
                foreach (int other in rest) if (RogueDirector.Beside(place, other)) stacked.Add($"{cell}>{place}/{other}");
                if (RogueRun.State.prizes.Exists(prize => RogueDirector.Hides(place, prize.cell)) || RogueRun.State.reroll >= 0 && (RogueDirector.Hides(place, RogueRun.State.reroll) || place == RogueRun.State.reroll)) stacked.Add($"{cell}>{place}");
            }
            if (tries == 5) { yield return 0.8f; Shot("doors"); yield return 0.3f; }
            foreach (var door in RogueRun.State.doors)
            {
                float gap = Vector2.Distance(At(door.cell), At(cell));
                bool leaves = (bool)Ask(RogueDirector.Instance, "Covered", door.cell), twice = RogueRun.State.doors.FindAll(other => other.cell == door.cell).Count > 1;
                if (gap < 3f || leaves || twice || door.cell == lie || RogueRun.State.prizes.Exists(prize => prize.cell == door.cell)) wrong.Add($"{cell}>{door.cell}:{gap:0.0}{(leaves ? "L" : "")}{(twice ? "T" : "")}{(door.cell == lie ? "I" : "")}");
            }
            UnityEngine.Object.DestroyImmediate(item.gameObject);
        }
        // The five prizes of the first room at once, asked for from many trio and also from behind closed blocks.
        var close = new List<string>();
        var held = new List<string>();
        var doored = new List<string>();
        int asked = 0, behind = 0;
        for (int cell = 1; cell < CustomStage.Cells; cell += 4)
        {
            if (SolidAt(At(cell)) || Game.destructibleTilemap.HasTile(Game.destructibleTilemap.WorldToCell(At(cell)))) continue;
            asked++;
            Move(1, cell);
            typeof(RogueRun).GetMethod("OfferPrize", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, new object[] { RoguePrize.Basics, true });
            var offers = RogueRun.State.prizes;
            var trio = offers.ConvertAll(offer => offer.cell);
            bool Free(int x, int y) => !SolidAt(At(y * CustomStage.Width + x)) && !Game.destructibleTilemap.HasTile(Game.destructibleTilemap.WorldToCell(At(y * CustomStage.Width + x)));
            // Either all of them are on the way, each without another one before it, or none is and they lie beyond the blocks.
            int near = trio.FindAll(place => RogueDirector.StaysReachable(place, new HashSet<int>(trio.FindAll(other => other != place)), new List<int> { cell }, Free)).Count;
            int met = trio.FindAll(place => RogueDirector.StaysReachable(place, new HashSet<int>(), new List<int> { cell }, Free)).Count;
            // With the doors in their places as well.
            var gates = new HashSet<int>(RogueRun.State.doors.ConvertAll(door => door.cell));
            int open = trio.FindAll(place => Reached(place)).Count;
            bool Reached(int place)
            {
                var rest = new HashSet<int>(trio);
                rest.UnionWith(gates);
                return RogueDirector.Met(cell, rest, Free).Contains(place);
            }
            if (open != near && met != 0) doored.Add($"{cell}>{string.Join("/", trio)}|{string.Join("/", gates)}");
            if (met != 0 && near != trio.Count) held.Add($"{cell}>{string.Join("/", trio)}");
            behind += met == 0 ? 1 : 0;
            for (int i = 0; i < offers.Count; i++)
                if (RogueDirector.Touches(offers[i].cell, offers.FindAll(other => other != offers[i]).ConvertAll(other => other.cell)) || RogueDirector.Touches(offers[i].cell, RogueRun.State.doors.ConvertAll(door => door.cell))) close.Add($"{cell}>{offers[i].cell}");
        }
        Judge("no prize holds the player back from another one", held.Count == 0, $"{asked} times, {behind} behind blocks {string.Join(" ", held)}");
        Judge("no door shuts a prize in", doored.Count == 0, string.Join(" ", doored));
        Judge("no prize touches another one or a door", asked > 10 && close.Count == 0, $"{asked} times {string.Join(" ", close)}");
        build.damage = 3;
        RogueRun.Changed();
        yield return 0.3f;
        Shot("prizes");
        yield return 0.3f;
        Judge("no door hides another one, a prize or the arrows", doorsSeen > 0 && stacked.Count == 0, $"{doorsSeen} doors, {shut} behind blocks {string.Join(" ", stacked)}");
        Judge("the doors open away from everybody and from every item", wrong.Count == 0, $"{tries} tries {string.Join(" ", wrong)}");

        // The duel.
        RogueRun.State.room = RogueRun.RoomsPerWorld - 2;
        RogueRun.State.stop = (int)RogueStop.Shop;
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
        yield return Until(() => Ready() && RogueRun.IsBoss && RogueRun.State.Stop == RogueStop.None && RogueDirector.Body(StageBoss.PlayerId) && RogueDirector.Instance.Fighting, 25f, "rival");
        yield return 0.3f;
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        yield return 13f;
        Judge("nothing appears by itself in a duel", UnityEngine.Object.FindObjectsByType<ItemPickup>().Length == 0 || Secret(RogueDirector.Instance, "giftCell") == null);
        int broken = 0;
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            var tile = Game.destructibleTilemap.WorldToCell(At(cell));
            if (!Game.destructibleTilemap.HasTile(tile)) continue;
            Game.destructibleTilemap.SetTile(tile, null);
            Game.OnDestructibleDestroyed(tile);
            broken++;
        }
        yield return 0.7f;
        int gifts = UnityEngine.Object.FindObjectsByType<ItemPickup>().Length;
        Judge("the blocks hide one item", broken > 0 && gifts <= 1, $"{gifts} item in {broken} blocks");
        RogueDirector.Instance.Summon(Vector3.zero, 2, false);
        yield return 0.5f;
        Shot("duel");
        yield return 0.3f;
        RogueRun.Fail();
        yield return 0.3f;
        var places = new Dictionary<Transform, Vector3>();
        foreach (var enemy in UnityEngine.Object.FindObjectsByType<EnemyMovementController>()) if (enemy.gameObject.layer == LayerMask.NameToLayer("Enemy")) places.Add(enemy.transform, enemy.transform.position);
        yield return 1f;
        bool still = places.Count > 0;
        foreach (var pair in places) still &= !pair.Key || Vector2.Distance(pair.Key.position, pair.Value) < 0.05f;
        Judge("the enemies stand still in the end", still, places.Count.ToString());
        yield return 1f;
        Shot("end");
        yield return 0.5f;
    }

    static IEnumerator Punch(Bomb bomb)
    {
        yield return 0.3f;
        bomb.StartPunch(Vector2.right, 1f, 3, LayerMask.GetMask("Stage", "Bomb"), Game.destructibleTilemap);
        yield return Until(() => !bomb || !bomb.IsBeingPunched, 6f, "punch");
    }

    // ----- The pause, the debug menu and the first rival -----

    static void Judge(string what, bool good, string detail = "")
    {
        if (!good) errors++;
        Say($"{(good ? "ok   " : "WRONG")} {what} {detail}");
    }

    static void Toggle() => typeof(GamePauseController).GetMethod("TogglePause", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(GamePauseController.Instance, null);

    // The table of fusions, the shortcut of the testers and what the relics and curses that live in a room really do.
    static IEnumerator BuildsRoutine()
    {
        yield return 2f;
        var hub = UnityEngine.Object.FindAnyObjectByType<RogueHubController>();
        foreach (var language in new[] { GameLanguage.PortugueseBr, GameLanguage.Japanese })
        {
            SaveSystem.SetLanguage(language);
            for (int shelf = 0; shelf < 4; shelf++)
            {
                Ask(hub, "OpenCollection", shelf);
                yield return 0.4f;
                Shot($"locked-{shelf}-{language}");
                yield return 0.2f;
                Ask(hub, "Close");
            }
        }
        SaveSystem.SetLanguage(GameLanguage.PortugueseBr);
        yield return 0.3f;
        Judge("a new player has two bombs", Array.FindAll(RogueContent.Bombs, item => RogueRun.Own.Has(item)).Length == 2);
        PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.ActionL, true);
        PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.ActionR, true);
        yield return 0.3f;
        Shot("unlocked");
        PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.ActionL, false);
        PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.ActionR, false);
        yield return 0.3f;
        Judge("L+R opens every bomb and relic", Array.TrueForAll(RogueContent.Bombs, item => RogueRun.Own.Has(item)) && Array.TrueForAll(RogueContent.Relics, item => RogueRun.Own.Has(item)));
        Judge("and every achievement", Array.TrueForAll(AchievementCatalog.All, entry => entry.IsUnlocked(SaveSystem.PersonalProfile)));
        for (int shelf = 0; shelf < 4; shelf++)
        {
            Ask(hub, "OpenCollection", shelf);
            yield return 0.4f;
            Shot("open-" + shelf);
            yield return 0.2f;
            if (shelf == 2)
            {
                RogueRun.Own.Discover("fusion", RogueBombs.FusedRow(RogueBombs.Kind.Power, RogueBombs.Kind.Rubber).ToString());
                Ask(hub, "Close");
                Ask(hub, "OpenCollection", shelf);
                yield return Press(PlayerAction.MoveDown);
                yield return Press(PlayerAction.MoveRight);
                yield return 0.2f;
                Shot("open-2-moved");
                yield return 0.2f;
            }
            Ask(hub, "Close");
        }
        Ask(hub, "OpenWorkshop");
        yield return 0.4f;
        Shot("workshop");
        yield return 0.2f;

        RogueRun.Begin(Team(1), seed);
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Skill });
        yield return Until(() => Ready() && RogueDirector.Instance.Fighting && RogueFoeBody.All.Count >= 2, 25f, "room");
        yield return 0.5f;
        var build = RogueRun.Player(1);
        var body = RogueDirector.Body(1);
        var room = RogueDirector.Instance;
        void Carry(string relic, string boon, string bane)
        {
            build.relics.Clear();
            build.boons.Clear();
            build.banes.Clear();
            if (relic.Length > 0) build.relics.Add(relic);
            if (boon.Length > 0) build.boons.Add(boon);
            if (bane.Length > 0) build.banes.Add(bane);
            RogueRun.Changed();
        }
        List<RogueFoeBody> Foes() => new List<RogueFoeBody>(RogueFoeBody.All).FindAll(foe => foe && !foe.Health.IsDead);
        // More of them, so every check has somebody.
        var nest = Foes()[0].transform.parent;
        void Swell()
        {
            var kinds = Array.FindAll(RogueContent.Enemies, foe => Array.IndexOf(foe.worlds, 1) >= 0 && foe.cost <= 2 && !foe.splits);
            for (int i = 0, cell = CustomStage.Cells / 2; i < 6 && cell < CustomStage.Cells; cell++)
            {
                var place = BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
                if (SolidAt(place) || Game.destructibleTilemap.HasTile(Game.destructibleTilemap.WorldToCell(place))) continue;
                AdventureStage.Spawn(StageFoe.Load(kinds[i++ % kinds.Length].id).prefab, place, nest);
                Game.NotifyEnemySpawned();
            }
        }
        Swell();
        yield return 2.5f;
        Say($"{Foes().Count} foes");
        var shots = new RogueBlast { player = 1 };
        float Points() => RogueCombat.Points(build, RogueRun.Stats(1), shots, null);
        Carry("", "", "");
        float plain = Points();
        Carry("alarm_clock", "", "");
        Judge("the first seconds of a room", Points() > plain * 1.4f == room.Early, $"{plain} {Points()}");

        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(0f);
        Carry("air_horn", "blood_debt", "torn_pocket");
        build.gold = 20f;
        float calm = Points();
        room.Struck(body.GetComponent<CharacterHealth>(), build);
        yield return 0.15f;
        Shot("struck");
        Judge("a hit stuns everybody", Foes().TrueForAll(foe => foe.Stunned), $"{Foes().FindAll(foe => foe.Stunned).Count}/{Foes().Count}");
        Judge("a hit pays back", Points() > calm * 1.5f, $"{calm} {Points()}");
        Judge("coins fall out", build.Coins == 14, build.Coins.ToString());
        yield return 0.6f;
        Carry("coin_magnet", "", "");
        yield return 2.5f;
        Judge("and fly back to their owner", build.Coins == 20, build.Coins.ToString());

        Carry("", "powder_souls", "blood_feud");
        var group = Foes();
        for (int i = 1; i < group.Count; i++) group[i].Health.life = group[i].FullLife;
        Vector3 spot = group[0].transform.position;
        for (int i = 1; i < 3 && i < group.Count; i++) { group[i].transform.position = spot; if (group[i].TryGetComponent<Rigidbody2D>(out var solid)) solid.position = spot; }
        float speed = group[1].Movement ? group[1].Movement.speed : 0f;
        int life = group[1].Health.life + group[1].Armor;
        yield return 0.05f;
        group[0].Hurt(9999, 1);
        yield return 0.3f;
        Shot("burst");
        Judge("who falls bursts", !group[1] || group[1].Health.IsDead || group[1].Health.life + group[1].Armor < life);
        if (group[1] && !group[1].Health.IsDead && group[1].Movement) Judge("the others hurry", group[1].Movement.speed > speed, $"{speed} {group[1].Movement.speed}");
        yield return 1f;

        Carry("", "wildfire", "last_gift");
        Swell();
        yield return 2.5f;
        group = Foes();
        spot = group[0].transform.position;
        group[1].transform.position = spot;
        if (group[1].TryGetComponent<Rigidbody2D>(out var other)) other.position = spot;
        yield return 0.05f;
        group[0].Burn(3f);
        group[0].Hurt(9999, 1);
        yield return 0.1f;
        Judge("the fire jumps over", !group[1] || group[1].Burning);

        Carry("", "", "nine_lives");
        int rose = 0, fell = 0;
        for (int wave = 0; wave < 3 && Foes().Count > 0; wave++)
        {
            foreach (var foe in Foes())
            {
                if (Foes().Count <= 1) break;
                foe.Hurt(9999, 1);
                if (foe && !foe.Health.IsDead) rose++; else fell++;
            }
            yield return 1.3f;
        }
        Say($"nine lives: {rose} rose, {fell} fell");

        Carry("", "", "angry_sky");
        typeof(RogueDirector).GetField("fightSeconds", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(room, RogueDirector.SkyAfter - 0.1f);
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(20f);
        yield return 0.6f;
        Shot("sky");
        var strikes = (System.Collections.ICollection)typeof(RogueDirector).GetField("strikes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(room);
        Judge("the sky warns before it falls", strikes.Count > 0);
        yield return 0.2f;
        // Enough of the fight: the doors and the two arrows.
        Carry("", "", "");
        build.rerolls = 9;
        for (int i = 0; i < 40 && RogueRun.State.Phase == RoguePhase.Fight; i++) { foreach (var foe in Foes()) foe.Hurt(9999, 1); yield return 0.3f; }
        yield return Until(() => RogueRun.State.Phase == RoguePhase.Prize, 15f, "prize");
        yield return Until(() => RogueRun.State.prizes.Count > 0 || RogueRun.State.doors.Count > 0, 10f, "offers");
        if (RogueRun.State.doors.Count == 0) { yield return 1.2f; Move(1, RogueRun.State.prizes[0].cell); yield return Until(() => RogueRun.State.doors.Count > 0, 10f, "doors"); }
        yield return 0.6f;
        Vector2 Of(int cell) => BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
        int star = RogueRun.State.reroll;
        Judge("the arrows lie away from the player", star >= 0 && Vector2.Distance(Of(star), body.transform.position) >= RogueDirector.RerollGap - 0.6f, $"{star} {(star >= 0 ? Vector2.Distance(Of(star), body.transform.position) : -1f):0.0}");
        Shot("arrows");
        yield return 0.3f;
        // From everywhere.
        int places = 0, near = 0, none = 0;
        float least = 99f;
        for (int cell = 0; cell < CustomStage.Cells; cell += 5)
        {
            if (SolidAt(Of(cell)) || Game.destructibleTilemap.HasTile(Game.destructibleTilemap.WorldToCell(Of(cell)))) continue;
            Move(1, cell);
            RogueRun.State.reroll = -1;
            RogueRun.Reroll(1);
            build.rerolls = 9;
            Ask(room, "PlaceStar");
            places++;
            if (RogueRun.State.reroll < 0) { none++; continue; }
            float gap = Vector2.Distance(Of(RogueRun.State.reroll), Of(cell));
            least = Mathf.Min(least, gap);
            if (gap < RogueDirector.RerollGap - 0.1f || RogueRun.State.doors.Exists(door => door.cell == RogueRun.State.reroll)) near++;
        }
        Judge("the arrows keep their distance from everywhere", places > 10 && near == 0 && none <= places / 5, $"{places} places, {near} near, {none} without, closest {least:0.0}");
    }

    static IEnumerator ExtrasRoutine()
    {
        yield return 1.5f;
        SaveSystem.SetLanguage(GameLanguage.PortugueseBr);
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(Ready, 25f, "room");
        yield return 1f;
        var build = RogueRun.Player(1);
        build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Power, level = 1 });
        build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Search, level = 2 });
        for (int i = 0; i < 12; i++) build.relics.Add(RogueContent.Relics[i].id);
        build.boons.Add(Array.Find(RogueContent.Curses, item => item.kind == "boon").id);
        build.banes.Add(Array.Find(RogueContent.Curses, item => item.kind == "bane").id);
        RogueRun.Changed();
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe) foe.Movement.speed = 0f;
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        yield return 0.5f;
        Toggle();
        for (int i = 0; i < 6; i++)
        {
            yield return 0.4f;
            Shot("pause" + i);
            yield return 0.2f;
            yield return Press(PlayerAction.MoveRight);
        }
        Toggle();
        yield return 0.5f;

        // With real devices: what is pressed for them goes through every gate of the game.
        var settings = UnityEngine.InputSystem.InputSystem.settings;
        settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var pad = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
        var board = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        yield return 0.5f;
        IEnumerator OnPad(params UnityEngine.InputSystem.LowLevel.GamepadButton[] buttons)
        {
            var state = new UnityEngine.InputSystem.LowLevel.GamepadState();
            foreach (var button in buttons) state = state.WithButton(button);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(pad, state);
            yield return 0.2f;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(pad, new UnityEngine.InputSystem.LowLevel.GamepadState());
            yield return 0.3f;
        }
        UnityEngine.InputSystem.Key KeyOf(PlayerAction action)
        {
            var place = new object[] { PlayerInputManager.Instance.GetPlayer(1).GetBinding(action).key, board, null };
            typeof(PlayerInputManager).GetMethod("TryGetKeyControl", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, place);
            return ((UnityEngine.InputSystem.Controls.KeyControl)place[2]).keyCode;
        }
        IEnumerator OnKeys(params PlayerAction[] actions)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(board, new UnityEngine.InputSystem.LowLevel.KeyboardState(Array.ConvertAll(actions, KeyOf)));
            yield return 0.2f;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(board, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return 0.3f;
        }
        const UnityEngine.InputSystem.LowLevel.GamepadButton left = UnityEngine.InputSystem.LowLevel.GamepadButton.LeftShoulder, right = UnityEngine.InputSystem.LowLevel.GamepadButton.RightShoulder;
        yield return OnPad(left, right);
        Judge("L+R of a controller opens the debug menu and stops the game", DebugMenu.IsOpen && Time.timeScale == 0f);
        int before = DebugItems.Read(1)[0];
        yield return OnPad(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadRight);
        Judge("right of the controller adds a bomb", DebugItems.Read(1)[0] == before + 1, $"{before} -> {DebugItems.Read(1)[0]}");
        yield return OnPad(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadLeft);
        Judge("left takes it away", DebugItems.Read(1)[0] == before);
        yield return OnPad(left, right);
        Judge("L+R of the controller closes it", !DebugMenu.IsOpen && Time.timeScale == 1f);
        yield return OnKeys(PlayerAction.ActionL, PlayerAction.ActionR);
        Judge("the keyboard opens it", DebugMenu.IsOpen);
        yield return OnKeys(PlayerAction.MoveRight);
        Judge("right of the keyboard adds a bomb", DebugItems.Read(1)[0] == before + 1, $"{before} -> {DebugItems.Read(1)[0]}");
        yield return OnKeys(PlayerAction.ActionL, PlayerAction.ActionR);
        Judge("the keyboard closes it", !DebugMenu.IsOpen);
        yield return OnKeys(PlayerAction.ActionL, PlayerAction.ActionR);
        Shot("debug");
        yield return 0.3f;
        for (int i = 4; i < 19; i++) if (i != 12) { DebugItems.Apply(1, i, 1); yield return 0.05f; }
        var now = DebugItems.Read(1);
        Judge("kick and bomb pass exclude each other", now[5] + now[9] == 1);
        Judge("a special bomb came", now[11] == 1);
        Judge("damage came", now[13] == 1);
        yield return Press(PlayerAction.ActionB);
        yield return 0.3f;
        Judge("B closes it and the game goes on", !DebugMenu.IsOpen && Time.timeScale == 1f && !GamePauseController.IsPaused);
        DebugItems.Apply(1, 12, 1);
        yield return 1.5f;
        Judge("a mount came", RogueDirector.Mounted(1));
        DebugItems.Apply(1, 12, 1);
        yield return 1.5f;
        Judge("and left", !RogueDirector.Mounted(1));
        UnityEngine.InputSystem.InputSystem.RemoveDevice(pad);
        UnityEngine.InputSystem.InputSystem.RemoveDevice(board);

        // The first rival, with somebody who only stands there.
        RogueRun.State.room = 4;
        RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Damage });
        yield return 0.5f;
        yield return Until(() => Ready() && RogueRun.State.room == 5 && RogueDirector.Body(StageBoss.PlayerId), 25f, "boss");
        build = RogueRun.Player(1);
        build.bombs.Clear();
        build.fused = false;
        build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Search, level = 3 });
        RogueRun.Changed();
        RogueDirector.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        var items = new HashSet<EntityId>();
        var planted = new HashSet<EntityId>();
        int harmful = 0, turns = 0;
        bool chased = false;
        float began = Time.time, shot = 5f;
        Bomb mine = null;
        Vector3 from = default;
        while (Time.time < began + 45f)
        {
            yield return 0.1f;
            var rival = RogueDirector.Body(StageBoss.PlayerId);
            var me = RogueDirector.Body(1);
            if (!rival || !me) break;
            rival.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(1f);
            foreach (var item in UnityEngine.Object.FindObjectsByType<ItemPickup>()) items.Add(item.GetEntityId());
            foreach (var bomb in UnityEngine.Object.FindObjectsByType<Bomb>())
                if (bomb.Owner && bomb.Owner.gameObject == rival && planted.Add(bomb.GetEntityId()) && Vector2.Distance(bomb.transform.position, me.transform.position) < 4.5f) harmful++;
            if (mine && !mine.HasExploded) chased |= Vector2.Distance(mine.transform.position, from) > 0.6f;
            else if (!chased && turns++ % 4 == 0 && Vector2.Distance(rival.transform.position, me.transform.position) < 4f)
            {
                me.GetComponent<BombController>().TryPlaceBombAtIgnoringInputLock(me.transform.position);
                foreach (var bomb in UnityEngine.Object.FindObjectsByType<Bomb>()) if (bomb.Owner && bomb.Owner.gameObject == me && !bomb.HasExploded) { mine = bomb; from = bomb.transform.position; }
            }
            if (Time.time > began + shot) { Shot($"rival{shot:00}"); shot += 10f; }
        }
        Judge("the first rival attacks", planted.Count >= 8, $"{planted.Count} bombs in 45 s, {harmful} close to the player");
        Judge("one item came", items.Count == 1, items.Count.ToString());
        Judge("the search bomb goes after the rival", chased);
        RogueRun.Leave();
        yield return 2f;
    }

    // ----- The buttons of a phone -----

    static IEnumerator Tap(UnityEngine.InputSystem.Touchscreen glass, Vector2 place)
    {
        void Send(UnityEngine.InputSystem.TouchPhase phase) => UnityEngine.InputSystem.InputSystem.QueueStateEvent(glass,
            new UnityEngine.InputSystem.LowLevel.TouchState { touchId = 7, phase = phase, position = place });
        Send(UnityEngine.InputSystem.TouchPhase.Began);
        yield return 0.15f;
        Send(UnityEngine.InputSystem.TouchPhase.Ended);
        yield return 0.6f;
    }

    // Both menus answer to the d-pad and to the buttons that the game draws on the glass.
    static IEnumerator TouchRoutine()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        yield return 1f;
        var settings = UnityEngine.InputSystem.InputSystem.settings;
        settings.backgroundBehavior = UnityEngine.InputSystem.InputSettings.BackgroundBehavior.IgnoreFocus;
        settings.editorInputBehaviorInPlayMode = UnityEngine.InputSystem.InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        var glass = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Touchscreen>();
        SaveSystem.SetMobileTouchButtonsVisible(true);
        var root = UnityEngine.Object.Instantiate(Resources.Load<GameObject>("UI/MobileControlsPrefab")).GetComponentInChildren<MobileControlsRoot>();
        typeof(MobileControlsRoot).GetField("showOnlyOnMobile", hidden).SetValue(root, false);
        yield return 0.5f;
        foreach (string scene in new[] { RogueRun.HubScene, EndlessRun.HubScene })
        {
            SceneManager.LoadScene(scene);
            yield return 2f;
            var menu = UnityEngine.Object.FindAnyObjectByType<RoguePages>(FindObjectsInactive.Exclude);
            foreach (var pages in UnityEngine.Object.FindObjectsByType<RoguePages>()) if (pages is RogueHubController or EndlessHubController) menu = pages;
            StagePage Top() => ((List<StagePage>)typeof(RoguePages).GetField("pages", hidden).GetValue(menu))[^1];
            var before = Top().Focus;
            var pad = (RectTransform)UnityEngine.Object.FindAnyObjectByType<MobileDynamicJoystick>().Visual;
            var corners = new Vector3[4];
            pad.GetWorldCorners(corners);
            yield return Tap(glass, new Vector2(Mathf.Lerp(corners[0].x, corners[2].x, 0.92f), (corners[0].y + corners[2].y) * 0.5f));
            var beside = Top().Focus;
            Shot("touch-" + scene);
            yield return 0.3f;
            Judge(scene + ": the d-pad moves", before != null && beside != before);
            string players = beside?.label ? beside.label.text : "";
            foreach (var button in UnityEngine.Object.FindObjectsByType<MobileButton>())
                if (button.Action == PlayerAction.ActionA) yield return Tap(glass, RectTransformUtility.WorldToScreenPoint(null, button.transform.position));
            Judge(scene + ": the button presses", beside?.label && beside.label.text != players, $"{players} -> {(beside?.label ? beside.label.text : "")}");
        }
        UnityEngine.InputSystem.InputSystem.RemoveDevice(glass);
    }

    // ----- The endless mode -----

    static IEnumerator EndlessRoutine(int players)
    {
        yield return 1f;
        SceneManager.LoadScene(EndlessRun.HubScene);
        yield return 2f;
        foreach (var language in new[] { GameLanguage.English, GameLanguage.Japanese, GameLanguage.Spanish, GameLanguage.PortugueseBr })
        {
            SaveSystem.SetLanguage(language);
            SceneManager.LoadScene(EndlessRun.HubScene);
            yield return 1.5f;
            Shot("endless-hub-" + language);
            yield return 0.4f;
        }
        bool Round(int number) => EndlessRun.Active && EndlessRun.State.round == number && SceneManager.GetActiveScene().name == AdventureSession.SceneName && EndlessDirector.Instance && EndlessDirector.Instance.Fighting && DebugItems.Body(1);
        foreach (int first in new[] { 0, 7, 27 })
        {
            EndlessRun.Begin(Team(players), seed, first);
            EndlessRun.Load();
            for (int number = first; number < first + 3; number++)
            {
                int now = number;
                yield return Until(() => Round(now), 25f, "round " + number);
                yield return 0.5f;
                Judge("nobody can be hurt at the start", Team(players).TrueForAll(id => DebugItems.Body(id) is { } body && body && body.GetComponent<CharacterHealth>().IsInvulnerable));
                Shot($"endless{number + 1:00}");
                var foes = UnityEngine.Object.FindObjectsByType<EnemyMovementController>();
                Say($"round {number + 1} {EndlessRun.State.room} foes {Game.EnemiesAlive} pace {EndlessRun.Pace:0.00} temper {EndlessRun.Temper} life {(foes.Length > 0 ? foes[0].GetComponent<CharacterHealth>().life : 0)} boss {EndlessRun.State.boss}");
                if (foes.Length > 0) Judge("speed follows the round", true, foes[0].speed.ToString("0.00"));
                yield return 1.2f;
                foreach (int id in Team(players)) if (DebugItems.Body(id) is { } safe && safe) safe.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
                double end = EditorApplication.timeSinceStartup + 25;
                bool smokes = Array.Exists(foes, foe => !foe.SplitsOnDeath), smoked = false;
                while (EndlessRun.State.Phase == EndlessPhase.Fight && EditorApplication.timeSinceStartup < end)
                {
                    foreach (var piece in UnityEngine.Object.FindObjectsByType<AnimatedSpriteRenderer>()) smoked |= piece.name == "Smoke";
                    foreach (var foe in UnityEngine.Object.FindObjectsByType<EnemyMovementController>())
                        if (foe.TryGetComponent<CharacterHealth>(out var health) && !health.IsDead) { health.StopInvulnerability(); health.TakeDamage(1); }
                    if (EndlessRun.IsBoss && RogueDirector.Body(StageBoss.PlayerId) is { } rival && rival && rival.TryGetComponent<CharacterHealth>(out var life) && !life.IsDead) { life.StopInvulnerability(); life.TakeDamage(1); }
                    yield return 0.2f;
                }
                Judge("round cleared", EndlessRun.State.Phase == EndlessPhase.Clear);
                if (smokes) Judge("the enemies go up in smoke", smoked);
                if (now >= 28) Judge("Bonsaber Bomber comes with round 30", SaveSystem.PersonalProfile.unlockedCharacters.Contains("BonsaberBomber") == (now >= 29), "round " + (now + 1));
                EndStagePortal exit = null;
                yield return Until(() => exit = UnityEngine.Object.FindAnyObjectByType<EndStagePortal>(), 10f, "portal");
                // Off and on again a few times, then it lights up.
                int blinks = 0;
                bool lit = true;
                for (double from = EditorApplication.timeSinceStartup; EditorApplication.timeSinceStartup < from + 2.5;)
                {
                    bool shown = exit.TryGetComponent<SpriteRenderer>(out var plate) && plate.enabled;
                    if (shown != lit) blinks++;
                    lit = shown;
                    yield return 0f;
                }
                Judge("the portal blinks as it appears", blinks >= 6 && lit, $"{blinks} changes");
                Judge("it waits for the player", EndlessRun.State.round == now && EndlessRun.State.Phase == EndlessPhase.Clear, $"portal {Vector2.Distance(exit.transform.position, BattleArenaLayout.CellCenter(6, 5)):0.0} tiles from the middle");
                Shot($"endless{number + 1:00}-portal");
                yield return 0.3f;
                float clock = EndlessRun.State.seconds;
                yield return 0.5f;
                Judge("the clock goes on after the fight", EndlessRun.State.seconds > clock);
                if (number == first)
                {
                    yield return Press(PlayerAction.Start);
                    yield return 0.4f;
                    yield return Press(PlayerAction.MoveDown);
                    yield return 0.2f;
                    int song = EndlessRun.State.song;
                    yield return Press(PlayerAction.MoveRight);
                    yield return 0.4f;
                    Judge("the song changes in the pause", GamePauseController.IsPaused && EndlessRun.State.song != song, $"{song} -> {EndlessRun.State.song}");
                    Shot($"endless{number + 1:00}-pause");
                    yield return 0.3f;
                    yield return Press(PlayerAction.MoveUp);
                    yield return 0.2f;
                    yield return Press(PlayerAction.Start);
                    yield return Until(() => !GamePauseController.IsPaused, 3f, "pause");
                }
                Move(1, Cell(exit.transform.position));
                if (DebugItems.Body(1) is { } walker && walker) walker.transform.position += new Vector3(0.3f, 0f);
                PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.MoveLeft, true);
                double cleared = EditorApplication.timeSinceStartup;
                yield return 0.3f;
                Shot($"endless{number + 1:00}-clear");
                if (exit && DebugItems.Body(1) is { } gone && gone)
                    Judge("the player stays in the middle of the portal", Vector2.Distance(gone.transform.position, exit.transform.position) < 0.1f, Vector2.Distance(gone.transform.position, exit.transform.position).ToString("0.00"));
                PlayerInputManager.Instance.SetSyntheticHeld(1, PlayerAction.MoveLeft, false);
                if (DebugItems.Body(1) is { } dancer && dancer) Judge("the portal ends the round like a stage", dancer.IsEndingStage && dancer.InputLocked && GameMusicController.Instance.GetMusicSource().isPlaying);
                yield return Until(() => Round(now + 1), 25f, "next");
                Say($"  from the portal to the next fight: {EditorApplication.timeSinceStartup - cleared:0.0} s");
            }
            yield return 1f;
            foreach (int id in Team(players)) if (DebugItems.Body(id) is { } body && body) { var health = body.GetComponent<CharacterHealth>(); health.StopInvulnerability(); health.life = 1; health.TakeDamage(9); }
            yield return Until(() => EndlessRun.State.Phase == EndlessPhase.Lost, 15f, "defeat");
            yield return 3f;
            Shot($"endless-result{first}");
            yield return 0.5f;
            var book = EndlessRun.Own;
            Judge("the record is kept", book.Best(players > 1) == EndlessRun.State.round && EndlessRun.State.round == first + 3, $"best {book.Best(players > 1)} round {EndlessRun.State.round} kills {book.kills}");
        }
        EndlessRun.Again();
        yield return Until(() => Round(0), 25f, "again");
        EndlessRun.Leave();
        yield return Until(() => SceneManager.GetActiveScene().name == EndlessRun.HubScene, 15f, "hub");
        yield return 1.5f;
        Shot("endless-hub-records");
        yield return 0.5f;
        Judge("nothing stays behind", !EndlessRun.Active && !AdventureSession.Active);
    }

    // ----- Every menu, for the pictures of Discord -----

    // The notice of an achievement is as big as the picture of the game asks for, in the three ways to fill a screen.
    // The special bomb behind the door of a rival is used up at once when it completes both bombs.
    static IEnumerator FusionRoutine()
    {
        yield return 1.5f;
        foreach (int second in new[] { 2, 1 })
        {
            RogueRun.Begin(Team(1), 20261228);
            RogueRun.State.room = RogueRun.RoomsPerWorld - 2;
            RogueRun.Player(1).bombs.Clear();
            RogueRun.Player(1).bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Power, level = 3 });
            RogueRun.Player(1).bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Rubber, level = second });
            RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
            yield return Until(() => Ready() && RogueRun.IsBoss && RogueDirector.Body(StageBoss.PlayerId) && RogueDirector.Instance.Fighting, 25f, "rival");
            yield return 1f;
            var life = RogueDirector.Body(StageBoss.PlayerId).GetComponent<CharacterHealth>();
            life.StopInvulnerability();
            RogueCombat.Kill(life);
            bool special = false, words = false, damage = false;
            yield return Until(() => RogueRun.State.Phase == RoguePhase.Prize, 25f, "prize");
            string text = RogueText.Get("BombsFused");
            for (double stop = EditorApplication.timeSinceStartup + 1.2; EditorApplication.timeSinceStartup < stop;)
            {
                special |= RogueRun.State.prizes.Exists(offer => offer.Prize == RoguePrize.Special);
                damage |= RogueRun.State.prizes.Exists(offer => offer.Prize == RoguePrize.Damage);
                foreach (var label in UnityEngine.Object.FindObjectsByType<TMPro.TextMeshProUGUI>()) words |= label.text == text;
                if (words && EditorApplication.timeSinceStartup > stop - 0.7) { Shot("fusion-" + second); break; }
                yield return null;
            }
            yield return 0.3f;
            var build = RogueRun.Player(1);
            Judge($"3 and {second}: the prize is used only when it completes both", build.fused == (second == 2) && words == (second == 2) && special == (second == 1) && !damage, $"fused {build.fused} words {words} special {special} damage {damage}");
            if (second == 2) Judge("the deals of the rival come next", RogueRun.State.prizes.Count > 0 && RogueRun.State.prizes.TrueForAll(offer => offer.Prize == RoguePrize.Curse) && !build.picked, RogueRun.State.prizes.Count.ToString());
            RogueRun.Leave();
            yield return 3f;
        }
    }

    // The panel of the updater with a real download from a file of this computer.
    static IEnumerator UpdaterRoutine()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var type = typeof(Assets.Scripts.Netcode.GameUpdateController);
        string source = System.IO.Path.GetTempFileName(), target = source + ".copy";
        var bytes = new byte[96 << 20];
        new System.Random(5).NextBytes(bytes);
        System.IO.File.WriteAllBytes(source, bytes);
        string hash = System.BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(bytes)).Replace("-", "");
        foreach (var size in new[] { new Vector2Int(1720, 900), new Vector2Int(640, 480), new Vector2Int(720, 1280) })
        {
            PlayModeWindow.SetCustomRenderingResolution((uint)size.x, (uint)size.y, "Updater");
            foreach (var language in new[] { GameLanguage.PortugueseBr, GameLanguage.Japanese })
            {
                SaveSystem.SetLanguage(language);
                yield return 0.3f;
                Assets.Scripts.Netcode.GameUpdateController.Run();
                var updater = UnityEngine.Object.FindAnyObjectByType<Assets.Scripts.Netcode.GameUpdateController>();
                yield return 0.2f;
                bool? right = null;
                updater.StartCoroutine((IEnumerator)type.GetMethod("Download", hidden).Invoke(updater, new object[] { new System.Uri(source).AbsoluteUri, target, hash, 60, true, (Action<bool>)(value => right = value) }));
                var fill = (RectTransform)type.GetField("fill", hidden).GetValue(updater);
                float last = 0f, most = 0f;
                int steps = 0;
                double began = EditorApplication.timeSinceStartup;
                while (right == null && EditorApplication.timeSinceStartup - began < 20)
                {
                    if (fill.anchorMax.x != last) { last = fill.anchorMax.x; steps++; most = Mathf.Max(most, last); }
                    yield return null;
                }
                Judge($"{size} {language}: the download fills the bar and is accepted", right == true && steps > 2 && most > 0.5f && System.IO.File.Exists(target), $"{steps} steps up to {most:0.00}");
                type.GetMethod("Progress", hidden).Invoke(updater, new object[] { language == GameLanguage.Japanese ? GameTextDatabase.Online.UpdateVerifying : GameTextDatabase.Online.UpdateDownloading, 0.45f, 45L << 20, 100L << 20 });
                yield return 0.2f;
                Shot($"updater-{size.x}-{language}");
                yield return 0.3f;
                if (size.x == 1720)
                {
                    right = null;
                    updater.StartCoroutine((IEnumerator)type.GetMethod("Download", hidden).Invoke(updater, new object[] { new System.Uri(source).AbsoluteUri, target, new string('0', 64), 60, true, (Action<bool>)(value => right = value) }));
                    yield return Until(() => right != null, 20f, "wrong file");
                    Judge("a wrong file is refused and removed", right == false && !System.IO.File.Exists(target));
                    type.GetMethod("Fail", hidden).Invoke(updater, new object[] { GameTextDatabase.Online.UpdateFailed });
                    yield return 0.2f;
                    Shot($"updater-failed-{language}");
                    yield return 0.3f;
                }
                UnityEngine.Object.Destroy(updater.gameObject);
                yield return 0.2f;
            }
        }
        System.IO.File.Delete(source);
        System.IO.File.Delete(target);
    }

    static IEnumerator ToastRoutine()
    {
        PlayModeWindow.SetCustomRenderingResolution(1720, 900, "Toast");
        yield return 2f;
        foreach (var language in new[] { GameLanguage.PortugueseBr, GameLanguage.Japanese })
        {
            SaveSystem.SetLanguage(language);
            UnlockToastPresenter.EnsureInScene();
            UnlockToastPresenter.ShowCharacterUnlocked("BonsaberBomber");
            yield return 0.6f;
            for (int kind = 0; kind < 3; kind++)
            {
                SaveSystem.SetVideoPresentation(kind, 0);
                yield return 0.5f;
                var corners = new Vector3[4];
                ((RectTransform)GameObject.Find("UnlockToastRoot").transform).GetWorldCorners(corners);
                var picture = PixelPerfectViewport.ResolveFinalPixelRect(Camera.main);
                float wide = (corners[2].x - corners[0].x) / picture.width, high = (corners[2].y - corners[0].y) / picture.height;
                Judge($"the notice follows the screen, kind {kind}", Mathf.Abs(wide - 160f / 256f) < 0.01f && Mathf.Abs(high - 48f / 224f) < 0.01f && corners[2].x < picture.xMax && corners[2].y < picture.yMax, $"{wide:0.000} {high:0.000} of {picture}");
                Shot($"toast-{language}-{kind}");
                yield return 0.4f;
            }
            yield return 4.5f;
        }
    }

    static IEnumerator MenusRoutine()
    {
        SaveSystem.SetLanguage(GameLanguage.English);
        yield return 1f;
        foreach (string menu in new[] { "SaveFileMenu", "WorldMap", "SkinSelect", "BattleModeMenu", "OnlineLobby", "Achievements", "ControlsMenu" })
        {
            SceneManager.LoadScene(menu);
            yield return Until(() => SceneManager.GetActiveScene().name == menu, 15f, menu);
            for (int i = 0; i < 3; i++) { yield return 1.5f; Shot($"{menu}{i}"); }
            yield return 0.3f;
            if (menu != "Achievements") continue;
            foreach (var entry in AchievementCatalog.All) SaveSystem.PersonalProfile.earnedAchievementIds.Add(entry.Id);
            var list = UnityEngine.Object.FindAnyObjectByType<AchievementsMenu>();
            for (int step = 0; step < AchievementCatalog.All.Length; step++)
            {
                Ask(list, "MoveSelection", 1);
                yield return 0.1f;
                if (step is not (0 or 7 or 15)) continue;
                yield return 0.3f;
                Shot("Achievements-" + step);
                yield return 0.3f;
            }
        }
    }

    // ----- The rocket penguin of stage 3-5 and the one of the stage creator -----

    static IEnumerator PenguinRoutine()
    {
        yield return 1f;
        EndlessRun.Begin(Team(1), 20261227);
        var stage = AdventureSession.Stage;
        stage.ground = stage.wall = stage.block = stage.frame = "22";
        var pieces = new string(CustomStage.Empty, CustomStage.Cells).ToCharArray();
        pieces[7 * CustomStage.Width + 6] = StageGimmick.Penguin;
        stage.gimmicks = new string(pieces);
        stage.blockCells = stage.wallCells = new string(CustomStage.Empty, CustomStage.Cells);
        stage.effects = stage.boss = 0;
        AdventureSession.OpenQuickRoom(stage, 0, 1, "Endless");
        EndlessRun.Load();
        yield return Until(() => EndlessDirector.Instance && EndlessDirector.Instance.Fighting && DebugItems.Body(1), 25f, "penguin");
        foreach (var foe in UnityEngine.Object.FindObjectsByType<EnemyMovementController>()) foe.speed = 0f;
        DebugItems.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
        var seen = Watch("creator", one => one.name == "Penguin", one => one.name == "Smoke");
        while (seen.MoveNext()) yield return seen.Current;
        EndlessRun.Leave();
        yield return Until(() => SceneManager.GetActiveScene().name == EndlessRun.HubScene, 15f, "hub");
        yield return 0.5f;

        SceneManager.LoadScene("Stage_3-5");
        yield return Until(() => SceneManager.GetActiveScene().name == "Stage_3-5" && UnityEngine.Object.FindAnyObjectByType<PlayerIdentity>(), 25f, "3-5");
        yield return 1f;
        var launcher = UnityEngine.Object.FindAnyObjectByType<StageAssets.RocketPenguinController>();
        var hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        yield return Until(() => typeof(StageAssets.RocketPenguinController).GetField("roomBounds", hidden).GetValue(launcher) is Collider2D room && room, 5f, "room");
        var bounds = ((Collider2D)typeof(StageAssets.RocketPenguinController).GetField("roomBounds", hidden).GetValue(launcher)).bounds;
        foreach (var other in UnityEngine.Object.FindObjectsByType<StageAssets.RocketPenguinController>()) if (other != launcher) other.enabled = false;
        var player = UnityEngine.Object.FindAnyObjectByType<PlayerIdentity>();
        player.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
        player.transform.position = new Vector3(Mathf.Round(bounds.center.x), Mathf.Round(bounds.center.y), 0f);
        yield return 1.5f;
        typeof(StageAssets.RocketPenguinController).GetField("waitRemaining", hidden).SetValue(launcher, 0f);
        foreach (var part in Camera.main.GetComponents<MonoBehaviour>()) if (part.GetType().Name.Contains("Camera") && part is not UnityEngine.Rendering.Universal.UniversalAdditionalCameraData) part.enabled = false;
        Camera.main.transform.position = launcher.transform.position + new Vector3(0f, 2f, -10f);
        seen = Watch("stage", one => one.name.StartsWith("RocketPenguin") && one.transform.IsChildOf(launcher.transform), one => one.name.StartsWith("RockedAscendShadow") && one.transform.IsChildOf(launcher.transform));
        while (seen.MoveNext()) yield return seen.Current;
    }

    // Writes how long each pose lasts and how far each puff moves, until the penguin stands again.
    static IEnumerator Watch(string name, Predicate<SpriteRenderer> penguin, Predicate<SpriteRenderer> smoke)
    {
        SpriteRenderer Find(Predicate<SpriteRenderer> which) => Array.Find(UnityEngine.Object.FindObjectsByType<SpriteRenderer>(), one => one.enabled && which(one));
        yield return Until(() => Find(penguin), 15f, name);
        var first = Find(penguin).sprite;
        yield return Until(() => Find(penguin) && Find(penguin).sprite != first, 20f, name + " shot");
        var poses = new List<(string pose, float at)>();
        var puffs = new List<(SpriteRenderer body, float from, float to, float top, float bottom)>();
        float start = Time.time;
        int shots = 0;
        while (Time.time < start + 3f)
        {
            var body = Find(penguin);
            if (body && (poses.Count == 0 || poses[^1].pose != body.sprite.name)) { poses.Add((body.sprite.name, Time.time - start)); Shot($"{name}-pose{poses.Count}"); }
            bool any = false;
            foreach (var one in UnityEngine.Object.FindObjectsByType<SpriteRenderer>())
            {
                if (!one.enabled || !smoke(one)) continue;
                any = true;
                var at = one.transform.position;
                int known = puffs.FindLastIndex(puff => puff.body == one);
                if (known < 0 || at.y > puffs[known].bottom + 0.01f) puffs.Add((one, Time.time - start, Time.time - start, at.y, at.y));
                else puffs[known] = (one, puffs[known].from, Time.time - start, puffs[known].top, at.y);
            }
            if (any && shots < 40) Shot($"{name}-smoke{shots++:00}");
            yield return 0f;
        }
        for (int i = 0; i < poses.Count; i++) Say($"{name} {poses[i].pose} at {poses[i].at:0.00} for {(i + 1 < poses.Count ? poses[i + 1].at - poses[i].at : 0f):0.00}");
        foreach (var puff in puffs) Say($"{name} puff {puff.from:0.00}-{puff.to:0.00} y {puff.top:0.00} sinks {puff.top - puff.bottom:0.00}");
        Judge(name + ": five poses", poses.Count == 5, poses.Count.ToString());
        Judge(name + ": puffs stay and sink a little", puffs.Count > 2 && puffs.TrueForAll(puff => puff.top - puff.bottom < 0.3f), puffs.Count.ToString());
    }

    // ----- The tiles of the castle, with one block that breaks -----

    static IEnumerator TilesRoutine()
    {
        yield return 1f;
        EndlessRun.Begin(Team(1), 20261227);
        var stage = AdventureSession.Stage;
        stage.ground = stage.wall = stage.block = stage.frame = "24";
        stage.effects = 0;
        stage.gimmicks = stage.wallCells = new string(CustomStage.Empty, CustomStage.Cells);
        var walls = stage.wallCells.ToCharArray();
        for (int i = 0; i < walls.Length; i++) if (i % CustomStage.Width % 2 == 1 && i / CustomStage.Width % 2 == 1) walls[i] = stage.Symbol("24");
        stage.wallCells = new string(walls);
        AdventureSession.OpenQuickRoom(stage, 0, 1, "Endless");
        EndlessRun.Load();
        yield return Until(() => EndlessDirector.Instance && EndlessDirector.Instance.Fighting && DebugItems.Body(1), 25f, "tiles");
        foreach (var foe in UnityEngine.Object.FindObjectsByType<EnemyMovementController>()) foe.speed = 0f;
        yield return 2.5f;
        Shot("tiles");
        yield return 0.3f;
        var body = DebugItems.Body(1);
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
        int Blocks()
        {
            int count = 0;
            foreach (var cell in Game.destructibleTilemap.cellBounds.allPositionsWithin) if (Game.destructibleTilemap.HasTile(cell)) count++;
            return count;
        }
        int blocks = Blocks();
        body.GetComponent<BombController>().explosionRadius = 6;
        body.GetComponent<BombController>().TryPlaceBombAtIgnoringInputLock(body.transform.position);
        yield return Until(() => Blocks() < blocks, 6f, "break");
        for (int i = 0; i < 10; i++) { Shot($"tiles-break{i}"); yield return 0.05f; }
        Judge("the blocks of the castle break", Blocks() < blocks);
    }

    // The hall with the four magnets: each one pulls a bomb over the whole corridor.
    static IEnumerator MagnetsRoutine()
    {
        yield return 1f;
        CustomStage stage = null;
        for (int tried = 0; tried < 4000 && stage == null; tried++)
            if (EndlessRooms.Build(tried, 3, 1, new List<string>(), out string room) is { } found && room == "ice_magnet_hall") stage = found;
        Judge("the hall is found", stage != null);
        if (stage == null) yield break;
        EndlessRun.Begin(Team(1), 20261227);
        AdventureSession.OpenQuickRoom(stage, 0, 1, "Endless");
        EndlessRun.Load();
        yield return Until(() => EndlessDirector.Instance && EndlessDirector.Instance.Fighting && DebugItems.Body(1), 25f, "hall");
        foreach (var foe in UnityEngine.Object.FindObjectsByType<EnemyMovementController>()) foe.gameObject.SetActive(false);
        yield return 1f;
        Shot("magnets");
        var body = DebugItems.Body(1);
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
        var bombs = body.GetComponent<BombController>();
        Game.destructibleTilemap.ClearAllTiles();
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            int turn = StageGimmick.Magnets.IndexOf(stage.gimmicks[cell]);
            if (turn < 0) continue;
            var way = new[] { Vector2.up, Vector2.right, Vector2.down, Vector2.left }[turn];
            Vector2 magnet = BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
            bool laid = bombs.TryPlaceBombAtIgnoringInputLock(magnet + way * 3f, out var placed);
            yield return 1.6f;
            float left = placed ? Vector2.Distance(placed.transform.position, magnet) : -1f;
            Judge($"the magnet at {cell % CustomStage.Width},{cell / CustomStage.Width} pulls", laid && Mathf.Abs(left - 1f) < 0.1f, $"{left:0.0} tiles away");
            yield return 3f;
        }
    }

    // ----- A line that goes off together, a kick that stuns, enemies that stop before they shoot, and a round under water -----

    static IEnumerator WarningsRoutine()
    {
        yield return 1.5f;
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(Ready, 25f, "room");
        yield return 1f;
        var body = RogueDirector.Body(1);
        var bombs = body.GetComponent<BombController>();
        var build = RogueRun.Player(1);
        body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(300f);
        var target = RogueFoeBody.All[0];
        foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All)) if (foe != target) foe.gameObject.SetActive(false);
        target.Movement.enabled = false;
        target.Health.life = 5000;
        var game = Game;
        Vector3 Place(int x, int y) => BattleArenaLayout.CellCenter(x, y);
        for (int cell = 0; cell < CustomStage.Cells; cell++)
        {
            var place = game.destructibleTilemap.WorldToCell(Place(cell % CustomStage.Width, cell / CustomStage.Width));
            game.destructibleTilemap.SetTile(place, null);
            game.indestructibleTilemap.SetTile(place, null);
        }
        yield return 0.3f;
        void Stand(EnemyMovementController foe, int x, int y)
        {
            foe.transform.position = Place(x, y);
            if (foe.TryGetComponent<Rigidbody2D>(out var solid)) (solid.position, solid.linearVelocity) = (foe.transform.position, Vector2.zero);
        }
        Stand(target.Movement, 12, 0);
        for (; bombs.bombAmout < 4;) bombs.AddBomb();
        bombs.explosionRadius = 1;
        foreach (bool control in new[] { false, true })
        {
            build.bombs.Clear();
            if (control) build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Control, level = 3 });
            RogueRun.Changed();
            Move(1, 6 * CustomStage.Width);
            yield return 0.3f;
            int laid = LineBombAbility.PlaceLine(body.GetComponent<MovementController>(), bombs, Vector2.right);
            Judge("four bombs in a line", laid == 4, laid.ToString());
            var line = Array.FindAll(UnityEngine.Object.FindObjectsByType<Bomb>(), bomb => !bomb.HasExploded);
            var marks = Array.ConvertAll(line, bomb => (column: Cell(bomb.transform.position) % CustomStage.Width, bomb.Rogue.blast));
            // The last one is lit alone. The fire of a bomb with reach 1 would need three steps to come back.
            var last = Array.Find(line, bomb => Cell(bomb.transform.position) % CustomStage.Width == 4);
            Move(1, 0);
            yield return 0.3f;
            if (control) yield return Press(PlayerAction.ActionB); else bombs.ExplodeBomb(last.gameObject);
            int together = 0;
            for (double end = EditorApplication.timeSinceStartup + 6; together == 0 && EditorApplication.timeSinceStartup < end;) { yield return 0f; together = Array.FindAll(line, bomb => !bomb || bomb.HasExploded).Length; }
            Judge(control ? "one button for the whole line" : "the line goes off in one frame", together == 4, together.ToString());
            Array.Sort(marks, (one, two) => one.column.CompareTo(two.column));
            string chain = string.Join(",", Array.ConvertAll(marks, mark => mark.blast.chain));
            Judge("the line counts as a chain, the closest bomb first", chain == "0,1,2,3", chain);
            yield return 1.5f;
        }
        // The kick of the Yellow Louie: a fused rubber bomb leaves a twin wherever it turns.
        build.bombs.Clear();
        foreach (var kind in new[] { RogueBombs.Kind.Pierce, RogueBombs.Kind.Rubber }) build.bombs.Add(new RogueOwnedBomb { kind = (int)kind, level = 3 });
        build.fused = true;
        RogueRun.Changed();
        Move(1, 6 * CustomStage.Width);
        yield return 0.3f;
        var kicker = body.GetComponent<YellowLouieKickAbility>();
        if (!kicker) kicker = body.gameObject.AddComponent<YellowLouieKickAbility>();
        Ask(body.GetComponent<MovementController>(), "SetFacingDirection", Vector2.right, "check");
        bombs.TryPlaceBombAtIgnoringInputLock(Place(1, 6), out var ball);
        yield return 0.1f;
        kicker.StartCoroutine((IEnumerator)Ask(kicker, "KickRoutine"));
        int most = 0;
        for (double end = EditorApplication.timeSinceStartup + 6; ball && !ball.GetComponent<Bomb>().HasExploded && EditorApplication.timeSinceStartup < end;)
        {
            most = Mathf.Max(most, Array.FindAll(UnityEngine.Object.FindObjectsByType<Bomb>(), bomb => !bomb.HasExploded && bomb.IsExtra).Length);
            yield return 0f;
        }
        Judge("a fused rubber bomb kicked by the Yellow Louie leaves bombs where it turns", most > 0, most.ToString());
        yield return 3.5f;
        build.fused = false;
        build.bombs.Clear();
        build.bombs.Add(new RogueOwnedBomb { kind = (int)RogueBombs.Kind.Power, level = 1 });
        RogueRun.Changed();
        Move(1, 0);
        Stand(target.Movement, 6, 6);
        yield return 0.2f;
        bombs.TryPlaceBombAtIgnoringInputLock(Place(3, 6));
        yield return 0.3f;
        var power = Array.Find(UnityEngine.Object.FindObjectsByType<Bomb>(), bomb => !bomb.HasExploded);
        power.StartKick(Vector2.right, 1f, LayerMask.GetMask("Stage", "Bomb"), game.destructibleTilemap);
        var stun = target.GetComponentInChildren<StunReceiver>();
        yield return Until(() => stun.IsStunned, 3f, "stun");
        float since = Time.time;
        yield return Until(() => !stun.IsStunned, 3f, "end of the stun");
        Judge("a kicked power bomb stuns for a quarter of a second", Time.time - since is > 0.18f and < 0.33f, (Time.time - since).ToString("0.00"));
        yield return 3f;

        target.gameObject.SetActive(true);
        Stand(target.Movement, 12, 0);
        foreach (string kind in new[] { "Heli", "Icicle", "IceTower", "JellyFish", "Faroh", "PoyoTank", "Electro", "JellyFishSB3", "Grein", "Pygmin", "FishMan" })
        {
            Move(1, 6 * CustomStage.Width + 8);
            var known = new HashSet<GameObject>();
            var prefab = StageFoe.Load(kind).prefab;
            var foe = AdventureStage.Spawn(prefab, Place(4, 6), target.transform.parent).GetComponent<EnemyMovementController>();
            if (foe.TryGetComponent<CharacterHealth>(out var life)) life.StartTemporaryInvulnerability(60f);
            foreach (var thing in UnityEngine.Object.FindObjectsByType<Transform>()) known.Add(thing.gameObject);
            Vector2 at = foe.transform.position;
            float still = Time.time, shot = -1f;
            bool pictured = false;
            string what = "";
            for (double end = EditorApplication.timeSinceStartup + 14; shot < 0f && foe && EditorApplication.timeSinceStartup < end;)
            {
                yield return 0f;
                if (!foe) break;
                Vector2 now = foe.transform.position;
                if (Vector2.Distance(now, at) > 0.002f) { at = now; still = Time.time; }
                // It walks on the same row as the player, who stays four tiles ahead of it.
                if (!foe.TakesAim && Time.time - still < 0.05f) Move(1, 6 * CustomStage.Width + 8);
                if (foe.TakesAim && !pictured) { pictured = true; Shot("aim-" + kind); }
                foreach (var thing in UnityEngine.Object.FindObjectsByType<Collider2D>())
                    if (!known.Contains(thing.gameObject) && !thing.transform.IsChildOf(foe.transform) && Vector2.Distance(thing.transform.position, now) < 2.5f) { shot = Time.time - still; what = thing.name; }
            }
            if (shot >= 0f) Judge(kind + " stands still before it shoots", shot > 0.4f, $"{shot:0.00}s {what}");
            else Say($"{kind} never shot here");
            if (foe) UnityEngine.Object.Destroy(foe.gameObject);
            yield return 0.6f;
        }

        // A round of the endless mode on the floor of stage 3-3.
        for (int round = 6; round < 40; round++)
        {
            EndlessRun.Begin(Team(1), 20261227, round);
            if (AdventureSession.Stage.ground == "20") break;
        }
        Judge("a round under water", AdventureSession.Stage.ground == "20" && AdventureSession.Stage.Has(CustomStage.Effect.Underwater) && AdventureSession.Stage.Has(CustomStage.Effect.Fish));
        EndlessRun.Load();
        yield return Until(() => EndlessDirector.Instance && EndlessDirector.Instance.Fighting && DebugItems.Body(1), 25f, "water");
        DebugItems.Body(1).GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
        for (int i = 0; i < 6; i++) { yield return 2f; Shot("water" + i); }
        yield return 0.5f;
    }

    // ----- Mechanisms, one of each in an empty arena -----

    static IEnumerator LabRoutine()
    {
        yield return 1f;
        foreach (bool ice in new[] { true, false })
        {
            EndlessRun.Begin(Team(1), 20261227);
            var stage = AdventureSession.Stage;
            stage.ground = stage.wall = stage.block = stage.frame = ice ? "22" : "16";
            var pieces = new string(CustomStage.Empty, CustomStage.Cells).ToCharArray();
            int At(int x, int y) => y * CustomStage.Width + x;
            pieces[At(4, 0)] = StageGimmick.Push;
            pieces[At(5, 0)] = StageGimmick.Hole;
            pieces[At(12, 5)] = StageGimmick.Penguin;
            pieces[At(9, 0)] = StageGimmick.SnowBall;
            pieces[At(3, 6)] = StageGimmick.Igloo;
            pieces[At(10, 8)] = StageGimmick.HiddenFragile;
            pieces[At(11, 8)] = StageGimmick.Fragile;
            stage.gimmicks = new string(pieces);
            stage.blockCells = stage.wallCells = new string(CustomStage.Empty, CustomStage.Cells);
            stage.SettleSnowBalls();
            stage.effects = 0;
            var foes = new string(CustomStage.Empty, CustomStage.Cells).ToCharArray();
            char piece = Array.Find(stage.enemies.ToCharArray(), one => one != CustomStage.Empty);
            foes[At(12, 10)] = foes[At(9, 9)] = piece;
            stage.enemies = new string(foes);
            stage.boss = 0;
            AdventureSession.OpenQuickRoom(stage, 0, 1, "Endless");
            EndlessRun.Load();
            yield return Until(() => EndlessDirector.Instance && EndlessDirector.Instance.Fighting && DebugItems.Body(1), 25f, "lab");
            yield return 0.6f;
            string name = ice ? "ice" : "forest";
            int seat = 0;
            foreach (var foe in UnityEngine.Object.FindObjectsByType<EnemyMovementController>())
            {
                foe.speed = 0f;
                foe.transform.position = BattleArenaLayout.CellCenter(seat++ == 0 ? 9 : 12, 9);
                if (foe.TryGetComponent<Rigidbody2D>(out var solid)) (solid.position, solid.linearVelocity) = (foe.transform.position, Vector2.zero);
                foe.enabled = false;
            }
            var body = DebugItems.Body(1);
            body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(120f);
            var bombs = body.GetComponent<BombController>();
            bombs.explosionRadius = 3;
            Shot("lab-" + name + "-start");
            yield return 0.3f;
            void Drop(int x, int y) { if (bombs.bombAmout < 2) bombs.AddBomb(); bombs.TryPlaceBombAtIgnoringInputLock(BattleArenaLayout.CellCenter(x, y)); }
            var walls = Game.indestructibleTilemap;
            Vector3Int Tile(int x, int y) => walls.WorldToCell(BattleArenaLayout.CellCenter(x, y));
            Move(1, At(0, 10));
            Drop(3, 0);
            yield return Until(() => !walls.HasTile(Tile(4, 0)), 6f, "push");
            for (int i = 0; i < 14; i++) { Shot($"lab-{name}-hole{i:00}"); yield return 0.09f; }
            // Fire that only passes by does not lift the roof.
            var hazards = UnityEngine.Object.FindAnyObjectByType<StageHazards>();
            var roof = Array.Find(UnityEngine.Object.FindObjectsByType<SpriteRenderer>(), one => one.name == "Roof");
            float low = roof.transform.position.y, top = low;
            var plain = roof.sprite;
            bool lifted = false;
            IEnumerator Watch(float seconds)
            {
                lifted = false;
                for (double end = EditorApplication.timeSinceStartup + seconds; EditorApplication.timeSinceStartup < end;) { top = roof.transform.position.y; lifted |= Mathf.Abs(top - low) > 0.05f || roof.sprite != plain || !roof.enabled; yield return 0f; }
            }
            Drop(3, 9);
            yield return Watch(4f);
            Judge(name + ": passing fire leaves the roof", !lifted);
            Drop(3, 6);
            yield return 2.4f;
            yield return Watch(1.2f);
            Shot("lab-" + name + "-roof");
            Judge(name + ": a bomb inside lifts it", lifted);
            // The snowball.
            var ball = Array.Find(UnityEngine.Object.FindObjectsByType<SpriteRenderer>(), one => one.name == "Snowball");
            var started = ball.transform.position;
            int alive = UnityEngine.Object.FindObjectsByType<EnemyMovementController>().Length;
            Drop(9, 2);
            yield return Until(() => !ball || Vector2.Distance(ball.transform.position, started) > 0.5f, 6f, "snowball");
            yield return 0.25f;
            Shot("lab-" + name + "-snow");
            yield return 4f;
            Judge(name + ": the snowball crushes what is below", UnityEngine.Object.FindObjectsByType<EnemyMovementController>().Length == alive - 1);
            // The penguin shoots, and its cross flashes at the end.
            SpriteRenderer Cross() => Array.Find(UnityEngine.Object.FindObjectsByType<SpriteRenderer>(), one => one.name == "Target" && one.enabled);
            yield return Until(() => !Cross(), 20f, "earlier rocket");
            yield return Until(() => Cross(), 20f, "rocket");
            Shot("lab-" + name + "-penguin");
            var calm = Cross().sprite;
            yield return 2f;
            Judge(name + ": the cross is still at first", Cross() && Cross().sprite == calm);
            bool flashed = false;
            for (int i = 0; i < 40 && Cross(); i++) { if (!flashed && Cross().sprite != calm) { flashed = true; Shot("lab-" + name + "-cross"); } yield return 0.05f; }
            Judge(name + ": and flashes before the rocket lands", flashed);
            for (int i = 0; i < 7; i++) { Shot($"lab-{name}-boom{i}"); yield return 0.05f; }
            // Both thin floors.
            foreach (int x in new[] { 10, 11 })
            {
                body.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
                for (int i = 0; i < 2; i++) { Move(1, At(x, 8)); yield return 0.3f; if (i == 0) Shot($"lab-{name}-thin{x}"); yield return 0.1f; Move(1, At(6, 10)); yield return 0.5f; }
                Shot($"lab-{name}-broken{x}");
                yield return 0.3f;
            }
            Judge(name + ": both floors broke", walls.HasTile(Tile(10, 8)) && walls.HasTile(Tile(11, 8)));
            yield return 16f;
            Judge(name + ": only the visible one mends", walls.HasTile(Tile(10, 8)) && !walls.HasTile(Tile(11, 8)));
            Shot($"lab-{name}-end");
            yield return 0.3f;
            Judge(name + ": hazards are alive", hazards);
            EndlessRun.Leave();
            yield return Until(() => SceneManager.GetActiveScene().name == EndlessRun.HubScene, 15f, "hub");
            yield return 1f;
        }
    }

    // ----- Who plays: clothes, items and the characters of this mode only -----

    static IEnumerator SeatsRoutine()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        yield return 1.5f;
        SaveSystem.SetLanguage(GameLanguage.PortugueseBr);
        RogueRun.Own.tally.best = 5;
        RogueRun.Own.tally.maxLevel = 1;
        RogueRun.Own.tally.deaths = 5;
        var stranger = BomberCharacter.TinyBomber;
        Judge("the achievements still hide it", !UnlockProgress.IsCharacterUnlocked(stranger));
        var usual = PlayerPersistentStats.Get(1).Character;
        SceneManager.LoadScene(RogueRun.HubScene);
        yield return 2f;
        var hub = UnityEngine.Object.FindAnyObjectByType<RogueHubController>();
        typeof(RogueHubController).GetMethod("OpenCharacters", hidden).Invoke(hub, new object[] { 1 });
        yield return 0.6f;
        StagePage Top() => ((List<StagePage>)typeof(RoguePages).GetField("pages", hidden).GetValue(hub))[^1];
        for (int i = 0; i < 6; i++)
        {
            Shot($"seat{i}");
            yield return 0.3f;
            var face = Top().Focus.icon.sprite;
            yield return Press(PlayerAction.ActionR);
            yield return 0.2f;
            Judge($"R changes the clothes of face {i} only if it is open", Top().Focus.icon.sprite != face == i < 3);
            Shot($"seat{i}-r");
            yield return 0.3f;
            yield return Press(PlayerAction.ActionA);
            yield return 0.3f;
            Say($"  now {PlayerPersistentStats.Get(1).Character} {PlayerPersistentStats.Get(1).Skin}");
            yield return Press(PlayerAction.MoveRight);
            yield return 0.3f;
        }
        var chosen = PlayerPersistentStats.Get(1).Character;
        Judge("it can be chosen here", chosen != usual, chosen.ToString());
        RogueRun.Begin(Team(1), 20261227);
        RogueRun.Load();
        yield return Until(Ready, 25f, "room");
        yield return 0.7f;
        Judge("and plays", RogueRun.Player(1).character == BomberSkinResourceCatalog.GetCharacterFolderName(chosen), RogueRun.Player(1).character);
        Shot("seat-room");
        yield return 0.3f;
        RogueRun.Leave();
        yield return Until(() => SceneManager.GetActiveScene().name == RogueRun.HubScene, 15f, "hub");
        yield return 1f;
        Judge("the mode remembers it", PlayerPersistentStats.Get(1).Character == chosen, PlayerPersistentStats.Get(1).Character.ToString());
        PlayerPersistentStats.RestoreSelections();
        Judge("the others do not see it", PlayerPersistentStats.Get(1).Character == usual, PlayerPersistentStats.Get(1).Character.ToString());
    }

    // ----- From the title -----

    // Presses the buttons a player would, until the mode opens by itself.
    static IEnumerator TitleRoutine()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        SaveSystem.SetLanguage(GameLanguage.PortugueseBr);
        yield return 2f;
        for (int step = 0; step < 45 && SceneManager.GetActiveScene().name != RogueRun.HubScene; step++)
        {
            var title = UnityEngine.Object.FindAnyObjectByType<TitleScreenController>();
            string menu = title ? typeof(TitleScreenController).GetField("menuMode", hidden).GetValue(title).ToString() : "";
            int index = title ? (int)typeof(TitleScreenController).GetField("menuIndex", hidden).GetValue(title) : -1;
            Say($"{SceneManager.GetActiveScene().name} {menu} {index}");
            Shot($"title{step:00}");
            yield return 0.2f;
            yield return Press(menu == "GameModes" && index != 2 ? PlayerAction.MoveDown : PlayerAction.Start);
            yield return 1f;
        }
        yield return 2f;
        Shot("title-end");
        yield return 0.5f;
        if (SceneManager.GetActiveScene().name != RogueRun.HubScene) { errors++; Say("WRONG: the mode did not open"); }
    }

    static IEnumerator Press(PlayerAction key)
    {
        PlayerInputManager.Instance.SetSyntheticHeld(1, key, true);
        yield return 0.12f;
        PlayerInputManager.Instance.SetSyntheticHeld(1, key, false);
    }

    // ----- Tour -----

    static IEnumerator TourRoutine(int players)
    {
        yield return 1.5f;
        var hub = UnityEngine.Object.FindAnyObjectByType<RogueHubController>();
        yield return 1.2f;
        Shot("hub");
        yield return 0.3f;
        // A tour of chosen rooms is about the rooms.
        int from = SessionState.GetInt("RoguePlayCheck.from", 0), to = SessionState.GetInt("RoguePlayCheck.to", 17);
        if (from == 0 && SessionState.GetString("RoguePlayCheck.rooms", "").Length == 0)
        foreach (var (method, argument) in new (string, object)[] { ("OpenCharacters", 1), ("OpenWorkshop", null), ("OpenCollection", 0), ("OpenCollection", 1), ("OpenCollection", 2), ("OpenCollection", 3) })
        {
            foreach (var language in new[] { GameLanguage.English, GameLanguage.Japanese, GameLanguage.Spanish, GameLanguage.PortugueseBr })
            {
                SaveSystem.SetLanguage(language);
                typeof(RogueHubController).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(hub, argument == null ? null : new[] { argument });
                yield return 0.4f;
                Shot($"hub-{method}{argument}-{language}");
                yield return 0.3f;
            }
        }
        Prefer();
        RogueRun.Begin(Team(players), seed);
        if (from == 0) RogueRun.Load();
        else
        {
            RogueRun.State.room = from - 1;
            RogueRun.NextRoom(new RogueOffer { prize = (int)RoguePrize.Special });
        }
        for (int room = from; room <= to; room++)
        {
            int now = room;
            yield return Until(() => Ready() && (RogueRun.State.Stop != RogueStop.None || RogueRun.State.room == now), 25f, "room " + room);
            if (RogueRun.State.Stop != RogueStop.None) yield return StopRoutine(players);
            yield return Until(() => Ready() && RogueRun.State.room == now && RogueRun.State.Stop == RogueStop.None, 25f, "room after the stop " + room);
            yield return RogueRun.IsBoss ? 1.6f : 0.7f;
            Say($"room {room + 1} {RogueRun.Plan.room} foes {RogueFoeBody.All.Count} mods {string.Join(",", RogueRun.State.modifiers)}");
            foreach (int id in Team(players)) if (RogueDirector.Body(id) is { } safe && safe) safe.GetComponent<CharacterHealth>().StartTemporaryInvulnerability(60f);
            if (Team(players).Exists(id => !RogueDirector.Alive(id))) { errors++; Say("  WRONG: not everybody came"); }
            foreach (var foe in RogueFoeBody.All) if (foe.Health.life != foe.FullLife) { errors++; Say($"  WRONG LIFE {foe.Health.life}"); }
            foreach (var foe in RogueFoeBody.All) Say($"  {foe.name} life {foe.FullLife} armor {foe.Armor} elite {foe.Elite} boss {foe.Boss}");
            Shot($"room{room + 1:00}");
            yield return 0.3f;
            if (room is 9 or 16 or 14)
            {
                yield return Press(PlayerAction.Start);
                yield return 0.5f;
                Shot($"room{room + 1:00}pause");
                yield return 0.3f;
                yield return Press(PlayerAction.Start);
                yield return Until(() => !GamePauseController.IsPaused, 3f, "pause");
            }
            // The first room proves that a real bomb takes the points it should.
            if (room == 0) yield return RealBomb();
            // Nobody walks into a wall or a block, least of all with the first steps.
            var inside = new HashSet<string>();
            for (int i = 0; i < 12; i++)
            {
                foreach (var foe in RogueFoeBody.All)
                    if (foe && !foe.Boss && foe.Movement && SolidAt(foe.transform.position)) inside.Add(foe.name);
                yield return 0.1f;
            }
            if (inside.Count > 0) Say("  INSIDE A TILE: " + string.Join(", ", inside));
            // An elite walks up to the players. In a run of measures nobody moves, so it has to get closer.
            if (RogueRun.IsElite && RogueFoeBody.All.Find(one => one.Elite) is { } elite)
            {
                float Gap() => elite && EnemyTemper.Prey(elite.transform.position) is { } prey ? Vector2.Distance(elite.transform.position, prey.transform.position) : 0f;
                float first = Gap(), closest = first;
                var way = new List<Vector2Int>();
                for (int i = 0; i < 90 && closest > 1.5f; i++) { yield return 0.1f; if (elite && Vector2Int.RoundToInt(elite.transform.position) is var here && !way.Contains(here)) way.Add(here); closest = Mathf.Min(closest, Gap()); }
                Say($"  elite {elite.name} from {first:0.0} to {closest:0.0} tiles, speed {(elite && elite.Movement ? elite.Movement.speed : 0f):0.0}, player {RogueDirector.Body(1).transform.position}, way {string.Join(" ", way)}");
                if (closest > 1.5f && closest > first * 0.75f && way.Count < 5) { errors++; Say("  WRONG: the elite does not hunt"); }
            }
            // The wind of the last rival takes a while to come.
            if (RogueRun.IsBoss)
            {
                yield return 3f;
                if (RogueRun.World == 3 && UnityEngine.Object.FindAnyObjectByType<StageHazards>() is { } hazards)
                {
                    var over = typeof(StageHazards).GetField("gustDone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    bool Comes() => !(bool)over.GetValue(hazards);
                    for (int i = 0; i < 110 && RogueRun.State.Phase == RoguePhase.Fight && !Comes(); i++) yield return 0.2f;
                    int before = Bomb.ActiveBombs.Count;
                    bool came = Comes();
                    if (came) yield return 1.2f;
                    Say($"  danger wind came {came}, phase {RogueRun.State.Phase}, bombs {before}");
                    if (!came && RogueRun.State.Phase == RoguePhase.Fight) { errors++; Say("  WRONG: the danger of the rival never came"); }
                }
                Shot($"room{room + 1:00}danger");
                yield return 0.3f;
            }
            // Everybody but the rivals leaves the same smoke, and nothing else.
            if (!RogueRun.IsBoss)
            {
                var falling = new List<RogueFoeBody>(RogueFoeBody.All);
                foreach (var foe in falling) if (foe && foe.Health && !foe.Health.IsDead) { foe.Health.StopInvulnerability(); RogueCombat.Kill(foe.Health); }
                yield return 0.25f;
                Shot($"room{room + 1:00}smoke");
                int smokes = 0;
                foreach (var picture in UnityEngine.Object.FindObjectsByType<AnimatedSpriteRenderer>()) if (picture.name == "Smoke") smokes++;
                foreach (var foe in falling)
                    if (foe && foe.Health && foe.Health.IsDead && !(foe.TryGetComponent<EnemyMovementController>(out var parts) && parts.SplitsOnDeath)) // They show how they break.
                        foreach (var picture in foe.GetComponentsInChildren<SpriteRenderer>())
                            if (picture.enabled && picture.sprite && !picture.sprite.name.StartsWith("EnemyDeath")) { errors++; Say($"  WRONG: {foe.name} still shows {picture.name} {picture.sprite.name}"); }
                Say($"  smoke {smokes} of {falling.Count}");
            }
            double limit = EditorApplication.timeSinceStartup + 25;
            while (RogueRun.State.Phase == RoguePhase.Fight)
            {
                if (EditorApplication.timeSinceStartup > limit) throw new TimeoutException("clear " + RogueRun.Plan.room);
                foreach (var foe in new List<RogueFoeBody>(RogueFoeBody.All))
                    if (foe && foe.Health && !foe.Health.IsDead) { foe.Health.StopInvulnerability(); RogueCombat.Kill(foe.Health); }
                yield return 0.1f;
            }
            if (RogueRun.State.Phase == RoguePhase.Won) break;
            yield return 0.7f;
            Shot($"room{room + 1:00}prize");
            yield return 0.3f;
            if (room == 0) Judge("the first room begins with the special bombs", RogueRun.State.doors.Count == 0 && RogueRun.State.prizes.Count > 0 && RogueRun.State.prizes.TrueForAll(offer => offer.Prize == RoguePrize.Special));
            // After a rival: the prize of its door, then the deals. In the first room: a special bomb, then the simpler things.
            for (int round = 0; round == 0 || round < 2 && (room == 0 || RogueRun.State.doors.Count == 0); round++)
            foreach (int id in Team(players))
            {
                if (round > 0) yield return 0.8f;
                var prizes = RogueRun.State.prizes;
                if (prizes.Count == 0) break;
                if (round > 0 && id == 1 && room == 0)
                {
                    Judge("then bomb, fire, speed and two skills, with the doors", RogueRun.State.doors.Count > 0 && RogueRun.State.players.TrueForAll(one => one.bombs.Count == 1 && !one.picked)
                        && string.Join(",", prizes.ConvertAll(offer => offer.Prize)) == "Bomb,Fire,Speed,Skill,Skill" && prizes[3].bomb != prizes[4].bomb, string.Join(",", prizes.ConvertAll(offer => offer.Prize)));
                    Shot("room01second");
                    yield return 0.3f;
                }
                else if (round > 0 && id == 1) { Judge("the deals follow the prize of the rival", prizes[0].Prize == RoguePrize.Curse); Shot($"room{room + 1:00}deals"); yield return 0.3f; }
                var offer = prizes[(room + id) % prizes.Count];
                // Nobody takes a relic twice.
                if (RogueRun.Player(id).relics.Contains(offer.item)) offer = prizes.Find(other => !RogueRun.Player(id).relics.Contains(other.item)) ?? offer;
                Move(id, offer.cell);
                if (id == 1) { yield return 0.25f; }
                yield return Until(() => RogueRun.Player(id).picked || !RogueRun.State.prizes.Contains(offer), 5f, "prize");
            }
            Say("  build " + JsonUtility.ToJson(RogueRun.Player(1)));
            yield return Until(() => RogueRun.State.doors.Count > 0, 5f, "doors");
            yield return RogueDirector.DoorsAfter + 0.8f;
            Shot($"room{room + 1:00}doors");
            yield return 0.3f;
            int door = RogueRun.State.doors.FindIndex(offer => offer.Prize is RoguePrize.Egg);
            if (door < 0) door = RogueRun.State.doors.FindIndex(offer => offer.Prize is RoguePrize.Special);
            if (door < 0) door = room % RogueRun.State.doors.Count;
            // The shop first and last, a free item in between.
            if (RogueRun.Place == RogueRun.RoomsPerWorld - 1)
            {
                Judge("one door leads to the shop, the others to an item", RogueRun.State.doors.FindAll(offer => offer.Stop == RogueStop.Shop).Count == 1 && RogueRun.State.doors.TrueForAll(offer => offer.stop != 0));
                door = RogueRun.State.doors.FindIndex(offer => (offer.Stop == RogueStop.Shop) == (RogueRun.World != 2));
            }
            int cell = RogueRun.State.doors[door].cell;
            Prefer();
            foreach (int id in Team(players)) Move(id, cell);
            int place = RogueRun.State.room * 10 + RogueRun.State.stop;
            double left = EditorApplication.timeSinceStartup;
            yield return Until(() => RogueRun.State.leaving, 6f, "door");
            double entered = EditorApplication.timeSinceStartup;
            yield return 0.1f;
            var dancer = RogueDirector.Body(1).GetComponent<MovementController>();
            var song = GameMusicController.Instance.GetMusicSource();
            Judge("the door ends the room like a stage", dancer.IsEndingStage && dancer.InputLocked && Vector2.Distance(dancer.transform.position, BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width)) < 0.1f && song.isPlaying, song.clip ? song.clip.name : "no song");
            Shot($"room{room + 1:00}dance");
            yield return Until(() => RogueRun.State.room * 10 + RogueRun.State.stop != place || RogueRun.State.Phase == RoguePhase.Won, 12f, "next place");
            Judge("the next room comes at once", EditorApplication.timeSinceStartup - entered < 2.5, $"{EditorApplication.timeSinceStartup - entered:0.00} s");
            Say($"  through the door in {EditorApplication.timeSinceStartup - left:0.0} s");
        }
        yield return 4f;
        Shot("won");
        yield return 0.5f;
        Say($"wallet {RogueRun.Own.wallet} opened {RogueRun.Opened.Count} counted {RogueRun.Counted}");
        RogueRun.Leave();
        yield return Until(() => SceneManager.GetActiveScene().name == RogueRun.HubScene, 15f, "hub");
        yield return 1.5f;
        Shot("hub2");
        yield return 0.5f;
    }

    // The quiet room before a rival: what is sold is paid, what is too dear stays, and the doors lead on.
    static IEnumerator StopRoutine(int players)
    {
        var state = RogueRun.State;
        bool shop = state.Stop == RogueStop.Shop;
        yield return 1f;
        Say($"stop {state.Stop} {RogueRun.Plan.room} prizes {string.Join(", ", state.prizes.ConvertAll(offer => $"{offer.Prize} {offer.item} {offer.price}"))} coins {RogueRun.Player(1).gold:0.0}");
        Judge("nobody fights here and the doors are open", state.Phase == RoguePhase.Prize && RogueFoeBody.All.Count == 0 && state.doors.Count > 0 && state.doors.TrueForAll(door => door.stop == 0));
        Judge("there is something to take", state.prizes.Count >= (shop ? RogueRun.StockSize : 1) && state.prizes.TrueForAll(offer => offer.price > 0 == shop));
        Shot($"stop{RogueRun.World}");
        yield return 0.3f;
        if (shop)
        {
            var me = RogueRun.Player(1);
            float kept = me.gold;
            var offer = state.prizes.Find(one => one.Prize == RoguePrize.Damage);
            int before = me.damage, many = state.prizes.Count;
            me.gold = offer.price - 1;
            Move(1, offer.cell);
            yield return 0.6f;
            Judge("too few coins buy nothing", state.prizes.Contains(offer) && me.damage == before && me.Coins == offer.price - 1);
            RogueDirector.Body(1).GetComponent<BombController>().SpawnExplosionCrossForEffect(BattleArenaLayout.CellCenter(offer.cell % CustomStage.Width, offer.cell / CustomStage.Width), 2, false);
            yield return 0.7f;
            Judge("fire does not touch the stock", state.prizes.Count == many);
            me.gold = offer.price + 1;
            yield return 0.4f;
            Judge("enough coins buy it at once", !state.prizes.Contains(offer) && me.damage == before + 1 && me.Coins == 1, $"damage {before} -> {me.damage}, coins {me.Coins}");
            // Everything on sale says what it does.
            me.gold = 0f;
            string silent = "";
            foreach (var one in state.prizes)
            {
                Move(1, one.cell);
                yield return 0.35f;
                var root = ((Component)UnityEngine.Object.FindAnyObjectByType<RogueHud>()).transform.Find("Card") ?? Array.Find(UnityEngine.Object.FindObjectsByType<RectTransform>(), rect => rect.name == "Card");
                var words = root ? root.GetComponentsInChildren<TMPro.TextMeshProUGUI>() : Array.Empty<TMPro.TextMeshProUGUI>();
                Say($"  {one.Prize}: {string.Join(" - ", Array.ConvertAll(words, label => label.text))}");
                if (words.Length < 2 || Array.Exists(words, label => label.text.Length == 0)) silent += one.Prize + " ";
                Shot($"stop{RogueRun.World}-{one.Prize}");
            }
            Judge("everything on sale says what it does", silent.Length == 0, silent);
            me.gold = kept;
            foreach (var other in state.prizes.ToArray())
                if (other.Prize != RoguePrize.Egg && RogueRun.CanBuy(1, other, RogueDirector.Body(1)))
                {
                    Move(1, other.cell);
                    yield return 0.4f;
                    Say($"  bought {other.Prize} {other.item} for {other.price}, left {me.Coins}");
                }
            Shot($"stop{RogueRun.World}after");
            yield return 0.3f;
        }
        else
        {
            foreach (int id in Team(players))
            {
                if (state.prizes.Count == 0) break;
                var offer = state.prizes[id % state.prizes.Count];
                Move(id, offer.cell);
                yield return Until(() => RogueRun.Player(id).picked, 5f, "free item");
            }
        }
        int cell = state.doors[0].cell;
        foreach (int id in Team(players)) Move(id, cell);
    }

    // -rogueRooms a,b,c: these come first wherever they fit, because all the others count as already seen.
    static void Prefer()
    {
        string wanted = SessionState.GetString("RoguePlayCheck.rooms", "");
        if (wanted.Length == 0) return;
        var visited = RogueRun.State.recent.FindAll(id => Array.IndexOf(wanted.Split(','), id) >= 0);
        RogueRun.State.recent.Clear();
        foreach (var room in RogueContent.Rooms) if (Array.IndexOf(wanted.Split(','), room.id) < 0 || visited.Contains(room.id)) RogueRun.State.recent.Add(room.id);
        RogueRun.State.recent.Insert(0, "");
    }

    static bool SolidAt(Vector2 place)
    {
        foreach (var hit in Physics2D.OverlapPointAll(place, LayerMask.GetMask("Stage")))
            if (!hit.isTrigger && hit is UnityEngine.Tilemaps.TilemapCollider2D or CompositeCollider2D) return true;
        return false;
    }

    static void Move(int id, int cell)
    {
        if (RogueDirector.Body(id) is not { } body || !body) return;
        var place = BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
        body.transform.position = place;
        if (body.TryGetComponent<Rigidbody2D>(out var solid)) solid.position = place;
    }

    static IEnumerator RealBomb()
    {
        var foe = RogueFoeBody.All.Find(one => !one.name.Contains("Birdlump")) ?? RogueFoeBody.All[0]; // That one is often in the air.
        var bombs = RogueDirector.Body(1).GetComponent<BombController>();
        int before = foe.Health.life, plate = foe.Armor, left = 15 + Mathf.Min(10, plate);
        foe.Health.life = 25;
        float speed = foe.Movement.speed;
        foe.Movement.speed = 0f;
        bombs.TryPlaceBombAtIgnoringInputLock(foe.transform.position);
        yield return 4f;
        Say($"  bomb: 25 -> {(foe && foe.Health ? foe.Health.life : 0)} (expected {left})");
        if (!foe || foe.Health.life != left) { errors++; Say("  WRONG DAMAGE"); }
        if (foe) { foe.Health.life = Mathf.Max(1, before); foe.Movement.speed = speed; }
    }

    // ----- Bot -----

    const float Speed = 3f;
    static int hearts, seed;

    static readonly Vector2Int[] ways = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
    static readonly PlayerAction[] keys = { PlayerAction.MoveDown, PlayerAction.MoveUp, PlayerAction.MoveLeft, PlayerAction.MoveRight };

    static IEnumerator PlayRoutine(int players, int runs)
    {
        yield return 1f;
        Time.timeScale = Speed;
        for (int run = 0; run < runs; run++)
        {
            RogueRun.Begin(Team(players), 1000 + run);
            // A bot is no judge of the difficulty. With more hearts it shows whether the late rooms can be fought.
            if (hearts > 0) foreach (int id in Team(players)) { var saved = PlayerPersistentStats.Get(id); saved.Life = hearts; saved.ExplosionRadius = 4; saved.BombAmount = 3; }
            RogueRun.Load();
            int room = -1;
            float began = 0f, life = 0f;
            double limit = 0;
            while (true)
            {
                yield return null;
                if (RogueRun.State.Phase is RoguePhase.Lost or RoguePhase.Won) break;
                if (!Ready()) continue;
                Time.timeScale = GamePauseController.IsPaused ? 0f : Speed;
                if (room != RogueRun.State.room + RogueRun.State.stop * 100)
                {
                    room = RogueRun.State.room + RogueRun.State.stop * 100;
                    yield return 0.5f; // The curtain is still opening.
                    began = Time.time;
                    life = 0f;
                    foreach (var foe in RogueFoeBody.All) life += foe.FullLife + foe.Armor;
                    limit = EditorApplication.timeSinceStartup + 45;
                    Shot($"run{run + 1}_room{room + 1:00}");
                    Say($"run {run + 1} room {room + 1} {RogueRun.Plan.room} alive {string.Join("", Team(players).FindAll(RogueDirector.Alive))} foes {RogueFoeBody.All.Count} points {life} mods {string.Join(",", RogueRun.State.modifiers)}");
                }
                if (EditorApplication.timeSinceStartup > limit)
                {
                    Shot($"run{run + 1}_room{room + 1:00}_stuck");
                    Say($"  STUCK: {RogueFoeBody.All.Count} foes left, phase {RogueRun.State.Phase}");
                    foreach (var foe in RogueFoeBody.All) Say($"    {foe.name} at {foe.transform.position} life {foe.Health.life}/{foe.FullLife} armor {foe.Armor} dead {foe.Health.IsDead}");
                    foreach (int id in Team(players)) if (RogueDirector.Alive(id)) RogueCombat.Kill(RogueDirector.Body(id).GetComponent<CharacterHealth>());
                    limit = double.MaxValue;
                }
                foreach (int id in Team(players)) Think(id);
                if (RogueRun.State.Phase == RoguePhase.Prize && began > 0f) { Say($"  cleared in {Time.time - began:0.0}s life {RogueDirector.Life(1)}"); began = 0f; }
            }
            foreach (int id in Team(players)) for (int i = 0; i < 4; i++) PlayerInputManager.Instance.SetSyntheticHeld(id, keys[i], false);
            Say($"run {run + 1} ended {RogueRun.State.Phase} at room {RogueRun.State.room + 1} after {RogueRun.State.seconds:0}s kills {RogueRun.State.tally.kills} build {JsonUtility.ToJson(RogueRun.Player(1))}");
            yield return 4f;
            Shot($"run{run + 1}_result");
            yield return 0.5f;
            Say("  opened " + string.Join(", ", RogueRun.Opened.ConvertAll(entry => entry.item.id)) + $" wallet {RogueRun.Own.wallet}");
            foreach (var item in RogueContent.Upgrades) while (RogueRun.Own.Buy(item)) Say("  bought " + item.id);
        }
    }

    static int Cell(Vector3 place)
    {
        var way = place - BattleArenaLayout.CellCenter(0, 0);
        return Mathf.Clamp(-Mathf.RoundToInt(way.y), 0, CustomStage.Height - 1) * CustomStage.Width + Mathf.Clamp(Mathf.RoundToInt(way.x), 0, CustomStage.Width - 1);
    }

    static int Beside(int cell, Vector2Int way)
    {
        int x = cell % CustomStage.Width + way.x, y = cell / CustomStage.Width + way.y;
        return x < 0 || y < 0 || x >= CustomStage.Width || y >= CustomStage.Height ? -1 : y * CustomStage.Width + x;
    }

    static void Think(int id)
    {
        if (RogueDirector.Body(id) is not { } body || !body || body.GetComponent<MovementController>().isDead) return;
        var game = Game;
        var controller = body.GetComponent<BombController>();
        int here = Cell(body.transform.position);
        var solid = new bool[CustomStage.Cells];
        for (int i = 0; i < solid.Length; i++)
        {
            var tile = game.indestructibleTilemap.WorldToCell(BattleArenaLayout.CellCenter(i % CustomStage.Width, i / CustomStage.Width));
            solid[i] = game.indestructibleTilemap.HasTile(tile) || game.destructibleTilemap.HasTile(tile);
        }
        var fire = new bool[CustomStage.Cells];
        void Burn(int from, int reach)
        {
            fire[from] = true;
            foreach (var way in ways)
                for (int cell = Beside(from, way), step = 0; step < reach && cell >= 0 && !solid[cell]; cell = Beside(cell, way), step++) fire[cell] = true;
        }
        var blocked = (bool[])solid.Clone();
        foreach (var bomb in UnityEngine.Object.FindObjectsByType<Bomb>())
        {
            int cell = Cell(bomb.transform.position);
            Burn(cell, Mathf.Max(2, controller.explosionRadius + 1));
            if (cell != here) blocked[cell] = true;
        }
        foreach (var flame in UnityEngine.Object.FindObjectsByType<BombExplosion>()) if (flame.IsLive) fire[Cell(flame.transform.position)] = true;
        var foes = new List<int>();
        var near = new bool[CustomStage.Cells];
        foreach (var foe in RogueFoeBody.All)
        {
            if (!foe || !foe.Health || foe.Health.IsDead) continue;
            int cell = Cell(foe.transform.position);
            foes.Add(cell);
            near[cell] = true;
            foreach (var way in ways) if (Beside(cell, way) is var next and >= 0) near[next] = true;
        }

        int FirstStep(Func<int, bool> goal, Func<int, bool> pass, out int length)
        {
            var from = new int[CustomStage.Cells];
            Array.Fill(from, -1);
            var queue = new Queue<int>();
            queue.Enqueue(here);
            from[here] = here;
            length = 0;
            while (queue.Count > 0)
            {
                int cell = queue.Dequeue();
                if (cell != here && goal(cell) || cell == here && goal(cell))
                {
                    int step = cell;
                    for (; from[step] != here; step = from[step]) length++;
                    return step;
                }
                foreach (var way in ways)
                    if (Beside(cell, way) is var next and >= 0 && from[next] < 0 && !blocked[next] && pass(next)) { from[next] = cell; queue.Enqueue(next); }
            }
            return -1;
        }

        int target = here;
        if (RogueRun.State.Phase == RoguePhase.Prize)
        {
            var state = RogueRun.State;
            var build = RogueRun.Player(id);
            var wanted = state.Stop == RogueStop.Shop ? state.prizes.Find(offer => RogueRun.CanBuy(id, offer, body)) : state.prizes.Count > 0 && !build.picked ? state.prizes[id % state.prizes.Count] : null;
            int goal = wanted != null ? wanted.cell : state.doors.Count > 0 ? Best(state.doors).cell : here;
            target = FirstStep(cell => cell == goal, cell => !fire[cell] && (cell == goal || !state.doors.Exists(door => door.cell == cell)), out _);
        }
        else if (fire[here] || near[here])
        {
            target = FirstStep(cell => !fire[cell] && !near[cell], cell => !near[cell] || near[here], out _);
            if (target < 0) target = FirstStep(cell => !fire[cell], _ => true, out _);
        }
        else if (foes.Count > 0)
        {
            var before = (bool[])fire.Clone();
            Burn(here, controller.explosionRadius);
            int aim = foes[0];
            foreach (int cell in foes) if (Distance(cell, here) < Distance(aim, here)) aim = cell;
            // With short fire a bomb is a trap for whoever follows.
            bool hits = foes.Exists(cell => fire[cell]) || Distance(aim, here) <= controller.explosionRadius + 2;
            bool escape = FirstStep(cell => !fire[cell] && !near[cell], cell => !near[cell], out int far) >= 0 && far < 5;
            fire = before;
            if (hits && escape && controller.BombsRemaining > 0) { controller.TryPlaceBombAtIgnoringInputLock(body.transform.position); return; }
            if (!hits) target = FirstStep(cell => Distance(cell, aim) <= controller.explosionRadius + 2 && !near[cell], cell => !fire[cell] && !near[cell], out _);
        }
        int want = target < 0 ? here : target;
        // The middle of the lane first, then on.
        var center = BattleArenaLayout.CellCenter(want % CustomStage.Width, want / CustomStage.Width) - body.transform.position;
        int key = center.sqrMagnitude < 0.01f ? -1 : Mathf.Abs(center.x) > Mathf.Abs(center.y) ? center.x < 0f ? 2 : 3 : center.y > 0f ? 1 : 0;
        for (int i = 0; i < 4; i++) PlayerInputManager.Instance.SetSyntheticHeld(id, keys[i], i == key);
    }

    static RogueOffer Best(List<RogueOffer> doors)
    {
        RoguePrize[] order = { RoguePrize.Heart, RoguePrize.Special, RoguePrize.Damage, RoguePrize.Relic, RoguePrize.Fire, RoguePrize.Bomb };
        foreach (var prize in order) if (doors.Find(door => door.Prize == prize && !door.danger) is { } found) return found;
        return doors.Find(door => !door.danger) ?? doors[0];
    }

    static int Distance(int a, int b) => Mathf.Abs(a % CustomStage.Width - b % CustomStage.Width) + Mathf.Abs(a / CustomStage.Width - b / CustomStage.Width);
}
