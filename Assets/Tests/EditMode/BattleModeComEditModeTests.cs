#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Tilemaps;

public abstract class BattleModeComEditModeTests
{
    [Test]
    public void ArenaPlacementCellsVaryByRoundAndReplayOnPeers([Values(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24)] int stage, [Values(0, 1, 2, 3, 4)] int variant)
    {
        var first = BattleArenaLayout.PlacementCells(variant, 17, stage);
        if (stage is 10 or 11)
        {
            Assert.IsEmpty(first);
            return;
        }
        Assert.IsNotEmpty(first);
        CollectionAssert.AreEqual(first, BattleArenaLayout.PlacementCells(variant, 17, stage));
        for (int seed = 18; seed < 50; seed++)
        {
            var next = BattleArenaLayout.PlacementCells(variant, seed, stage);
            Assert.AreEqual(first.Count, next.Count);
            CollectionAssert.AllItemsAreUnique(next);
            CollectionAssert.AreNotEquivalent(first, next);
            foreach (var cell in next)
            {
                Assert.IsFalse(BattleArenaLayout.IsWall(variant, cell.x, cell.y, stage));
                Assert.IsFalse(BattleArenaLayout.IsReserved(variant, cell.x, cell.y, stage));
            }
        }
    }

    [TestCase(0, 30, 0)]
    [TestCase(1, 18, 18)]
    [TestCase(2, 14, 20)]
    [TestCase(3, 18, 20)]
    [TestCase(4, 13, 22)]
    public void GrateZoneKeepsBothSidesOfAFiringLaneOpen(int variant, int grates, int shields)
    {
        bool Open(int x, int y) => !BattleArenaLayout.IsWall(variant, x, y, 15) &&
            BattleArenaLayout.IsReserved(variant, x, y, 15);

        int lanes = 0;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            if (BattleArenaLayout.IsGrate(variant, x, y))
            {
                Assert.IsTrue(BattleArenaLayout.IsWall(variant, x, y, 15));
                grates--;
                if ((Open(x - 1, y) && Open(x + 1, y)) || (Open(x, y - 1) && Open(x, y + 1)))
                    lanes++;
            }
            else if (BattleArenaLayout.IsWall(variant, x, y, 15)) shields--;
        }
        Assert.AreEqual(0, grates);
        Assert.AreEqual(0, shields);
        if (variant != 0) Assert.GreaterOrEqual(lanes, 2);
    }

    [TestCase(0, 3, 2, 0)]
    [TestCase(1, 4, 4, 0)]
    [TestCase(2, 4, 2, 1)]
    [TestCase(3, 5, 3, 2)]
    [TestCase(4, 6, 4, 4)]
    public void MagnetZoneReservesSpecialTilesAndPullLanes(int variant, int charges, int magnets, int boosts)
    {
        var steps = new[] { Vector2Int.left, Vector2Int.down, Vector2Int.right, Vector2Int.up };
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            char tile = BattleArenaLayout.MagnetZoneCell(variant, x, y);
            int direction = BattleArenaLayout.MagnetDirection(tile);
            if (direction < 0 && tile != 'D' && tile != 'F') continue;
            Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 14));
            Assert.AreEqual(direction >= 0, BattleArenaLayout.IsWall(variant, x, y, 14));
            if (tile == 'D') charges--;
            else if (tile == 'F') boosts--;
            else
            {
                magnets--;
                for (int distance = 1; distance <= 2; distance++)
                {
                    var lane = new Vector2Int(x, y) + steps[direction] * distance;
                    Assert.AreEqual('+', BattleArenaLayout.MagnetZoneCell(variant, lane.x, lane.y));
                }
            }
        }
        Assert.AreEqual(0, charges);
        Assert.AreEqual(0, magnets);
        Assert.AreEqual(0, boosts);
    }

    [Test]
    public void BlackoutSwitchesAreReachableAndNeverShareABlastAxis([Values(0, 1, 2, 3, 4)] int variant)
    {
        var rows = new HashSet<int>();
        var columns = new HashSet<int>();
        foreach (var cell in BattleArenaLayout.LightSwitchCells(variant))
        {
            int x = cell.x + 7, y = 4 - cell.y;
            Assert.IsTrue(rows.Add(y) && columns.Add(x));
            Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 13));
            Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 13));
            if (variant == 0) Assert.AreEqual(new Vector3Int(-1, 0, 0), cell);
            int approaches = 0;
            foreach (var step in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down })
            {
                int nx = x + step.x, ny = y + step.y;
                if (!BattleArenaLayout.IsWall(variant, nx, ny, 13) && BattleArenaLayout.IsReserved(variant, nx, ny, 13))
                    approaches++;
            }
            Assert.GreaterOrEqual(approaches, 2);
        }
        Assert.AreEqual(variant + 1, rows.Count);
    }

    [Test]
    public void MysteryCartsUsesVariantSpawnsForAllSixPlayers()
    {
        string scene = System.IO.File.ReadAllText("Assets/Scenes/BattleMode_12.unity", System.Text.Encoding.UTF8);
        StringAssert.DoesNotContain("useCustomSpawn: 1", scene);
    }

    [Test]
    public void PortalRailsKeepStopsClearAndSwitchDestinations([Values(0, 1, 2, 3, 4)] int variant)
    {
        var normal = BattleMode9MinecartController.ReadPortalRoutes(variant, false, out var button);
        var alternate = BattleMode9MinecartController.ReadPortalRoutes(variant, true, out var otherButton);
        Assert.AreEqual(4, normal.Length);
        Assert.AreEqual(4, alternate.Length);
        Assert.AreEqual(button, otherButton);
        Assert.AreEqual(variant >= 2, button != default);
        int forks = 0;
        for (int i = 0; i < normal.Length; i++)
        {
            var route = normal[i];
            Assert.AreEqual(route.startCell, alternate[i].startCell);
            if (route.portalCell != alternate[i].portalCell) forks++;
            var step = Vector2Int.RoundToInt(((Vector2)(route.startCell - route.cornerCell)).normalized);
            var exit = route.startCell + step;
            Assert.AreEqual('+', BattleArenaLayout.PortalTrack(variant, exit.x + 7, 4 - exit.y));
            Assert.AreNotEqual(BattleMode9MinecartController.PortalDestination(i, false),
                BattleMode9MinecartController.PortalDestination(i, true));
        }
        Assert.AreEqual(variant < 2 ? 0 : variant == 4 ? 2 : 1, forks);
    }

    [Test]
    public void BarrageTargetsStayPlayableInThreeDistinctRowsAndColumns()
    {
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            if (BattleArenaLayout.IsWall(3, x, y, 10)) continue;
            var first = new Vector2Int(x - 7, 4 - y);
            var rows = new System.Collections.Generic.HashSet<int>();
            var columns = new System.Collections.Generic.HashSet<int>();
            for (int i = 0; i < 3; i++)
            {
                var cell = BattleMode2FallingBombController.SalvoTarget(first, i);
                Assert.IsTrue(rows.Add(cell.y) && columns.Add(cell.x));
                Assert.That(cell.x, Is.InRange(-7, 5));
                Assert.That(cell.y, Is.InRange(-6, 4));
                Assert.IsFalse(BattleArenaLayout.IsWall(3, cell.x + 7, 4 - cell.y, 10));
            }
        }
    }

    [Test]
    public void PowerArenasShareGimmicksAndCrossOriginalPortalPairs([Values(10, 11)] int stage)
    {
        int[] mechanics = { 0, 0, 6, 2, 7 };
        for (int v = 0; v < mechanics.Length; v++)
            Assert.AreEqual(mechanics[v], BattleArenaLayout.ArenaMechanic(stage, v));

        int arrows = 0, rotating = 0, portals = 0;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            char cell = BattleArenaLayout.ArrowCell(2, x, y, stage);
            if ("^v<>".Contains(BattleArenaLayout.ArrowHeading(cell).ToString()))
            {
                arrows++;
                if ("UDLR".Contains(cell.ToString())) rotating++;
            }

            char color = BattleArenaLayout.PortalColor(4, x, y, stage);
            Assert.AreEqual(BattleArenaLayout.PortalColor(0, x, y) != '\0', color != '\0');
            if (color == '\0') continue;
            portals++;
            Assert.AreEqual((x < 6) == (y < 5) ? 'B' : 'G', color);
        }
        Assert.AreEqual(4, arrows);
        Assert.AreEqual(2, rotating);
        Assert.AreEqual(4, portals);
    }

    [Test]
    public void ArenaLanesStaySeparatedAfterAllSoftBlocksBreak([Values(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24)] int stage)
    {
        for (int variant = 0; variant < BattleArenaLayout.Count; variant++)
        for (int y = 0; y < 10; y++)
        for (int x = 0; x < 12; x++)
        {
            bool divided = BattleArenaLayout.IsWall(variant, x, y, stage)
                || BattleArenaLayout.IsWall(variant, x + 1, y, stage)
                || BattleArenaLayout.IsWall(variant, x, y + 1, stage)
                || BattleArenaLayout.IsWall(variant, x + 1, y + 1, stage);
            Assert.IsTrue(divided, $"Stage {stage}, variant {variant}: open 2x2 at ({x}, {y})");
        }
    }

    [Test]
    public void ArenaVariantsUseDistinctSpawnFormationsBeforeShuffle([Values(2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24)] int stage)
    {
        var formations = new List<HashSet<Vector3Int>>();
        for (int variant = 0; variant < BattleArenaLayout.Count; variant++)
        {
            var starts = new HashSet<Vector3Int>();
            for (int slot = 0; slot < 6; slot++)
            {
                var point = BattleArenaLayout.Spawn(variant, slot, stage);
                Assert.AreEqual(new Vector3Int(point.x - 7, 4 - point.y, 0),
                    BattleArenaLayout.WorldSpawn(variant, slot, stage));
                starts.Add(point);
            }
            foreach (var previous in formations)
                Assert.IsFalse(previous.SetEquals(starts), $"Arena {stage} variant {variant} repeats an earlier formation");
            formations.Add(starts);
        }
    }

    [Test]
    public void PortalColorsKeepPlayersAndBombsOnTheSameRoute([Values(0, 1, 2, 3, 4)] int variant)
    {
        var root = new GameObject("Portal routes");
        root.SetActive(false);
        try
        {
            var controller = root.AddComponent<BattleMode7PortalController>();
            controller.ConfigureArena(variant, null);
            var cells = new List<Vector2Int>();
            controller.CopyPortalCells(cells);
            Assert.AreEqual(4 + 2 * variant, cells.Count);
            CollectionAssert.AllItemsAreUnique(cells);
            var starts = new HashSet<Vector2Int>();
            for (int slot = 0; slot < 6; slot++)
                starts.Add((Vector2Int)BattleArenaLayout.WorldSpawn(variant, slot, 7));

            char ColorAt(Vector2Int p) => BattleArenaLayout.PortalColor(variant, p.x + 7, 4 - p.y);
            bool Clear(Vector2Int p)
            {
                int x = p.x + 7, y = 4 - p.y;
                return x >= 0 && x < 13 && y >= 0 && y < 11 &&
                    !BattleArenaLayout.IsWall(variant, x, y, 7) && BattleArenaLayout.IsReserved(variant, x, y, 7);
            }

            var directions = new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
            foreach (var source in cells)
            {
                Assert.IsTrue(Clear(source));
                Assert.IsFalse(starts.Contains(source));
                int exits = 0;
                foreach (var direction in directions)
                {
                    var neighbor = source + direction;
                    if (Clear(neighbor) && !starts.Contains(neighbor) && !cells.Contains(neighbor)) exits++;
                }
                Assert.GreaterOrEqual(exits, 2);
                Assert.IsTrue(controller.TryGetClockwiseDestination(source, out var destination));
                Assert.AreNotEqual(source, destination);
                Assert.AreEqual(ColorAt(source), ColorAt(destination));
                Assert.IsTrue(controller.TryGetBombPortalTrajectory(source, out var bombExit, out var heading, out var landing));
                Assert.AreEqual(destination, bombExit);
                Assert.IsTrue(controller.TryGetClockwiseDestination(destination, out var following));
                Assert.AreEqual(following - destination, heading * Mathf.RoundToInt(Vector2Int.Distance(following, destination)));
                Assert.AreEqual(destination + heading * 3, landing);
                Assert.IsTrue(Clear(landing));
                Assert.IsFalse(cells.Contains(landing));
            }
            foreach (char color in "BRG")
            {
                var group = cells.FindAll(p => ColorAt(p) == color);
                if (variant == 0 && color != 'B') { Assert.IsEmpty(group); continue; }
                Assert.That(group.Count, Is.EqualTo(2).Or.EqualTo(4));
                var current = group[0];
                int area = 0;
                var visited = new HashSet<Vector2Int>();
                for (int i = 0; i < group.Count; i++)
                {
                    Assert.IsTrue(visited.Add(current));
                    Assert.IsTrue(controller.TryGetClockwiseDestination(current, out var next));
                    area += current.x * next.y - next.x * current.y;
                    current = next;
                }
                Assert.AreEqual(group[0], current);
                if (group.Count == 4) Assert.Less(area, 0);
            }
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void ArrowHitsRotateOnlyColoredCellsAndReplayAbsoluteDirections([Values(0, 1, 2, 3, 4)] int variant)
    {
        var root = new GameObject("Arrow test");
        root.SetActive(false);
        var previous = Assets.Scripts.Netcode.NetSync.Mode;
        try
        {
            Assets.Scripts.Netcode.NetSync.Mode = Assets.Scripts.Netcode.NetSync.NetMode.Offline;
            var owner = root.AddComponent<BattleMode6RedirectionController>();
            var peer = root.AddComponent<BattleMode6RedirectionController>();
            owner.ConfigureArena(variant);
            peer.ConfigureArena(variant);
            var cells = new List<BattleMode6RedirectionController.ArrowCell>();
            owner.CopyArrowCells(cells);
            var rotating = new List<Vector2Int>();
            foreach (var arrow in cells)
            {
                var point = arrow.position;
                int x = point.x + 7, y = 4 - point.y;
                Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 6));
                Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 6));
                bool turns = BattleArenaLayout.TurnsOnBlast(BattleArenaLayout.ArrowCell(variant, x, y));
                if (turns)
                {
                    rotating.Add(point);
                    Assert.That(x, Is.InRange(1, 11));
                    Assert.That(y, Is.InRange(1, 9));
                    Assert.IsFalse(BattleArenaLayout.IsWall(variant, x - 1, y, 6));
                    Assert.IsFalse(BattleArenaLayout.IsWall(variant, x + 1, y, 6));
                    Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y - 1, 6));
                    Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y + 1, 6));
                }
                Assert.IsTrue(owner.TryGetRedirection(point, out var start));
                var expected = start;
                for (int hit = 0; hit < 4; hit++)
                {
                    owner.OnExplosionHit(null, point, (Vector3Int)point, null);
                    if (turns) expected = new Vector2Int(expected.y, -expected.x);
                    Assert.IsTrue(owner.TryGetRedirection(point, out var actual));
                    Assert.AreEqual(expected, actual);
                }
                Assert.AreEqual(start, expected);
            }
            Assert.That(rotating.Count, Is.InRange(1, 16));
            Assert.Greater(cells.Count, rotating.Count);
            var p = rotating[0];
            uint initial = owner.PackDirections();
            owner.OnExplosionHit(null, p, (Vector3Int)p, null);
            var state = new BattleMode6RedirectionController.ArrowState
            {
                seed = SaveSystem.BattleConfigurationData.battleLayoutSeed,
                variant = variant, directions = owner.PackDirections(), revision = 2
            };
            Assets.Scripts.Netcode.NetSync.Mode = Assets.Scripts.Netcode.NetSync.NetMode.Client;
            peer.OnExplosionHit(null, p, (Vector3Int)p, null);
            Assert.AreEqual(initial, peer.PackDirections());
            state.seed++;
            peer.ReceiveState(state);
            Assert.AreEqual(initial, peer.PackDirections());
            state.seed--;
            peer.ReceiveState(state);
            Assert.AreEqual(owner.PackDirections(), peer.PackDirections());
            state.revision = 1;
            state.directions = initial;
            peer.ReceiveState(state);
            Assert.AreEqual(owner.PackDirections(), peer.PackDirections());
        }
        finally
        {
            Assets.Scripts.Netcode.NetSync.Mode = previous;
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ConveyorVariantsHaveDistinctClosedPathsAndAccessibleControls()
    {
        string scene = System.IO.File.ReadAllText("Assets/Scenes/BattleMode_5.unity", System.Text.Encoding.UTF8);
        StringAssert.DoesNotContain("useCustomSpawn: 1", scene);
        Assert.AreEqual(new Vector3Int(-3, -2, 0), BattleArenaLayout.WorldSpawn(0, 4, 5));
        Assert.AreEqual(new Vector3Int(1, 0, 0), BattleArenaLayout.WorldSpawn(0, 5, 5));
        var layouts = new List<HashSet<Vector3Int>>();
        int[] expectedLoops = { 1, 2, 1, 2, 1 };
        for (int variant = 0; variant < BattleArenaLayout.Count; variant++)
        {
            var next = new Dictionary<Vector3Int, Vector3Int>();
            var controls = new List<char>();
            for (int y = 0; y < 11; y++)
            for (int x = 0; x < 13; x++)
            {
                char tile = BattleArenaLayout.ConveyorCell(variant, x, y);
                var step = BattleArenaLayout.ConveyorStep(tile);
                if (tile is 'R' or 'F') controls.Add(tile);
                else if (step == Vector3Int.zero) continue;
                Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 5));
                Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 5));
                var world = new Vector3Int(x - 7, 4 - y, 0);
                if (step != Vector3Int.zero) next.Add(world, world + step);
            }
            CollectionAssert.AreEquivalent(new[] { 'R', 'F' }, controls);
            // Every belt cell has exactly one predecessor, including reverse turns.
            CollectionAssert.AreEquivalent(next.Keys, next.Values);
            var cells = new HashSet<Vector3Int>(next.Keys);
            foreach (var previous in layouts) Assert.IsFalse(previous.SetEquals(cells));
            layouts.Add(cells);
            int loops = 0;
            var visited = new HashSet<Vector3Int>();
            foreach (var start in cells)
            {
                if (visited.Contains(start)) continue;
                int length = 0;
                var cell = start;
                while (visited.Add(cell))
                {
                    cell = next[cell];
                    length++;
                }
                Assert.AreEqual(start, cell);
                Assert.GreaterOrEqual(length, 4);
                loops++;
            }
            Assert.AreEqual(expectedLoops[variant], loops);
        }
    }

    [Test]
    public void SpringLayoutsHaveDistinctPadsAndTwoGuaranteedLandingOptions()
    {
        string scene = System.IO.File.ReadAllText("Assets/Scenes/BattleMode_4.unity", System.Text.Encoding.UTF8);
        StringAssert.DoesNotContain("useCustomSpawn: 1", scene);
        Assert.AreEqual(new Vector3Int(-3, -2, 0), BattleArenaLayout.WorldSpawn(0, 4, 4));
        Assert.AreEqual(new Vector3Int(1, 0, 0), BattleArenaLayout.WorldSpawn(0, 5, 4));
        int[] counts = { 11, 10, 12, 11, 9 };
        var layouts = new List<HashSet<Vector3Int>>();
        var directions = new[] { Vector3Int.left, Vector3Int.right, Vector3Int.up, Vector3Int.down };
        for (int variant = 0; variant < BattleArenaLayout.Count; variant++)
        {
            var springs = new HashSet<Vector3Int>();
            var starts = new HashSet<Vector3Int>();
            for (int i = 0; i < 6; i++) starts.Add(BattleArenaLayout.Spawn(variant, i, 4));
            for (int y = 0; y < 11; y++)
            for (int x = 0; x < 13; x++)
            {
                if (!BattleArenaLayout.IsSpring(variant, x, y)) continue;
                var cell = new Vector3Int(x, y, 0);
                springs.Add(cell);
                Assert.IsFalse(starts.Contains(cell));
                Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 4));
                Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 4));
                int landings = 0;
                foreach (var direction in directions)
                {
                    var p = cell + direction;
                    if (p.x < 0 || p.x >= 13 || p.y < 0 || p.y >= 11 || starts.Contains(p)) continue;
                    if (!BattleArenaLayout.IsSpring(variant, p.x, p.y) &&
                        !BattleArenaLayout.IsWall(variant, p.x, p.y, 4) &&
                        BattleArenaLayout.IsReserved(variant, p.x, p.y, 4)) landings++;
                }
                Assert.GreaterOrEqual(landings, 2, $"Spring {cell} in variant {variant}");
            }
            Assert.AreEqual(counts[variant], springs.Count);
            foreach (var previous in layouts) Assert.IsFalse(previous.SetEquals(springs));
            layouts.Add(springs);
        }
    }

    [Test]
    public void PowderSceneLeavesSpawnSelectionToTheVariant()
    {
        string scene = System.IO.File.ReadAllText("Assets/Scenes/BattleMode_3.unity", System.Text.Encoding.UTF8);
        StringAssert.DoesNotContain("useCustomSpawn: 1", scene);
        Assert.AreEqual(new Vector3Int(-3, -2, 0), BattleArenaLayout.WorldSpawn(0, 4, 3));
        Assert.AreEqual(new Vector3Int(1, 0, 0), BattleArenaLayout.WorldSpawn(0, 5, 3));
    }

    [Test]
    public void PowderRoutesAreDistinctClosedLoopsWithClearGround()
    {
        var routes = new List<HashSet<Vector3Int>>();
        // Exit bits follow right, down, left, up in preview coordinates.
        int[] exits = { 5, 5, 10, 10, 3, 6, 12, 9 };
        var steps = new[] { Vector3Int.right, Vector3Int.up, Vector3Int.left, Vector3Int.down };
        for (int variant = 0; variant < BattleArenaLayout.Count; variant++)
        {
            var route = new HashSet<Vector3Int>();
            for (int y = 0; y < 11; y++)
            for (int x = 0; x < 13; x++)
            {
                int tile = BattleArenaLayout.PowderTile(variant, x, y);
                if (tile < 0) continue;
                Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 3));
                Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 3));
                var cell = new Vector3Int(x, y, 0);
                route.Add(cell);
                for (int i = 0; i < 4; i++)
                {
                    if ((exits[tile] & (1 << i)) == 0) continue;
                    var next = cell + steps[i];
                    Assert.That(next.x, Is.InRange(0, 12));
                    Assert.That(next.y, Is.InRange(0, 10));
                    int other = BattleArenaLayout.PowderTile(variant, next.x, next.y);
                    Assert.IsTrue(other >= 0 && (exits[other] & (1 << ((i + 2) % 4))) != 0,
                        $"Disconnected fuse at {cell} on variant {variant}");
                }
            }
            foreach (var previous in routes) Assert.IsFalse(previous.SetEquals(route));
            routes.Add(route);
            Assert.IsNotEmpty(route);
            var visited = new HashSet<Vector3Int>();
            var current = new List<Vector3Int>(route)[0];
            while (visited.Add(current))
            {
                int mask = exits[BattleArenaLayout.PowderTile(variant, current.x, current.y)];
                for (int i = 0; i < 4; i++)
                {
                    var next = current + steps[i];
                    if ((mask & (1 << i)) == 0 || visited.Contains(next)) continue;
                    current = next;
                    break;
                }
            }
            CollectionAssert.AreEquivalent(route, visited);
        }
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    [TestCase(2, false)]
    [TestCase(3, true)]
    [TestCase(4, true)]
    public void MinecartSwitchDivertsFromSameStationAndProtectsExits(int variant, bool branched)
    {
        Assert.AreEqual(branched, BattleArenaLayout.TryGetRailButton(variant, out var button));
        var main = new List<Vector3Int>();
        var branch = new List<Vector3Int>();
        BattleArenaLayout.CopyMinecartPath(variant, main);
        BattleArenaLayout.CopyMinecartPath(variant, branch, true);
        Assert.AreEqual(main[0], branch[0]);
        Assert.AreEqual(main[1], branch[1]);
        Assert.AreEqual(branched, main[main.Count - 1] != branch[branch.Count - 1]);
        var reserved = new HashSet<Vector3Int> { main[0], main[1] };
        if (branched)
        {
            Assert.IsFalse(main.Contains(button) || branch.Contains(button));
            reserved.Add(button);
            int split = 0;
            while (main[split + 1] == branch[split + 1]) split++;
            var junction = main[split];
            reserved.Add(junction);
            Assert.IsTrue(BattleArenaLayout.IsRailJunction(variant, junction.x + 7, 4 - junction.y));
            Assert.AreNotEqual(BattleArenaLayout.RailTile(variant, junction.x + 7, 4 - junction.y),
                BattleArenaLayout.RailTile(variant, junction.x + 7, 4 - junction.y, true));
        }
        foreach (var path in new[] { main, branch })
        {
            var end = path[path.Count - 1];
            if (end != path[0])
            {
                var back = new List<Vector3Int>();
                BattleArenaLayout.CopyMinecartPath(variant, back, path == branch, true);
                Assert.AreEqual(end, back[0]);
                Assert.AreEqual(path[0], back[back.Count - 1]);
                reserved.Add(back[back.Count - 1] * 2 - back[back.Count - 2]);
                back.Reverse();
                CollectionAssert.AreEqual(path, back);
            }
            reserved.Add(end);
            reserved.Add(end * 2 - path[path.Count - 2]);
            for (int i = 1; i < path.Count; i++)
            {
                Assert.AreEqual(1, (path[i] - path[i - 1]).sqrMagnitude);
                Assert.IsFalse(BattleArenaLayout.IsWall(variant, path[i].x + 7, 4 - path[i].y, 9));
            }
        }
        foreach (var p in reserved)
        {
            Assert.IsFalse(BattleArenaLayout.IsWall(variant, p.x + 7, 4 - p.y, 9));
            Assert.IsTrue(BattleArenaLayout.IsReserved(variant, p.x + 7, 4 - p.y, 9));
        }
        for (int seed = 0; seed < 64; seed++)
        {
            bool onRail = false;
            foreach (var p in BattleArenaLayout.PlacementCells(variant, seed, 9))
            {
                var cell = new Vector3Int(p.x - 7, 4 - p.y, 0);
                Assert.IsFalse(reserved.Contains(cell));
                onRail |= main.Contains(cell) || branch.Contains(cell);
            }
            Assert.IsTrue(onRail);
        }
    }

    [TestCase(0, 29, 0)]
    [TestCase(1, 23, 7)]
    [TestCase(2, 16, 8)]
    [TestCase(3, 37, 9)]
    [TestCase(4, 33, 0)]
    public void MinecartTracksHaveOneStationAndSafeExit(int variant, int count, int stop)
    {
        var path = new List<Vector3Int>();
        BattleArenaLayout.CopyMinecartPath(variant, path);
        Assert.AreEqual(count, path.Count);
        var visited = new HashSet<Vector3Int>();
        for (int i = 0; i < path.Count; i++)
        {
            var p = path[i];
            int x = p.x + 7, y = 4 - p.y;
            int tile = BattleArenaLayout.RailTile(variant, x, y);
            Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 9));
            if (i > 0) Assert.AreEqual(1, (p - path[i - 1]).sqrMagnitude);
            if (i == 0) Assert.AreEqual(0, tile);
            else if (i == path.Count - 1) Assert.AreEqual(stop, tile);
            else Assert.That(tile, Is.InRange(1, 6));
            if (tile is not (1 or 2)) Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 9));
            if (i < path.Count - 1 || stop != 0) Assert.IsTrue(visited.Add(p));
        }
        Assert.AreEqual(stop == 0, path[0] == path[count - 1]);
        var branch = new List<Vector3Int>();
        BattleArenaLayout.CopyMinecartPath(variant, branch, true);
        visited.UnionWith(branch);
        var exit = path[count - 1] * 2 - path[count - 2];
        Assert.IsFalse(BattleArenaLayout.IsWall(variant, exit.x + 7, 4 - exit.y, 9));
        Assert.IsTrue(BattleArenaLayout.IsReserved(variant, exit.x + 7, 4 - exit.y, 9));
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
            Assert.AreEqual(visited.Contains(new Vector3Int(x - 7, 4 - y, 0)),
                BattleArenaLayout.RailTile(variant, x, y) >= 0);
    }

    [TestCase(0, 2, 2)]
    [TestCase(1, 4, 0)]
    [TestCase(2, 3, 2)]
    [TestCase(3, 6, 3)]
    [TestCase(4, 4, 2)]
    public void WetlandCanopiesKeepStartsVisibleAndCentersOpen(int variant, int expected, int openings)
    {
        int open = 0;
        var covered = new HashSet<Vector3Int>();
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            if (!BattleArenaLayout.IsBushCenter(variant, x, y)) continue;
            if (BattleArenaLayout.HasBushOpening(variant, x, y)) open++;
            Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 8));
            Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 8));
            Assert.That(x, Is.InRange(1, 11));
            Assert.That(y, Is.InRange(1, 9));
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                Assert.IsTrue(covered.Add(new Vector3Int(x + dx, y + dy, 0)));
        }
        Assert.AreEqual(openings, open);
        Assert.AreEqual(expected * 9, covered.Count);
        for (int slot = 0; slot < 6; slot++)
            Assert.IsFalse(covered.Contains(BattleArenaLayout.Spawn(variant, slot, 8)));
    }

    [Test]
    public void ReefStageAddsASaveSlotAndKeepsExistingWins()
    {
        var save = new SaveData { battleModeManStageWins = new bool[19] };
        save.battleModeManStageWins[17] = save.battleModeManStageWins[18] = true;
        typeof(SaveSystem).GetMethod("EnsureBattleModeManStageWins", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { save });
        Assert.AreEqual(24, save.battleModeManStageWins.Length);
        Assert.IsTrue(save.battleModeManStageWins[17]);
        Assert.IsTrue(save.battleModeManStageWins[18]);
        Assert.IsFalse(save.battleModeManStageWins[19]);
        Assert.AreEqual(20, BattleArenaLayout.Stage("BattleMode_20"));
        Assert.AreEqual(21, BattleArenaLayout.Stage("BattleMode_21"));
        Assert.AreEqual(22, BattleArenaLayout.Stage("BattleMode_22"));
        Assert.AreEqual(23, BattleArenaLayout.Stage("BattleMode_23"));
        Assert.AreEqual(BattleArenaLayout.CustomStage, BattleArenaLayout.Stage("BattleMode_0"));
        Assert.AreEqual(BattleArenaLayout.None, BattleArenaLayout.Stage("Stage_1-1"));
        Assert.AreEqual(0, BattleArenaLayout.CustomStage);
        Assert.AreEqual(24, BattleArenaLayout.Stage("BattleMode_24"));
        Assert.IsFalse(BattleArenaLayout.HasVariants(25));
    }

    // An old save that had one of the player's stages selected must not open the ice arena.
    [Test]
    public void OldSelectionOfAPlayerStageMovesToItsNewNumber([Values(21, 23, 24)] int wins, [Values(22, 24)] int selected, [Values(true, false)] bool owned)
    {
        var save = new SaveData { battleModeManStageWins = new bool[wins], battleModeStageIndex = selected };
        if (owned) save.customStages.Add(CustomStage.Blank("Mine"));
        typeof(SaveSystem).GetMethod("NormalizeData", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { save });
        int expected = wins >= 23 && selected == 22 || wins == 24 && selected == 24 ? selected : owned ? BattleArenaLayout.CustomStage : 1;
        Assert.AreEqual(expected, save.battleModeStageIndex);
        Assert.AreEqual(24, save.battleModeManStageWins.Length);
    }

    [Test]
    public void EveryIceArenaHangsSnowballsOverABlockThatIsAlwaysThere([Values(0, 1, 2, 3, 4)] int variant)
    {
        var layout = BuiltInArenas.Layout(BuiltInArenas.Ice, variant);
        int balls = 0;
        for (int x = 0; x < CustomStage.Width; x++)
        {
            if (layout.Gimmick(x, 0) != StageGimmick.SnowBall) continue;
            balls++;
            Assert.IsTrue(layout.IsFixedBlock(x), $"{variant} at {x}");
        }
        Assert.AreEqual(variant == 0 ? 1 : 2, balls);
    }

    [Test]
    public void EveryCastleHasItsGuestsAwayFromThePlayers([Values(0, 1, 2, 3, 4)] int variant)
    {
        var foes = BuiltInArenas.Foes(BuiltInArenas.Castle, variant);
        Assert.GreaterOrEqual(foes.Count, 2);
        if (variant == 0) Assert.IsTrue(foes.Count == 4 && foes.TrueForAll(foe => foe.kind == "MiniBaloon"));
        var rows = BattleArenaLayout.Map(BuiltInArenas.Castle, variant);
        foreach (var (cell, kind) in foes)
        {
            var prefab = StageFoe.Load(kind)?.prefab;
            Assert.IsNotNull(prefab, kind);
            Assert.IsNotEmpty(BattleFoes.Pictures(prefab), kind);
            for (int y = 0; y < CustomStage.Height; y++)
            for (int x = 0; x < CustomStage.Width; x++)
                if (rows[y][x] is >= '1' and <= '6') Assert.GreaterOrEqual(Mathf.Abs(x - cell.x) + Mathf.Abs(y - cell.y), 3, $"{kind} at {cell}, player at ({x}, {y})");
            for (int seed = 1; seed < 20; seed++)
                CollectionAssert.DoesNotContain(BattleArenaLayout.PlacementCells(variant, seed, BuiltInArenas.Castle), new Vector3Int(cell.x, cell.y, 0));
        }
        for (int stage = 1; stage < BuiltInArenas.Castle; stage++) Assert.IsEmpty(BuiltInArenas.Foes(stage, variant));
    }

    [Test]
    public void DrawnArenasUseOnlyCompletePiecesOfTheirOwnLook([Values(22, 23, 24)] int stage, [Values(0, 1, 2, 3, 4)] int variant)
    {
        var layout = BuiltInArenas.Layout(stage, variant);
        Assert.IsEmpty(layout.Issues);
        var rows = BattleArenaLayout.Map(stage, variant);
        int pieces = 0;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            char symbol = rows[y][x];
            if (symbol is '#' or '.' or '+' or >= '1' and <= '6') continue;
            if (BuiltInArenas.IsFoe(symbol))
            {
                Assert.AreEqual(CustomStage.Empty, layout.Gimmick(x, y));
                pieces++;
                continue;
            }
            pieces++;
            Assert.AreEqual(symbol, layout.Gimmick(x, y), $"{stage}-{variant} at ({x}, {y})");
        }
        Assert.Greater(pieces, 3);
        // Only what the campaign stage owns. The original keeps to the current and the variants add the rest.
        string allowed = stage == 22 ? variant == 0 ? "Izo" : "Izoq" : stage == 24 ? "LMBEXsK" : variant == 0 ? "ey" : "eyXK^>v<";
        for (int i = 0; i < CustomStage.Cells; i++)
            Assert.IsTrue(layout.Stage.gimmicks[i] == CustomStage.Empty || allowed.Contains(layout.Stage.gimmicks[i]), layout.Stage.gimmicks[i].ToString());
        if (stage == 22) foreach (char symbol in variant == 0 ? "Izo" : "qo") Assert.IsTrue(layout.Has(symbol));
        Assert.IsFalse(layout.Stage.Has(CustomStage.Effect.Wind));
        Assert.IsTrue(layout.Uses(StageGimmick.Hazards));
        Assert.AreEqual(stage.ToString(), layout.Stage.ground);
        Assert.IsTrue(StageTiles.HasFrame(layout.Stage.frame) && StageTiles.Frame(layout.Stage.frame));
        // The editor hands out a copy, never the arena itself.
        var copy = StageTemplates.FromArena(stage, variant);
        Assert.AreNotSame(layout.Stage, copy);
        Assert.AreEqual(layout.Stage.gimmicks, copy.gimmicks);
        Assert.AreNotEqual(layout.Stage.id, copy.id);
    }

    [Test]
    public void FragileFloorsLetPlayersWalkUntilTheyBreak()
    {
        var art = StageGimmickArt.Get();
        foreach (var tile in new[] { art.fragile, art.ice[0], art.ice[1] })
            Assert.AreEqual(UnityEngine.Tilemaps.Tile.ColliderType.None, ((UnityEngine.Tilemaps.Tile)tile).colliderType, tile.name);
        foreach (var tile in new[] { art.hole, art.ice[2] })
            Assert.AreNotEqual(UnityEngine.Tilemaps.Tile.ColliderType.None, ((UnityEngine.Tilemaps.Tile)tile).colliderType, tile.name);
    }

    [Test]
    public void BrokenFloorWaitsUntilThePlayerCanStillWalkAway()
    {
        // The box of 0.6 tiles that every step needs must be free of the new wall.
        for (float away = 0f; away <= 1f; away += 0.05f)
        {
            bool free = away - 0.3f > 0.5f;
            foreach (var side in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
                if (StageHazards.Clears(side * away, Vector2.zero)) Assert.IsTrue(free, $"{side} {away}");
        }
        foreach (var side in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
            Assert.IsTrue(StageHazards.Clears(side, Vector2.zero), "The next tile is always far enough.");
    }

    [Test]
    public void SnowmenTakeTurnsAndStandOnTheFloorBelow()
    {
        var stage = CustomStage.Blank("");
        stage.ground = stage.wall = "22";
        var layout = new CustomLayout(stage);
        var theme = StageTiles.Theme("22");
        Assert.AreSame(theme.otherWall, StageTiles.Wall(stage, 1, 1));
        Assert.AreSame(theme.wall, StageTiles.Wall(stage, 3, 1));
        Assert.AreSame(theme.otherWallFoot, StageTiles.Ground(layout, 1, 2));
        Assert.AreSame(theme.wallFoot, StageTiles.Ground(layout, 3, 2));
        Assert.AreSame(theme.ground, StageTiles.Ground(layout, 2, 2));
        Assert.AreSame(theme, StageTiles.Theme("3-5"), "Stages made before the arena keep their look.");
    }

    [Test]
    public void ReefDevicesHaveClearLanesAndMatchingWheels([Values(0, 1, 2, 3, 4)] int variant)
    {
        var map = BattleArenaLayout.ReefField[variant];
        bool Wall(Vector2Int p) => p.x is < 0 or > 12 || p.y is < 0 or > 10 || BattleArenaLayout.IsWall(variant, p.x, p.y, 20);
        var wheels = new Dictionary<Vector2Int, int>();
        int devices = 0;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            char device = BattleArenaLayout.ReefDevice(variant, x, y);
            if (device == '.') continue;
            devices++;
            var cell = new Vector2Int(x, y);
            if (device == 'G')
            {
                var room = new Vector4(-7.5f, -7.3f, 5.5f, 4.9f);
                foreach (var direction in new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left })
                {
                    var landing = BattleMode20ReefController.GeyserLanding(new Vector2Int(x - 7, 4 - y), direction, room);
                    Assert.IsFalse(Wall(new Vector2Int(landing.x + 7, 4 - landing.y)), $"Geyser {cell} toward {direction}");
                }
                continue;
            }

            // Rows grow downward, so the vertical flow is flipped here.
            var flow = BattleArenaLayout.ReefStep(device);
            var step = new Vector2Int(flow.x, -flow.y);
            foreach (int side in new[] { 1, -1 })
            {
                var wheel = cell + new Vector2Int(step.y, -step.x) * side;
                Assert.AreEqual('#', map[wheel.y][wheel.x]);
                Assert.AreEqual(side, wheels.TryGetValue(wheel, out int spin) ? spin : side, $"Wheel {wheel} turns both ways");
                wheels[wheel] = side;
                var lane = cell + step * side;
                Assert.IsTrue(!Wall(lane) && BattleArenaLayout.IsReserved(variant, lane.x, lane.y, 20), $"Lane {lane}");
            }
            for (var next = cell + step; !Wall(next); next += step)
                Assert.AreNotEqual('G', map[next.y][next.x], $"Current {cell} fights a geyser");
        }
        Assert.Greater(devices, 0);
    }

    [Test]
    public void ReefGeyserFlightsAlwaysArcAndOnlyChangeSidesOffScreen([Values(0, 1, 2, 3, 4)] int variant)
    {
        var room = new Vector4(-7.5f, -7.3f, 5.5f, 4.9f);
        // The part of the arena camera below the HUD, plus half a player on every side.
        bool Visible(Vector2 p) => p.x is > -9.5f and < 7.5f && p.y is > -7.5f and < 5.8f;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            if (BattleArenaLayout.ReefDevice(variant, x, y) != 'G') continue;
            var start = new Vector2(x - 7, 4 - y);
            foreach (var direction in new[] { Vector2.zero, Vector2.up, Vector2.right, Vector2.down, Vector2.left })
            {
                string label = $"Geyser {start} toward {direction}";
                var end = start + direction * GeyserLauncherBootstrap.LaunchTiles;
                var landing = PlayerLaunchArc.Wrap(end, true, room, 1f);
                bool crosses = landing != end;
                var arc = new PlayerLaunchArc { kind = PlayerLaunchArc.LaunchKind.Geyser, start = start, end = end, height = 3f,
                    duration = crosses ? SpringLauncher.ArenaCrossingSeconds : .75f, tileSize = 1f, bounded = true, room = room };
                Vector2 At(float time) => arc.Ground(time) + Vector2.up * arc.Height(time);
                Assert.Less(Vector2.Distance(start, At(0f)), .001f, label);
                Assert.Less(Vector2.Distance(landing, At(arc.duration)), .001f, label);
                const float frame = 1f / 60f;
                float peak = 0f;
                int cuts = 0;
                Vector2 previous = At(0f);
                for (float time = frame; time <= arc.duration + frame; time += frame)
                {
                    Vector2 now = At(time);
                    peak = Mathf.Max(peak, arc.Height(time));
                    if (Vector2.Distance(previous, now) > .5f)
                    {
                        cuts++;
                        Assert.IsFalse(Visible(previous) || Visible(now), $"{label} jumps from {previous} to {now}");
                    }
                    previous = now;
                }
                Assert.AreEqual(crosses ? 1 : 0, cuts, label);
                Assert.GreaterOrEqual(peak, 1.49f, label);
            }
        }
    }

    [Test]
    public void GameStartRemovesOnlyFinishedUpdateLeftovers()
    {
        string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sb6-leftovers-" + System.Guid.NewGuid().ToString("N"));
        string Folder(string name, string extra = "download.zip")
        {
            string path = System.IO.Path.Combine(root, name);
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(path, "backup"));
            System.IO.File.WriteAllText(System.IO.Path.Combine(path, "Updater.exe"), "x");
            System.IO.File.WriteAllText(System.IO.Path.Combine(path, extra), "x");
            return path;
        }
        try
        {
            string old = Folder("SB6Updater-" + new string('a', 32)), running = Folder("SB6Updater-" + new string('b', 32));
            string recovery = Folder("SB6Updater-" + new string('c', 32), "recovery-needed.txt");
            string linux = Folder("SB6Updater-abc_1234"), personal = Folder("SB6Updater-my notes");
            using (System.IO.File.Open(System.IO.Path.Combine(running, "Updater.exe"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read))
                Assets.Scripts.Netcode.GameUpdateController.RemoveUpdateLeftovers(root, System.DateTime.UtcNow);
            Assert.IsFalse(System.IO.Directory.Exists(old));
            foreach (string kept in new[] { running, recovery, linux, personal }) Assert.IsTrue(System.IO.Directory.Exists(kept), kept);
            Assets.Scripts.Netcode.GameUpdateController.RemoveUpdateLeftovers(root, System.DateTime.UtcNow.AddHours(3));
            Assert.IsFalse(System.IO.Directory.Exists(linux));
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    [Test]
    public void ReefComKnowsBlastsCrossTheGeysers()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        var root = new GameObject("Reef COM", typeof(Grid));
        try
        {
            var walls = new GameObject("Walls", typeof(Tilemap));
            walls.transform.SetParent(root.transform, false);
            var reef = root.AddComponent<BattleMode20ReefController>();
            foreach (var (field, value) in new (string, object)[] { ("variant", 2), ("origin", new Vector3Int(-7, 4, 0)),
                         ("walls", walls.GetComponent<Tilemap>()), ("devices", new List<Vector2Int> { new(-5, 2) }) })
                typeof(BattleMode20ReefController).GetField(field, hidden).SetValue(reef, value);
            var holder = new GameObject("Game");
            holder.transform.SetParent(root.transform, false);
            holder.SetActive(false);
            var game = holder.AddComponent<GameManager>();
            var player = new GameObject("COM", typeof(Rigidbody2D), typeof(CircleCollider2D));
            player.transform.SetParent(root.transform, false);
            player.SetActive(false);
            player.AddComponent<MovementController>();
            var com = player.AddComponent<BattleModeComController>();
            typeof(BattleModeComController).GetField("gameManager", hidden).SetValue(com, game);
            var reach = typeof(BattleModeComController).GetMethod("IsBombBlastReachingTile", hidden);
            bool Burns(Vector2Int tile) => (bool)reach.Invoke(com, new object[] { null, new Vector2Int(-7, 2), tile, 5 });

            Assert.IsTrue(Burns(new Vector2Int(-5, 2)), "Without the reef this is ordinary floor.");
            game.Reef = reef;
            Assert.IsTrue(Burns(new Vector2Int(-6, 2)));
            Assert.IsTrue(Burns(new Vector2Int(-5, 2)), "Charging on a geyser is not a shelter.");
            Assert.IsTrue(Burns(new Vector2Int(-4, 2)), "The blast goes on behind it.");
            Assert.IsTrue(reef.HasDeviceWithin(new Vector2Int(-3, 0), 4));
            Assert.IsFalse(reef.HasDeviceWithin(new Vector2Int(-3, 0), 3));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void UrchinsRestLongerAndMoveAtUnevenTimes()
    {
        var tile = UnityEditor.AssetDatabase.LoadAssetAtPath<AnimatedTile>("Assets/Tiles/World3/Stage_3-3/Reef/Urchin_0.asset");
        var method = typeof(AnimatedTile).GetMethod("RestedSprites", BindingFlags.Static | BindingFlags.NonPublic);
        Sprite[] Roll(int seed) => (Sprite[])method.Invoke(null, new object[] { tile.m_AnimatedSprites, seed });
        var rest = tile.m_AnimatedSprites[0];
        for (int seed = 0; seed < 20; seed++)
        {
            var frames = Roll(seed);
            CollectionAssert.AreEqual(frames, Roll(seed));
            var starts = new List<int>();
            for (int i = 1; i < frames.Length; i++)
                if (frames[i] != rest && frames[i - 1] == rest && (starts.Count == 0 || i - starts[^1] > 6)) starts.Add(i);
            Assert.GreaterOrEqual(starts.Count, 2);
            for (int i = 1; i < starts.Count; i++) Assert.GreaterOrEqual(starts[i] - starts[i - 1], 35);
        }
        CollectionAssert.AreNotEqual(Roll(1), Roll(2));
    }

    // The reef art was redrawn over the same cells: every piece still has to stop the players and the fire.
    [Test]
    public void ReefBorderIsSolidAndItsUrchinsMove([Values("BattleMode_20", "Stage_3-3")] string name)
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene($"Assets/Scenes/{name}.unity");
        try
        {
            Tilemap walls = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var map in root.GetComponentsInChildren<Tilemap>(true)) if (map.name == "Indestructibles") walls = map;
            int solid = 0, reef = 0, urchins = 0;
            foreach (var cell in walls.cellBounds.allPositionsWithin)
            {
                var tile = walls.GetTile(cell);
                if (!tile) continue;
                solid++;
                if (!UnityEditor.AssetDatabase.GetAssetPath(tile).Contains("/Stage_3-3/Reef/")) continue;
                reef++;
                Assert.IsTrue(walls.GetSprite(cell), cell.ToString());
                Assert.AreEqual(Tile.ColliderType.Grid, walls.GetColliderType(cell), cell.ToString());
                if (tile is not AnimatedTile urchin) continue;
                urchins++;
                Assert.AreEqual(15, urchin.m_AnimatedSprites.Length);
                Assert.Greater(urchin.m_RestGroup, 0);
                CollectionAssert.AllItemsAreNotNull(urchin.m_AnimatedSprites);
            }
            Assert.AreEqual(name == "Stage_3-3" ? 396 : 108, solid);
            Assert.AreEqual(name == "Stage_3-3" ? 335 : 78, reef);
            Assert.Greater(urchins, 0);
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void ReefSceneWiresEveryDeviceAndDrawsThemAboveTheSand()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleMode_20.unity");
        try
        {
            BattleMode20ReefController reef = null;
            GameManager game = null;
            var orders = new Dictionary<string, int>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!reef) reef = root.GetComponentInChildren<BattleMode20ReefController>(true);
                if (!game) game = root.GetComponentInChildren<GameManager>(true);
                foreach (var layer in root.GetComponentsInChildren<TilemapRenderer>(true)) orders[layer.name] = layer.sortingOrder;
            }
            var currents = (GameObject[])typeof(BattleMode20ReefController).GetField("currents", hidden).GetValue(reef);
            Assert.AreEqual(BattleArenaLayout.ReefFlows.Length, currents.Length);
            for (int i = 0; i < currents.Length; i++)
            {
                Assert.IsFalse(currents[i].activeSelf);
                var direction = typeof(WaterCycleCurrent).GetField("direction", hidden).GetValue(currents[i].GetComponent<WaterCycleCurrent>());
                Assert.AreEqual(BattleArenaLayout.ReefStep(BattleArenaLayout.ReefFlows[i]), direction switch
                {
                    WaterCycleCurrent.CurrentDirection.Up => Vector2Int.up,
                    WaterCycleCurrent.CurrentDirection.Down => Vector2Int.down,
                    WaterCycleCurrent.CurrentDirection.Left => Vector2Int.left,
                    _ => Vector2Int.right
                });
                int order = currents[i].GetComponent<SpriteRenderer>().sortingOrder;
                Assert.Greater(order, orders["Ground"]);
                Assert.Less(order, orders["Indestructibles"]);
            }
            Assert.IsTrue(typeof(BattleMode20ReefController).GetField("geyser", hidden).GetValue(reef) as GameObject);
            foreach (var type in new[] { typeof(StageAssets.Stage33DestructibleBubbleBurst), typeof(StageAssets.Stage33AmbientBubbleEffect) })
                Assert.IsTrue((bool)type.GetField("localOnly", hidden).GetValue(game.GetComponent(type)));
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void PyramidSandFlowsToOpenFloorAndEveryBiteStaysReachable([Values(0, 1, 2, 3, 4)] int variant)
    {
        var map = BattleArenaLayout.PyramidField[variant];
        bool Open(Vector2Int p) => p.x is >= 0 and <= 12 && p.y is >= 0 and <= 10 && !BattleArenaLayout.IsWall(variant, p.x, p.y, 21);
        int worms = 0, sand = 0;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            var cell = new Vector2Int(x, y);
            if (map[y][x] == 'W')
            {
                worms++;
                int bites = 0;
                foreach (var side in new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left })
                {
                    var bite = cell + side * 2;
                    Assert.AreEqual('#', map[y + side.y][x + side.x]);
                    if (!Open(bite)) continue;
                    bites++;
                    Assert.IsTrue(BattleArenaLayout.IsReserved(variant, bite.x, bite.y, 21) && !char.IsDigit(map[bite.y][bite.x]), $"Bite {bite}");
                }
                Assert.GreaterOrEqual(bites, 3);
            }
            char symbol = BattleArenaLayout.PyramidFlow(variant, x, y);
            if (symbol == '.') continue;
            sand++;
            var flow = BattleArenaLayout.ReefStep(symbol);
            var next = cell + new Vector2Int(flow.x, -flow.y);
            Assert.IsTrue(Open(next) && BattleArenaLayout.IsReserved(variant, next.x, next.y, 21) && !char.IsDigit(map[next.y][next.x]), $"Sand {cell}");
            Assert.AreNotEqual(-flow, BattleArenaLayout.ReefStep(BattleArenaLayout.PyramidFlow(variant, next.x, next.y)), $"Sand {cell} is blocked by the next cell");
        }
        Assert.Greater(worms, 0);
        Assert.AreEqual(variant > 0, sand > 0, "Only the original has no quicksand.");
    }

    [Test]
    public void PyramidSceneWiresTheSandWormsAndLocalStorm()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleMode_21.unity");
        try
        {
            BattleMode21PyramidController pyramid = null;
            StageAssets.Stage34SandstormEffect storm = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!pyramid) pyramid = root.GetComponentInChildren<BattleMode21PyramidController>(true);
                if (!storm) storm = root.GetComponentInChildren<StageAssets.Stage34SandstormEffect>(true);
            }
            object Read(object owner, string name) => owner.GetType().GetField(name, hidden).GetValue(owner);
            foreach (var (name, count) in new[] { ("pyramid", 9), ("pyramidShadows", 3), ("edges", 3), ("quicksand", 4) })
            {
                var tiles = (TileBase[])Read(pyramid, name);
                Assert.AreEqual(count, tiles.Length, name);
                CollectionAssert.AllItemsAreNotNull(tiles, name);
            }
            // The conveyor reads the flow from the tiles, so both sides must agree on them.
            var sand = (TileBase[])Read(pyramid, "quicksand");
            Assert.IsTrue(pyramid.Belts);
            string[] sides = { "up", "right", "down", "left" };
            for (int i = 0; i < sides.Length; i++) Assert.AreSame(Read(pyramid.Belts, sides[i] + "ConveyorTile"), sand[i]);
            Assert.IsTrue((bool)Read(storm, "localOnly"));
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [Test]
    public void PyramidBitesSkipBlockedCellsAndSandWarnsBeforeCarryingACom()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var instance = typeof(GameManager).GetProperty("Instance");
        var previous = GameManager.Instance;
        var root = new GameObject("Pyramid", typeof(Grid));
        var tile = ScriptableObject.CreateInstance<Tile>();
        var sand = new Tile[4];
        try
        {
            Tilemap Map(string name)
            {
                var map = new GameObject(name, typeof(Tilemap)).GetComponent<Tilemap>();
                map.transform.SetParent(root.transform, false);
                map.tileAnchor = Vector3.zero;
                return map;
            }
            var ground = Map("Ground");
            var walls = Map("Indestructibles");
            var blocks = Map("Destructibles");

            var worm = new GameObject("Worm");
            worm.SetActive(false);
            worm.transform.SetParent(root.transform, false);
            var hazard = worm.AddComponent<StageAssets.Stage34BigWormHazard>();
            hazard.ConfigureArena(0, new Vector2(-1f, 0f), walls, blocks);
            var pick = hazard.GetType().GetMethod("TryPickAttackPoint", hidden);
            bool Picks() => (bool)pick.Invoke(hazard, new object[] { null });
            Assert.IsTrue(Picks());
            foreach (var cell in new[] { new Vector3Int(-3, 0, 0), new Vector3Int(1, 0, 0), new Vector3Int(-1, 2, 0) }) walls.SetTile(cell, tile);
            Assert.IsTrue(Picks(), "One mouth is still open.");
            blocks.SetTile(new Vector3Int(-1, -2, 0), tile);
            Assert.IsFalse(Picks(), "A block shields the last bite.");

            var stage = new GameObject("Stage");
            stage.SetActive(false);
            stage.transform.SetParent(root.transform, false);
            stage.AddComponent<GroundTileResolver>();
            var belts = stage.AddComponent<BattleMode5ConveyorController>();
            string[] sides = { "up", "right", "down", "left" };
            for (int i = 0; i < sand.Length; i++)
            {
                sand[i] = ScriptableObject.CreateInstance<Tile>();
                belts.GetType().GetField(sides[i] + "ConveyorTile", hidden).SetValue(belts, sand[i]);
            }
            // Row 2 of the carousel flows right from (-3, 2) and turns down at (1, 2).
            for (int x = -3; x < 1; x++) ground.SetTile(new Vector3Int(x, 2, 0), sand[1]);
            ground.SetTile(new Vector3Int(1, 2, 0), sand[2]);
            belts.ConfigureArenaTiles(ground, blocks, walls);
            Assert.IsTrue(belts.enabled);
            Assert.IsTrue(belts.TryGetConveyorMotion(new Vector2(-2f, 2f), out var motion, out float speed));
            Assert.AreEqual(Vector2.right, motion);
            Assert.AreEqual(1.25f, speed);

            var pyramid = stage.AddComponent<BattleMode21PyramidController>();
            walls.ClearAllTiles();
            foreach (var (field, value) in new (string, object)[] { ("variant", 1), ("origin", new Vector3Int(-7, 4, 0)), ("walls", walls), ("belts", belts) })
                pyramid.GetType().GetField(field, hidden).SetValue(pyramid, value);
            var managers = new GameObject("Manager");
            managers.SetActive(false);
            managers.transform.SetParent(root.transform, false);
            var game = managers.AddComponent<GameManager>();
            game.Pyramid = pyramid;
            game.ArenaWarnings = new BattleArenaWarnings(new Vector2Int(-7, 4));
            instance.SetValue(null, game);
            var player = new GameObject("COM", typeof(Rigidbody2D), typeof(CircleCollider2D));
            player.SetActive(false);
            player.transform.SetParent(root.transform, false);
            var movement = player.AddComponent<MovementController>();
            var ability = player.AddComponent<BattleModeComStage21SandAbility>();
            typeof(BattleModeComShortcutAbility).GetField("movement", hidden).SetValue(ability, movement);
            stage.SetActive(true);

            var upstream = new Vector2Int(-2, 2);
            Assert.IsFalse(ability.TryGetDangerSeconds(upstream, out _));
            game.ArenaWarnings.Announce(new Vector2Int(-1, 2), Time.time, 1f, 0.5f);
            Assert.IsTrue(ability.TryGetDangerSeconds(upstream, out float danger), "The sand would carry the COM into the bite.");
            Assert.AreEqual(1f, danger, 0.01f);
            Assert.IsFalse(ability.TryGetDangerSeconds(new Vector2Int(0, 2), out _), "The flow leads away from it.");
            Assert.AreEqual('>', pyramid.Flow(upstream));
            walls.SetTile(new Vector3Int(-2, 2, 0), tile);
            Assert.AreEqual('.', pyramid.Flow(upstream), "A fallen wall stops the sand.");
        }
        finally
        {
            instance.SetValue(null, previous);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(tile);
            foreach (var item in sand) if (item) Object.DestroyImmediate(item);
        }
    }

    [Test]
    public void ArenaWarningsShareImpactTimeAndExpireAfterLastFlame()
    {
        var warnings = new BattleArenaWarnings(new Vector2Int(-7, 4));
        var tile = new Vector2Int(5, -6);
        warnings.Announce(tile, 1f, 1.5f, 0.5f);
        warnings.Announce(tile, 1.25f, 1.5f, 0.5f);
        Assert.AreEqual(0.5f, warnings.Seconds(tile, 2f));
        Assert.AreEqual(0f, warnings.Seconds(tile, 3.1f));
        Assert.IsTrue(float.IsPositiveInfinity(warnings.Seconds(tile, 3.25f)));
        Assert.IsTrue(float.IsPositiveInfinity(warnings.Seconds(tile + Vector2Int.left, 2f)));
        Assert.IsTrue(float.IsPositiveInfinity(warnings.Seconds(tile + Vector2Int.right, 2f)));
    }

    [Test]
    public void ArenaHazardsAvoidLandedAndFallingSuddenDeathTiles()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var root = new GameObject("Closing arena", typeof(Grid));
        var tile = ScriptableObject.CreateInstance<Tile>();
        try
        {
            var walls = new GameObject("Indestructibles", typeof(Tilemap)).GetComponent<Tilemap>();
            walls.transform.SetParent(root.transform, false);
            Vector3Int landed = Vector3Int.zero, falling = Vector3Int.right, free = Vector3Int.up;
            walls.SetTile(landed, tile);
            var closing = root.AddComponent<BattleSuddenDeathController>();
            typeof(BattleSuddenDeathController).GetField("indestructibleTilemap", hidden).SetValue(closing, walls);
            ((Dictionary<Vector3Int, float>)typeof(BattleSuddenDeathController)
                .GetField("activeFallingCellApplyTimes", hidden).GetValue(closing))[falling] = Time.time + 0.4f;

            var volcano = root.AddComponent<StageAssets.Stage32VolcanoEyesAnimator>();
            var kind = typeof(StageAssets.Stage32VolcanoEyesAnimator);
            kind.GetField("arenaIndex", hidden).SetValue(volcano, 0);
            kind.GetField("suddenDeath", hidden).SetValue(volcano, closing);
            var targets = (List<Vector2>)kind.GetField("availableTargets", hidden).GetValue(volcano);
            foreach (var cell in new[] { landed, falling, free }) targets.Add(walls.GetCellCenterWorld(cell));
            var take = kind.GetMethod("TryTakeTarget", hidden);
            var picked = new object[1];
            Assert.IsTrue((bool)take.Invoke(volcano, picked));
            Assert.AreEqual((Vector2)walls.GetCellCenterWorld(free), (Vector2)picked[0]);
            Assert.IsFalse((bool)take.Invoke(volcano, picked));

            var trail = root.AddComponent<Assets.Scripts.Explosions.BoilerPowderTrailIgniterPrefab>();
            trail.GetType().GetField("arena", hidden).SetValue(trail, true);
            trail.GetType().GetField("suddenDeath", hidden).SetValue(trail, closing);
            trail.GetType().GetField("groundTilemap", hidden).SetValue(trail, walls);
            var entries = new List<Assets.Scripts.Explosions.BoilerPowderTrailIgniterPrefab.PowderTileEntry>();
            foreach (var cell in new[] { landed, free, falling }) entries.Add(new() { x = cell.x, y = cell.y });
            trail.GetType().GetField("orderedTiles", hidden).SetValue(trail, entries);
            Assert.IsNull(trail.FindSmothered());
            typeof(BattleSuddenDeathController).GetField("suddenDeathStarted", hidden).SetValue(closing, true);
            CollectionAssert.AreEqual(new[] { landed, falling }, trail.FindSmothered());
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(tile);
        }
    }

    [Test]
    public void MazeComJumpsAcrossStoneOnlyWhileMounted()
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var instance = typeof(GameManager).GetProperty("Instance");
        var previous = GameManager.Instance;
        var root = new GameObject("Maze", typeof(Grid));
        var tile = ScriptableObject.CreateInstance<Tile>();
        try
        {
            Tilemap Map(string name)
            {
                var map = new GameObject(name, typeof(Tilemap)).GetComponent<Tilemap>();
                map.transform.SetParent(root.transform, false);
                map.tileAnchor = Vector3.zero;
                return map;
            }
            var ground = Map("Ground");
            var walls = Map("Indestructibles");
            var blocks = Map("Destructibles");
            for (int x = -7; x <= 5; x++) for (int y = -6; y <= 4; y++) ground.SetTile(new Vector3Int(x, y, 0), tile);
            walls.SetTile(Vector3Int.right, tile);
            walls.SetTile(new Vector3Int(2, 0, 0), tile);
            blocks.SetTile(Vector3Int.up, tile);
            for (int x = -7; x < 0; x++) walls.SetTile(new Vector3Int(x, 0, 0), tile);

            var managers = new GameObject("Manager");
            managers.transform.SetParent(root.transform, false);
            managers.SetActive(false);
            var game = managers.AddComponent<GameManager>();
            game.groundTilemap = ground;
            game.indestructibleTilemap = walls;
            game.destructibleTilemap = blocks;
            instance.SetValue(null, game);

            var player = new GameObject("COM", typeof(Rigidbody2D), typeof(CircleCollider2D));
            player.transform.SetParent(root.transform, false);
            player.SetActive(false);
            var movement = player.AddComponent<MovementController>();
            movement.obstacleMask = 0;
            var com = player.AddComponent<BattleModeComController>();
            foreach (var (field, value) in new (string, object)[] { ("movement", movement), ("groundTilemap", ground),
                         ("indestructibleTilemap", walls), ("destructibleTilemap", blocks) })
                typeof(BattleModeComController).GetField(field, hidden).SetValue(com, value);
            var ability = player.AddComponent<BattleModeComStage16MazeJumpAbility>();
            typeof(BattleModeComShortcutAbility).GetField("movement", hidden).SetValue(ability, movement);
            var find = ability.GetType().GetMethod("TryGetLanding", hidden);
            (bool, Vector2Int) Land(Vector2Int direction)
            {
                var values = new object[] { com, Vector2Int.zero, direction, null, null };
                return ((bool)find.Invoke(ability, values), (Vector2Int)values[3]);
            }
            var mounted = typeof(MovementController).GetField("isMounted", hidden);

            Assert.AreEqual((true, new Vector2Int(3, 0)), Land(Vector2Int.right), "Both stones are crossed.");
            Assert.AreEqual((true, new Vector2Int(0, 2)), Land(Vector2Int.up), "On foot a mushroom can be crossed.");
            Assert.IsFalse(Land(Vector2Int.down).Item1, "Open floor needs no jump.");
            Assert.IsFalse(Land(Vector2Int.left).Item1, "No landing before the border.");
            mounted.SetValue(movement, true);
            Assert.AreEqual((true, new Vector2Int(3, 0)), Land(Vector2Int.right), "A mounted COM still crosses stone.");
            Assert.IsFalse(Land(Vector2Int.up).Item1, "Mounted Y in front of a mushroom belongs to the mount.");
        }
        finally
        {
            instance.SetValue(null, previous);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(tile);
        }
    }

    [Test]
    public void VolcanoArenaDrawsLandedTilesAboveItsFloor()
    {
        // The floor stays under every wall here. Equal orders let it hide the
        // Sudden Death tiles that land on it.
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleMode_19.unity");
        try
        {
            GameManager game = null;
            var orders = new Dictionary<string, int>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!game) game = root.GetComponentInChildren<GameManager>(true);
                foreach (var layer in root.GetComponentsInChildren<TilemapRenderer>(true))
                    orders[layer.name] = layer.sortingOrder;
            }
            Assert.IsNotNull(game);
            Assert.Less(orders["Ground"], orders["Indestructibles"]);
            Assert.AreEqual(17, game.groundShadowIgnoredTiles.Length);
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [TestCase("Stage_3-2", true)]
    [TestCase("BattleMode_19", true)]
    [TestCase("BattleMode_18", false)]
    public void VolcanoArenaSharesCampaignHeatPass(string scene, bool heated)
    {
        var feature = ScriptableObject.CreateInstance<StageHeatDistortionRendererFeature>();
        var material = new Material(Shader.Find("Hidden/Stage Heat Distortion"));
        try
        {
            typeof(StageHeatDistortionRendererFeature)
                .GetField("heatDistortionMaterial", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(feature, material);
            Assert.AreEqual(heated ? material : null, feature.GetSceneDistortionMaterial(scene));
        }
        finally
        {
            Object.DestroyImmediate(material);
            Object.DestroyImmediate(feature);
        }
    }

    [Test]
    public void VolcanoReplicaCannotGainImpactAuthorityWhileDisconnecting()
    {
        var mode = Assets.Scripts.Netcode.NetSync.Mode;
        var root = new GameObject("Volcano teardown", typeof(Grid));
        root.SetActive(false);
        try
        {
            var floor = new GameObject("Floor");
            floor.transform.SetParent(root.transform);
            var animator = root.AddComponent<StageAssets.Stage32VolcanoEyesAnimator>();
            Assets.Scripts.Netcode.NetSync.Mode = Assets.Scripts.Netcode.NetSync.NetMode.Client;
            animator.ConfigureArena(0, floor.AddComponent<Tilemap>(), Vector3Int.zero);
            Assert.IsFalse(animator.CanSimulate);
            Assets.Scripts.Netcode.NetSync.Mode = Assets.Scripts.Netcode.NetSync.NetMode.Offline;
            Assert.IsFalse(animator.CanSimulate);
        }
        finally
        {
            Assets.Scripts.Netcode.NetSync.Mode = mode;
            Object.DestroyImmediate(root);
        }
    }

    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(3, 1)]
    [TestCase(4, 2)]
    public void VolcanoCratersHaveSolidFootprints(int variant, int expected)
    {
        int count = 0;
        var cells = new HashSet<Vector2Int>();
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            if (BattleArenaLayout.VolcanoField[variant][y][x] != 'O') continue;
            count++;
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                Assert.IsTrue(cells.Add(new Vector2Int(x + dx, y + dy)));
                Assert.IsTrue(BattleArenaLayout.IsWall(variant, x + dx, y + dy, 19));
            }
        }
        Assert.AreEqual(expected, count);
    }

    [TestCase(0, 1)]
    [TestCase(1, 2)]
    [TestCase(2, 1)]
    [TestCase(3, 2)]
    [TestCase(4, 2)]
    public void BoilerTrailIsContinuousAndSocketsStayClear(int variant, int count)
    {
        var route = new SortedDictionary<char, Vector2Int>();
        var map = BattleArenaLayout.BoilerRoom[variant];
        int sockets = 0;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
        {
            char c = map[y][x];
            if (c == '!')
            {
                Assert.AreEqual('O', map[y - 1][x]);
                sockets++;
            }
            else if (c is >= 'a' and <= 'z') route.Add(c, new Vector2Int(x, y));
            else continue;
            Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 18));
            Assert.IsTrue(BattleArenaLayout.IsReserved(variant, x, y, 18));
        }
        Assert.AreEqual(count, sockets);
        Assert.IsNotEmpty(route);
        // Both exits of every sprite must touch the next rail or a permanent
        // stop. A random soft block cannot guarantee an endpoint every round.
        foreach (var pair in route)
        {
            var p = pair.Value;
            int shape = BattleMode18BoilerController.Preview(variant, p.x, p.y);
            int stops = 0, links = 0;
            void Check(int x, int y)
            {
                Assert.That(x, Is.InRange(0, 12));
                Assert.That(y, Is.InRange(0, 10));
                if (BattleArenaLayout.IsWall(variant, x, y, 18)) stops++;
                else
                {
                    Assert.AreEqual(1, Mathf.Abs(map[y][x] - pair.Key), $"Open rail at {p}");
                    links++;
                }
            }
            if (shape is 0 or 5 or 6) Check(p.x - 1, p.y);
            if (shape is 0 or 4 or 7) Check(p.x + 1, p.y);
            if (shape is 2 or 6 or 7) Check(p.x, p.y - 1);
            if (shape is 2 or 4 or 5) Check(p.x, p.y + 1);
            Assert.AreEqual(2, links + stops);
            Assert.AreEqual(pair.Key == 'a' || pair.Key == 'a' + route.Count - 1 ? 1 : 0, stops);
        }
        for (int j = 1; j < route.Count; j++)
            Assert.AreEqual(1, (route[(char)('a' + j)] - route[(char)('a' + j - 1)]).sqrMagnitude);
    }

    [TestCase(1, 0, 30)]
    [TestCase(1, 1, 34)]
    [TestCase(1, 2, 44)]
    [TestCase(1, 3, 30)]
    [TestCase(1, 4, 30)]
    [TestCase(2, 0, 30)]
    [TestCase(2, 1, 42)]
    [TestCase(2, 2, 44)]
    [TestCase(2, 3, 38)]
    [TestCase(2, 4, 38)]
    [TestCase(3, 0, 30)]
    [TestCase(3, 1, 30)]
    [TestCase(3, 2, 30)]
    [TestCase(3, 3, 30)]
    [TestCase(3, 4, 30)]
    [TestCase(4, 0, 30)]
    [TestCase(4, 1, 34)]
    [TestCase(4, 2, 34)]
    [TestCase(4, 3, 36)]
    [TestCase(4, 4, 34)]
    [TestCase(5, 0, 30)]
    [TestCase(5, 1, 30)]
    [TestCase(5, 2, 30)]
    [TestCase(5, 3, 30)]
    [TestCase(5, 4, 30)]
    [TestCase(6, 0, 30)]
    [TestCase(6, 1, 34)]
    [TestCase(6, 2, 34)]
    [TestCase(6, 3, 32)]
    [TestCase(6, 4, 34)]
    [TestCase(8, 0, 30)]
    [TestCase(8, 1, 34)]
    [TestCase(8, 2, 34)]
    [TestCase(8, 3, 34)]
    [TestCase(8, 4, 34)]
    [TestCase(10, 0, 30)]
    [TestCase(10, 1, 42)]
    [TestCase(10, 2, 30)]
    [TestCase(10, 3, 30)]
    [TestCase(10, 4, 30)]
    [TestCase(17, 0, 30)]
    [TestCase(17, 1, 38)]
    [TestCase(17, 2, 40)]
    [TestCase(17, 3, 38)]
    [TestCase(17, 4, 36)]
    [TestCase(22, 0, 30)]
    [TestCase(22, 1, 31)]
    [TestCase(22, 2, 31)]
    [TestCase(22, 3, 34)]
    [TestCase(22, 4, 31)]
    [TestCase(23, 0, 30)]
    [TestCase(23, 1, 30)]
    [TestCase(23, 2, 33)]
    [TestCase(23, 3, 30)]
    [TestCase(23, 4, 31)]
    [TestCase(21, 0, 35)]
    [TestCase(21, 1, 35)]
    [TestCase(21, 2, 40)]
    [TestCase(21, 3, 40)]
    [TestCase(21, 4, 35)]
    [TestCase(20, 0, 30)]
    [TestCase(20, 1, 30)]
    [TestCase(20, 2, 30)]
    [TestCase(20, 3, 30)]
    [TestCase(20, 4, 46)]
    [TestCase(19, 0, 37)]
    [TestCase(19, 1, 41)]
    [TestCase(19, 2, 46)]
    [TestCase(19, 3, 41)]
    [TestCase(19, 4, 48)]
    [TestCase(18, 0, 36)]
    [TestCase(18, 1, 40)]
    [TestCase(18, 2, 36)]
    [TestCase(18, 3, 40)]
    [TestCase(18, 4, 40)]
    [TestCase(15, 0, 30)]
    [TestCase(15, 1, 36)]
    [TestCase(15, 2, 34)]
    [TestCase(15, 3, 38)]
    [TestCase(15, 4, 35)]
    [TestCase(14, 0, 32)]
    [TestCase(14, 1, 38)]
    [TestCase(14, 2, 38)]
    [TestCase(14, 3, 35)]
    [TestCase(14, 4, 38)]
    [TestCase(13, 0, 30)]
    [TestCase(13, 1, 34)]
    [TestCase(13, 2, 34)]
    [TestCase(13, 3, 34)]
    [TestCase(13, 4, 34)]
    [TestCase(12, 0, 30)]
    [TestCase(12, 1, 30)]
    [TestCase(12, 2, 30)]
    [TestCase(12, 3, 30)]
    [TestCase(12, 4, 30)]
    [TestCase(11, 0, 30)]
    [TestCase(11, 1, 42)]
    [TestCase(11, 2, 30)]
    [TestCase(11, 3, 30)]
    [TestCase(11, 4, 30)]
    [TestCase(9, 0, 30)]
    [TestCase(9, 1, 30)]
    [TestCase(9, 2, 30)]
    [TestCase(9, 3, 30)]
    [TestCase(9, 4, 30)]
    [TestCase(7, 0, 30)]
    [TestCase(7, 1, 34)]
    [TestCase(7, 2, 34)]
    [TestCase(7, 3, 34)]
    [TestCase(7, 4, 34)]
    public void ArenaVariantsKeepSixDistinctStarts(int stage, int variant, int expectedWalls)
    {
        int walls = 0;
        for (int y = 0; y < 11; y++)
        for (int x = 0; x < 13; x++)
            if (BattleArenaLayout.IsWall(variant, x, y, stage)) walls++;
        Assert.AreEqual(expectedWalls, walls);
        // Every lane must join the rest of the arena once all soft blocks are gone.
        var reachable = new HashSet<Vector3Int> { Vector3Int.zero };
        var pending = new Queue<Vector3Int>();
        pending.Enqueue(Vector3Int.zero);
        var directions = new[] { Vector3Int.left, Vector3Int.right, Vector3Int.up, Vector3Int.down };
        while (pending.Count > 0)
        {
            var cell = pending.Dequeue();
            foreach (var direction in directions)
            {
                var next = cell + direction;
                if (next.x >= 0 && next.x < 13 && next.y >= 0 && next.y < 11 &&
                    !BattleArenaLayout.IsWall(variant, next.x, next.y, stage) && reachable.Add(next))
                    pending.Enqueue(next);
            }
        }
        Assert.AreEqual(13 * 11 - walls, reachable.Count);
        var starts = new HashSet<Vector3Int>();
        for (int i = 0; i < 6; i++)
        {
            var p = BattleArenaLayout.Spawn(variant, i, stage);
            Assert.IsTrue(starts.Add(p));
            Assert.IsFalse(BattleArenaLayout.IsWall(variant, p.x, p.y, stage));
            Assert.IsTrue(BattleArenaLayout.IsReserved(variant, p.x, p.y, stage));
        }
    }

    [Test]
    public void TractorsVisitOpenColumnsAndKeepSeparateRoutes([Values(0, 1, 2, 3, 4)] int variant)
    {
        var starts = new List<int>();
        for (int x = 0; x < 13; x++)
        {
            if (BattleMode17TractorController.IsEntry(variant, x)) starts.Add(x);
            if (x % 2 == 0)
                for (int y = 0; y < 11; y++) Assert.IsFalse(BattleArenaLayout.IsWall(variant, x, y, 17));
        }
        Assert.AreEqual(2, starts.Count);
        var rng = new System.Random(17);
        for (int i = 0; i < 100; i++)
        {
            int column = BattleMode17TractorController.NextColumn(starts[0], starts[1], rng);
            Assert.IsFalse(starts.Contains(column));
            Assert.AreEqual(0, column % 2);
            starts[i % 2] = column;
        }
    }

    [Test]
    public void TractorSnapshotKeepsEveryCargoSlotInCollectionOrder()
    {
        var path = new Vector3Int[4];
        uint[] ids = { 42, 0x80000000u, 7, 42, 18, 27, uint.MaxValue, 0, 22, 35, 81 };
        for (int i = 0; i < ids.Length; i++)
            BattleMode17TractorController.WriteCargoId(path, i, ids[i]);
        for (int i = 0; i < ids.Length; i++)
            Assert.AreEqual(ids[i], BattleMode17TractorController.ReadCargoId(path, i));
        Assert.AreEqual(0u, BattleMode17TractorController.ReadCargoId(null, 0));
        Assert.AreEqual(0u, BattleMode17TractorController.ReadCargoId(new Vector3Int[1], 3));
    }

    [Test]
    public void TractorOnlyCollectsAtTheEndOfItsCargo()
    {
        Assert.IsTrue(BattleMode17TractorController.Touches(2, 4.5f, 0, new Vector2(-5, 4)));
        Assert.IsFalse(BattleMode17TractorController.Touches(2, 4.5f, 2, new Vector2(-5, 4)));
        Assert.IsTrue(BattleMode17TractorController.Touches(2, 4.5f, 2, new Vector2(-5, 2)));
        Assert.IsFalse(BattleMode17TractorController.Touches(2, 4.5f, 2, new Vector2(-6, 2)));
    }

    [Test]
    public void MushroomDelaysVaryWithinTheConfiguredInterval()
    {
        var random = new System.Random(16);
        var delays = new HashSet<float>();
        for (int i = 0; i < 32; i++)
        {
            float delay = BattleMode16MushroomRespawn.NextDelay(new Vector2(7f, 13f), random);
            Assert.That(delay, Is.InRange(7f, 13f));
            delays.Add(delay);
        }
        Assert.Greater(delays.Count, 1);
        Assert.AreEqual(10f, BattleMode16MushroomRespawn.NextDelay(new Vector2(10f, 10f), random));
        Assert.That(BattleMode16MushroomRespawn.NextDelay(new Vector2(13f, 7f), random), Is.InRange(7f, 13f));
    }

    [TestCase(0f, 3)]
    [TestCase(0.124f, 3)]
    [TestCase(0.125f, 2)]
    [TestCase(0.25f, 1)]
    [TestCase(0.375f, 0)]
    [TestCase(0.499f, 0)]
    public void MushroomRegrowthReversesTheFourBreakFrames(float elapsed, int expected)
    {
        Assert.AreEqual(expected, BattleMode16MushroomRespawn.ReverseFrame(elapsed, 4));
    }

    [Test]
    public void MazeJumpCanRearmDuringBounceWithoutRepeatingHeldInput()
    {
        bool held = false;
        Assert.IsTrue(MazeJumpAbility.ReadJumpPress(ref held, true, true));
        Assert.IsFalse(MazeJumpAbility.ReadJumpPress(ref held, true, false));
        Assert.IsFalse(MazeJumpAbility.ReadJumpPress(ref held, false, false));
        Assert.IsTrue(MazeJumpAbility.ReadJumpPress(ref held, true, false));
        Assert.IsTrue(MazeJumpAbility.ReadJumpPress(ref held, true, true));
    }

    [Test]
    public void MazeJumpLeavesThroughTheFrameAndReturnsOnTheOppositeSide()
    {
        Assert.IsTrue(MazeJumpAbility.InBounds(new Vector2(5, 4)));
        Assert.IsFalse(MazeJumpAbility.InBounds(new Vector2(6, 4)));
        Assert.IsTrue(MazeJumpAbility.InFrame(new Vector2(6, 4)));
        Assert.IsFalse(MazeJumpAbility.InFrame(new Vector2(7, 4)));
        foreach (var direction in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
        {
            Vector2 cell = new(-1, -1);
            while (MazeJumpAbility.InFrame(cell + direction)) cell += direction;
            Vector2 other = MazeJumpAbility.OppositeFrame(cell, direction);
            Assert.IsTrue(MazeJumpAbility.InFrame(other) && !MazeJumpAbility.InBounds(other), direction.ToString());
            Assert.IsFalse(MazeJumpAbility.InFrame(other - direction), direction.ToString());
            Assert.IsTrue(MazeJumpAbility.InBounds(other + direction), direction.ToString());
        }
    }

    [Test]
    public void VolcanoMountainBlocksEveryCell()
    {
        foreach (string name in new[] { "Vulcano1x1", "Vulcano1x2", "Vulcano1x3", "Vulcano2x1", "Vulcano2x2", "Vulcano2x3", "Vulcano_36", "Vulcano_37", "Vulcano_38" })
        {
            var tile = UnityEditor.AssetDatabase.LoadAssetAtPath<TileBase>("Assets/Sprites/Tiles/3-2/" + name + ".asset");
            Assert.IsNotNull(tile, name);
            var type = tile is Tile plain ? plain.colliderType : ((AnimatedTile)tile).m_TileColliderType;
            Assert.AreEqual(Tile.ColliderType.Grid, type, name);
        }
    }

    [Test]
    public void DiscordPresenceNamesEveryStageAndSeparatesPartyFromSecret()
    {
        string room = new string('a', 32);
        Assert.AreNotEqual(room, DiscordRichPresenceController.PartyIdOf(room));
        Assert.AreEqual("Stage 19: VOLCANO", DiscordRichPresenceController.FormatBattleModeName("BattleMode_19"));
        Assert.AreEqual("Custom Stage", DiscordRichPresenceController.FormatBattleModeName("BattleMode_0"));
        foreach (var scene in UnityEditor.EditorBuildSettings.scenes)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(scene.path);
            string picture = DiscordRichPresenceController.PictureOf(name);
            Assert.That(picture, Does.Match("^[a-z0-9_]{2,32}$"), name);
            FileAssert.Exists("Docs/discord/" + picture + ".png", name);
        }
        for (int world = 1; world <= RogueRun.Worlds; world++) FileAssert.Exists("Docs/discord/" + DiscordRichPresenceController.RoguePicture(world) + ".png");
        FileAssert.Exists("Docs/discord/endless.png");
        foreach (string menu in new[] { "SaveFileMenu", "WorldMap", "SkinSelect", "BattleModeMenu", "OnlineLobby", "BossRush", "Achievements", "ControlsMenu" })
            Assert.AreNotEqual(DiscordRichPresenceController.LargeImageKey, DiscordRichPresenceController.PictureOf(menu), menu);
        Assert.AreEqual("World 2-3: Elite", DiscordRichPresenceController.DescribeRogue(2, RogueRun.EliteRoom));
        Assert.AreEqual("World 1-6: Rival", DiscordRichPresenceController.DescribeRogue(1, RogueRun.RoomsPerWorld));
        Assert.AreEqual("Round 9", DiscordRichPresenceController.DescribeEndless(9));
        Assert.AreEqual("Round 10: Rival", DiscordRichPresenceController.DescribeEndless(10));
    }

    [Test]
    public void BattleVoiceFollowsAudibleFanfareInsteadOfCountdownEnd()
    {
        Assert.AreEqual(2, StageIntroTransition.VoiceCueFrame(new[] { 0.5f, -0.1f, 0.001f, 0f }, 1));
        Assert.AreEqual(2, StageIntroTransition.VoiceCueFrame(new[] { 0f, 0f, 0f, 0.1f, 0f, 0f }, 2));
        Assert.AreEqual(3, StageIntroTransition.VoiceCueFrame(new[] { 1f, 0f, -0.25f }, 1));
    }

    [Test]
    public void BattleCountdownUsesThreeEvenBeats()
    {
        Assert.AreEqual(3, StageIntroTransition.BattleCountdownNumber(StageIntroTransition.BattleCountdownSeconds));
        Assert.AreEqual(2, StageIntroTransition.BattleCountdownNumber(StageIntroTransition.BattleCountdownSeconds / 2));
        Assert.AreEqual(1, StageIntroTransition.BattleCountdownNumber(0.01));
    }

    [Test]
    public void ThePlayerCursorSwaysOnlyAfterItArrives()
    {
        for (float time = 0f; time <= 0.37f; time += 0.01f) Assert.AreEqual(0f, StageIntroTransition.EntranceCursorSway(time));
        var seen = new HashSet<float>();
        int turns = 0;
        float last = 0f, direction = 1f;
        for (float time = 0.38f; time < StageIntroTransition.BattleCountdownSeconds; time += 1f / 60f)
        {
            float sway = StageIntroTransition.EntranceCursorSway(time);
            seen.Add(sway);
            if (sway != last && Mathf.Sign(sway - last) != direction) { direction = -direction; turns++; }
            last = sway;
        }
        CollectionAssert.AreEquivalent(new[] { 0f, 1f, 2f }, seen);
        Assert.GreaterOrEqual(turns, 5, "it goes up and down the whole countdown");
    }

    [Test]
    public void MazeRevengeBombsHaveAnOpenLandingInEveryLane([Values(0, 1, 2, 3, 4)] int variant)
    {
        for (int lane = 0; lane < 24; lane++)
        {
            bool horizontal = lane < 11;
            bool open = false;
            for (int i = 0; i < (horizontal ? 13 : 11); i++)
            {
                int x = horizontal ? i : lane - 11;
                int y = horizontal ? lane : i;
                open |= !BattleArenaLayout.IsWall(variant, x, y, 16) &&
                    BattleArenaLayout.IsReserved(variant, x, y, 16);
            }
            Assert.IsTrue(open, $"Maze {variant}, lane {lane}");
        }
    }

    [Test]
    public void ArenaEveryStartCanHideFromFirstBombEvenWithAllUnreservedCellsBlocked([Values(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24)] int stage, [Values(0, 1, 2, 3, 4)] int variant)
    {
        var root = new GameObject("Arena safety", typeof(Grid));
        root.SetActive(false);
        var tile = ScriptableObject.CreateInstance<Tile>();
        try
        {
            Tilemap Layer(string name)
            {
                var layer = new GameObject(name);
                layer.transform.SetParent(root.transform);
                return layer.AddComponent<Tilemap>();
            }

            var game = root.AddComponent<GameManager>();
            game.groundTile = tile;
            game.indestructibleGroundShadowTile = tile;
            game.groundTilemap = Layer("Ground");
            game.destructibleTilemap = Layer("Destructibles");
            game.indestructibleTilemap = Layer("Indestructibles");
            for (int y = 0; y < 11; y++)
            for (int x = 0; x < 13; x++)
            {
                var cell = new Vector3Int(x - 7, 4 - y, 0);
                if (BattleArenaLayout.IsWall(0, x, y))
                    game.indestructibleTilemap.SetTile(cell, tile);
                else
                {
                    game.groundTilemap.SetTile(cell, tile);
                    game.destructibleTilemap.SetTile(cell, tile);
                }
            }
            var pickups = BattleArenaLayout.Populate(game, variant, 4622, stage);
            if (stage == 1 && variant == BattleArenaLayout.AllItems)
            {
                Assert.AreEqual(75, pickups.Count);
                CollectionAssert.AllItemsAreUnique(pickups);
                Assert.AreEqual(0, game.destructibleTilemap.GetUsedTilesCount());
                foreach (var cell in pickups)
                    Assert.IsTrue(game.groundTilemap.HasTile(cell));
            }
            else
            {
                Assert.IsNull(pickups);
                Assert.AreEqual(stage is not (10 or 11), game.destructibleTilemap.GetUsedTilesCount() > 0);
            }
            AssertFirstBombEscape(game, variant, stage);
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(tile);
        }
    }

    static void AssertFirstBombEscape(GameManager game, int variant, int stage)
    {
        bool Walkable(Vector3Int point)
        {
            var cell = new Vector3Int(point.x - 7, 4 - point.y, 0);
            return game.groundTilemap.HasTile(cell) && !game.indestructibleTilemap.HasTile(cell)
                && !game.destructibleTilemap.HasTile(cell)
                && BattleArenaLayout.IsReserved(variant, point.x, point.y, stage)
                && (stage != 3 || BattleArenaLayout.PowderTile(variant, point.x, point.y) < 0)
                && (stage != 4 || !BattleArenaLayout.IsSpring(variant, point.x, point.y))
                && (stage != 5 || BattleArenaLayout.ConveyorCell(variant, point.x, point.y) is '+' or (>= '1' and <= '6'))
                && (stage is not (10 or 11) || variant != 2 || BattleArenaLayout.ArrowCell(variant, point.x, point.y, stage) is '+' or (>= '1' and <= '6'))
                && (stage is not (10 or 11) || variant != 4 || BattleArenaLayout.PortalColor(variant, point.x, point.y, stage) == '\0')
                && (stage != 14 || BattleArenaLayout.MagnetZoneCell(variant, point.x, point.y) is '+' or (>= '1' and <= '6'))
                && (stage != 13 || !BattleArenaLayout.IsLightSwitch(variant, point.x, point.y))
                && (stage != 12 || BattleArenaLayout.PortalTrack(variant, point.x, point.y) is '+' or (>= '1' and <= '6'))
                && (stage != 9 || BattleArenaLayout.RailTile(variant, point.x, point.y) < 0)
                && (stage != 7 || BattleArenaLayout.PortalColor(variant, point.x, point.y) == '\0');
        }

        var directions = new[] { Vector3Int.left, Vector3Int.right, Vector3Int.up, Vector3Int.down };
        var starts = new HashSet<Vector3Int>();
        for (int i = 0; i < 6; i++)
            starts.Add(BattleArenaLayout.Spawn(variant, i, stage));

        // Same five-step escape budget as SB6 SNES coop4_check.spawn_safety.
        // Plant immediately, assume maximum range and never cross another start.
        for (int slot = 0; slot < 6; slot++)
        {
            var bomb = BattleArenaLayout.Spawn(variant, slot, stage);
            Assert.IsTrue(Walkable(bomb), $"Stage {stage}, variant {variant}, P{slot + 1} starts blocked");
            var seen = new HashSet<Vector3Int>(starts);
            var queue = new Queue<(Vector3Int cell, int steps)>();
            queue.Enqueue((bomb, 0));
            bool safe = false;
            while (queue.Count > 0)
            {
                var (cell, steps) = queue.Dequeue();
                if (cell.x != bomb.x && cell.y != bomb.y)
                {
                    safe = true;
                    break;
                }
                if (steps == 5) continue;
                foreach (var direction in directions)
                {
                    var next = cell + direction;
                    if (next.x < 0 || next.x >= 13 || next.y < 0 || next.y >= 11 ||
                        !seen.Add(next) || !Walkable(next))
                        continue;
                    queue.Enqueue((next, steps + 1));
                }
            }
            Assert.IsTrue(safe, $"Stage {stage}, variant {variant}, P{slot + 1} cannot escape a bomb at {bomb}");
        }
    }

    [TestCase(typeof(BattleModeComBombPassAbility))]
    [TestCase(typeof(BattleModeComControlBombAbility))]
    [TestCase(typeof(BattleModeComControlBombAwarenessAbility))]
    [TestCase(typeof(BattleModeComDestructiblePassAbility))]
    [TestCase(typeof(BattleModeComKickBombAbility))]
    [TestCase(typeof(BattleModeComMagnetBombAwarenessAbility))]
    [TestCase(typeof(BattleModeComPierceBombAwarenessAbility))]
    [TestCase(typeof(BattleModeComPinkLouieJumpAbility))]
    [TestCase(typeof(BattleModeComPurpleLouieBombLineAbility))]
    [TestCase(typeof(BattleModeComRubberBombAwarenessAbility))]
    [TestCase(typeof(BattleModeComTankThreatAwarenessAbility))]
    public void ComColliderOwnership_MatchesHierarchyAfterReparenting(System.Type plannerType)
    {
        var player = new GameObject("COM body");
        var mount = new GameObject("Detached mount");
        player.SetActive(false);
        mount.SetActive(false);
        try
        {
            var body = player.AddComponent<BoxCollider2D>();
            var child = mount.AddComponent<CircleCollider2D>();
            var planner = player.AddComponent(plannerType);
            var query = plannerType.GetMethod("IsOwnCollider", BindingFlags.NonPublic | BindingFlags.Instance);
            bool Owns(Collider2D hit) => (bool)query.Invoke(planner, new object[] { hit });
            Assert.IsTrue(Owns(body));
            Assert.IsFalse(Owns(null));
            Assert.IsFalse(Owns(child));
            mount.transform.SetParent(player.transform, false);
            Assert.IsTrue(Owns(child));
            mount.transform.SetParent(null, false);
            Assert.IsFalse(Owns(child));
        }
        finally
        {
            Object.DestroyImmediate(mount);
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void PunchGloveQuery_FollowsLiveComponentsWithoutInvalidatingComAbilities()
    {
        var root = new GameObject("Punch glove query");
        root.SetActive(false);
        try
        {
            root.AddComponent<BoxCollider2D>();
            var punch = root.AddComponent<BombPunchAbility>();
            var system = root.GetComponent<AbilitySystem>();
            system.RebuildCache();
            int version = system.Version;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var query = typeof(BombPunchAbility).GetMethod("IsHoldingBomb", flags);
            bool Holding() => (bool)query.Invoke(punch, null);
            Assert.IsFalse(Holding());
            var glove = root.AddComponent<PowerGloveAbility>();
            typeof(PowerGloveAbility).GetField("isHoldingBomb", flags).SetValue(glove, true);
            Assert.IsFalse(Holding());
            glove.Enable();
            Assert.IsTrue(Holding());
            Object.DestroyImmediate(glove);
            Assert.IsFalse(Holding());
            Assert.AreEqual(version, system.Version);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void MountedBranches_RepairIndependentSpriteVisibilityAndPreserveFootSprites()
    {
        var root = new GameObject("Mounted renderer test");
        root.SetActive(false);
        try
        {
            root.AddComponent<BoxCollider2D>();
            var movement = root.AddComponent<MovementController>();
            AnimatedSpriteRenderer Branch(string name)
            {
                var child = new GameObject(name, typeof(SpriteRenderer));
                child.transform.SetParent(root.transform, false);
                return child.AddComponent<AnimatedSpriteRenderer>();
            }

            var mounted = Branch("mounted");
            var foot = Branch("foot");
            movement.mountedSpriteDown = mounted;
            movement.spriteRendererDown = foot;
            var disable = typeof(MovementController).GetMethod("DisableAllMountedSprites",
                BindingFlags.Instance | BindingFlags.NonPublic);
            disable.Invoke(movement, null);
            Assert.IsFalse(mounted.enabled);
            var sprite = mounted.GetComponent<SpriteRenderer>();
            sprite.enabled = true;
            disable.Invoke(movement, null);
            Assert.IsFalse(sprite.enabled);
            Assert.IsTrue(foot.enabled);
            Assert.IsTrue(foot.GetComponent<SpriteRenderer>().enabled);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void SuddenDeathQuery_TracksFallingCellsBeforeLocalTimelineStarts()
    {
        var root = new GameObject("Sudden death query", typeof(Grid));
        root.SetActive(false);
        try
        {
            var child = new GameObject("Indestructible");
            child.transform.SetParent(root.transform, false);
            var map = child.AddComponent<Tilemap>();
            var controller = root.AddComponent<BattleSuddenDeathController>();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = controller.GetType();
            type.GetField("indestructibleTilemap", flags).SetValue(controller, map);
            var times = (Dictionary<Vector3Int, float>)type.GetField("activeFallingCellApplyTimes", flags)
                .GetValue(controller);
            Vector2 position = new Vector2(1.5f, 2.5f);
            Assert.IsFalse(controller.TryGetSecondsUntilSuddenDeathWorldPosition(position, out float seconds));
            Assert.IsTrue(float.IsPositiveInfinity(seconds));
            times[map.WorldToCell(position)] = Time.time + 2f;
            Assert.IsTrue(controller.TryGetSecondsUntilSuddenDeathWorldPosition(position, out seconds));
            Assert.AreEqual(2f, seconds, 0.01f);
            times.Clear();
            Assert.IsFalse(controller.TryGetSecondsUntilSuddenDeathWorldPosition(position, out _));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void PortalLookup_RechecksAfterDecision()
    {
        var player = new GameObject("COM portal lookup");
        player.SetActive(false);
        player.AddComponent<BoxCollider2D>();
        try
        {
            var controller = player.AddComponent<BattleModeComController>();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = controller.GetType();
            var lookup = type.GetMethod("GetStage7PortalAbility", flags);
            var active = type.GetField("sceneQuerySnapshotActive", flags);
            active.SetValue(controller, true);
            Assert.IsNull(lookup.Invoke(controller, null));
            Assert.IsTrue((bool)type.GetField("decisionPortalAbsent", flags).GetValue(controller));
            active.SetValue(controller, false);
            var portal = player.AddComponent<BattleModeComStage7PortalEscapeAbility>();
            Assert.AreSame(portal, lookup.Invoke(controller, null));
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void SharedSafeRoutes_MatchGoalDirectedSearchWithTiesHazardsAndChangingDepth()
    {
        var player = new GameObject("COM route comparison");
        player.SetActive(false);
        player.AddComponent<BoxCollider2D>();
        try
        {
            var controller = player.AddComponent<BattleModeComController>();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = controller.GetType();
            var search = type.GetMethod("TryFindPath", flags);
            var gather = type.GetMethod("GatherReachableSafeTiles", flags);
            var preference = type.GetField("currentMoveInput", flags);
            var depth = type.GetField("decisionReachableDepth", flags);
            var walk = (ComTileMap<byte>)type.GetField("decisionWalkability", flags).GetValue(controller);
            var danger = (ComTileMap<float>)type.GetField("decisionWorldDanger", flags).GetValue(controller);
            type.GetField("sceneQuerySnapshotActive", flags).SetValue(controller, true);
            var emptyPlan = new List<Vector2Int>();

            (bool found, int distance, Vector2 first) Search(Vector2Int origin, Vector2Int goal, int limit,
                List<Vector2Int> plan)
            {
                object[] args = { origin, goal, limit, true, null, plan, null };
                bool found = (bool)search.Invoke(controller, args);
                var result = args[6];
                return (found, (int)result.GetType().GetField("Distance").GetValue(result),
                    (Vector2)result.GetType().GetField("FirstMove").GetValue(result));
            }

            foreach (var origin in new[] { Vector2Int.zero, new Vector2Int(33, -31) })
            {
                depth.SetValue(controller, -1);
                walk.Clear();
                danger.Clear();
                for (int x = -4; x <= 4; x++)
                for (int y = -4; y <= 4; y++)
                {
                    var tile = origin + new Vector2Int(x, y);
                    bool wall = Mathf.Abs(x) == 4 || Mathf.Abs(y) == 4 || (x == 2 && y == 0);
                    walk[tile] = wall ? (byte)1 : (byte)17;
                    danger[tile] = x == -1 && y == -1 ? 0.3f : float.PositiveInfinity;
                }

                gather.Invoke(controller, new object[] { origin, 1, null });
                foreach (var direction in new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.left, Vector2.down })
                {
                    preference.SetValue(controller, direction);
                    for (int x = -3; x <= 3; x++)
                    for (int y = -3; y <= 3; y++)
                    foreach (int limit in new[] { 1, 7, 3 })
                    {
                        var goal = origin + new Vector2Int(x, y);
                        // An empty hypothetical blast uses the original, uncached BFS.
                        Assert.AreEqual(Search(origin, goal, limit, emptyPlan), Search(origin, goal, limit, null),
                            $"origin={origin} goal={goal} limit={limit} preferred={direction}");
                    }
                }
                Assert.AreEqual(5, type.GetField("reachableTileCount", flags).GetValue(controller));
                Assert.IsFalse(Search(origin, origin + Vector2Int.up, 3, new List<Vector2Int> { origin + Vector2Int.up }).found);
                Assert.IsTrue(Search(origin, origin + Vector2Int.up, 3, null).found);
            }
        }
        finally { Object.DestroyImmediate(player); }
    }

    [Test]
    public void ReachableTilesReuseOnlyTheRequestedDepthAndOriginWithinDecision()
    {
        var player = new GameObject("COM reachability");
        player.SetActive(false);
        player.AddComponent<BoxCollider2D>();
        try
        {
            var controller = player.AddComponent<BattleModeComController>();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = controller.GetType();
            var gather = type.GetMethod("GatherReachableSafeTiles", flags);
            var count = type.GetField("reachableTileCount", flags);
            var tiles = (List<Vector2Int>)type.GetField("reachableTiles", flags).GetValue(controller);
            var depths = (List<int>)type.GetField("reachableDepths", flags).GetValue(controller);
            var active = type.GetField("sceneQuerySnapshotActive", flags);
            active.SetValue(controller, true);
            tiles.AddRange(new[] { Vector2Int.zero, Vector2Int.right, Vector2Int.up, Vector2Int.one });
            depths.AddRange(new[] { 0, 1, 1, 2 });
            type.GetField("decisionReachableDepth", flags).SetValue(controller, 2);

            void Gather(Vector2Int origin, int depth) =>
                gather.Invoke(controller, new object[] { origin, depth, null });
            Gather(Vector2Int.zero, 1);
            Assert.AreEqual(3, count.GetValue(controller));
            Gather(Vector2Int.zero, 0);
            Assert.AreEqual(1, count.GetValue(controller));
            Gather(Vector2Int.zero, 2);
            Assert.AreEqual(4, count.GetValue(controller));
            Gather(Vector2Int.left, 0);
            CollectionAssert.AreEqual(new[] { Vector2Int.left }, tiles);
            active.SetValue(controller, false);
            Gather(Vector2Int.left, 0);
            Assert.AreEqual(-1, type.GetField("decisionReachableDepth", flags).GetValue(controller));
        }
        finally { Object.DestroyImmediate(player); }
    }

    [Test]
    public void AndroidViewportRestoresShapeAfterWindowAndScalingChanges()
    {
        var pixel = PixelPerfectViewport.ResolveAndroidPixelRect(1024, 768, 256, 224, true, 1, 0);
        Assert.AreEqual(new Rect(128, 48, 768, 672), pixel);
        var stretched = PixelPerfectViewport.ResolveAndroidPixelRect(1024, 768, 256, 224, true, 1, 2);
        Assert.AreEqual(new Rect(0, 0, 1024, 768), stretched);
        var window = PixelPerfectViewport.ResolveAndroidPixelRect(1024, 768, 256, 224, false, 2, 1);
        Assert.AreEqual(new Rect(256, 160, 512, 448), window);
        var proportional = PixelPerfectViewport.ResolveAndroidPixelRect(1024, 768, 256, 224, true, 2, 1);
        Assert.AreEqual(new Vector2(512, 384), proportional.center);
        Assert.AreEqual(256f / 224f, proportional.width / proportional.height, 0.002f);
        Assert.AreEqual(pixel, PixelPerfectViewport.ResolveAndroidPixelRect(1024, 768, 256, 224, true, 2, 0));
    }

    [Test]
    public void HandheldProfileResetRestoresNintendoMenuAndGameBindings()
    {
        var platform = typeof(MobileControlsAutoBootstrap).GetField("portMaster", BindingFlags.Static | BindingFlags.NonPublic);
        var previous = platform.GetValue(null);
        try
        {
            platform.SetValue(null, true);
            var profile = new PlayerInputProfile(1);
            profile.SetBinding(PlayerAction.ActionA, Binding.FromKey(KeyCode.Space));
            profile.ResetToDefault();
            Assert.AreEqual(BindKind.JoyButton, profile.GetBinding(PlayerAction.ActionA).kind);
            Assert.AreEqual(1, profile.GetBinding(PlayerAction.ActionA).joyButton);
            Assert.AreEqual(0, profile.GetBinding(PlayerAction.ActionB).joyButton);
            Assert.AreEqual(8, profile.GetBinding(PlayerAction.Start).joyButton);
            Assert.AreEqual(9, profile.GetBinding(PlayerAction.Select).joyButton);
            Assert.AreEqual(BindKind.DPad, profile.GetBinding(PlayerAction.MoveRight).kind);

            platform.SetValue(null, false);
            Assert.AreEqual(KeyCode.C, new PlayerInputProfile(1).GetBinding(PlayerAction.ActionA).key);
        }
        finally
        {
            platform.SetValue(null, previous);
        }
    }

    [Test]
    public void ComExplosionScanReusesResultsUntilPoolMembershipChanges()
    {
        var instance = new GameObject("Pooled explosion");
        try
        {
            var explosion = instance.AddComponent<BombExplosion>();
            ComSceneObjects<BombExplosion>.Invalidate();
            var active = ComSceneObjects<BombExplosion>.Get();
            CollectionAssert.Contains(active, explosion);
            Assert.AreSame(active, ComSceneObjects<BombExplosion>.Get());

            instance.SetActive(false);
            // Ordinary MonoBehaviour lifecycle messages are not dispatched in EditMode.
            typeof(BombExplosion).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(explosion, null);
            CollectionAssert.DoesNotContain(ComSceneObjects<BombExplosion>.Get(), explosion);
            instance.SetActive(true);
            typeof(BombExplosion).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(explosion, null);
            CollectionAssert.Contains(ComSceneObjects<BombExplosion>.Get(), explosion);
        }
        finally
        {
            Object.DestroyImmediate(instance);
            ComSceneObjects<BombExplosion>.Invalidate();
        }
    }

    [TestCase(typeof(StageAssets.ExitBlocker))]
    [TestCase(typeof(StageAssets.World3RoomTwoTransition))]
    public void EskimoCharge_StopsAtRoomExit(System.Type exitComponent)
    {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemies/Eskimo.prefab");
        var controller = prefab.GetComponent<EnemyMovementController>();
        var exit = new GameObject("Room exit", typeof(BoxCollider2D), exitComponent);
        try
        {
            var blocksCharge = controller.GetType().GetMethod("IsChargeBlocker", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsTrue((bool)blocksCharge.Invoke(null, new object[] { exit.GetComponent<BoxCollider2D>() }));
        }
        finally
        {
            Object.DestroyImmediate(exit);
        }
    }

    [TestCase(1, -1, 0, 6)]
    [TestCase(1, 1, 0, 8)]
    [TestCase(8, -1, 0, 1)]
    [TestCase(8, 1, 0, 6)]
    [TestCase(8, 0, 1, 7)]
    [TestCase(8, 0, -1, 0)]
    [TestCase(7, 0, -1, 8)]
    [TestCase(7, 0, 1, 0)]
    [TestCase(2, 1, 0, 8)]
    [TestCase(2, -1, 0, 1)]
    [TestCase(3, 1, 0, 7)]
    [TestCase(3, -1, 0, 2)]
    public void World3Hall_NavigationIncludesCentralChipAndExit(int stage, int x, int y, int expected)
    {
        var neighbor = typeof(StageAssets.World3HallPortalSelectionController).GetMethod(
            "Neighbor", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.AreEqual(expected, neighbor.Invoke(null, new object[] { stage, new Vector2(x, y) }));
    }

    [TestCase(1, 1, 0, 2)]
    [TestCase(2, 1, 0, 3)]
    [TestCase(1, 0, 1, 2)]
    [TestCase(3, -1, 0, 2)]
    [TestCase(3, 0, -1, 2)]
    [TestCase(3, 1, 0, 7)]
    [TestCase(7, 1, 0, 4)]
    [TestCase(4, -1, 0, 7)]
    [TestCase(7, -1, 0, 3)]
    [TestCase(6, 1, 0, 0)]
    [TestCase(0, 1, 0, 1)]
    [TestCase(0, -1, 0, 6)]
    public void World3Hall_LockedChipKeepsNumericalNavigation(int stage, int x, int y, int expected)
    {
        var neighbor = typeof(StageAssets.World3HallPortalSelectionController).GetMethod(
            "SequentialNeighbor", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.AreEqual(expected, neighbor.Invoke(null, new object[] { stage, new Vector2(x, y) }));
    }

    [Test]
    public void World3Unlocks_DuelCompletionUnlocksFinalChipStageOnlyWithAllParts()
    {
        var slot = new Assets.Scripts.SaveSystem.StageSlot();
        var ensure = typeof(StageUnlockProgress).GetMethod("EnsureWorld3Unlocks", BindingFlags.Static | BindingFlags.NonPublic);
        for (int i = 1; i <= 6; i++) slot.clearedStages.Add($"Stage_3-{i}");
        ensure.Invoke(null, new object[] { slot });
        Assert.Contains("Stage_3-7", slot.unlockedStages);
        Assert.IsFalse(slot.unlockedStages.Contains("Stage_3-8"));
        slot.clearedStages.Add("Stage_3-7");
        ensure.Invoke(null, new object[] { slot });
        Assert.Contains("Stage_3-8", slot.unlockedStages);
        Assert.IsFalse(slot.clearedStages.Contains("Stage_3-8"), "Unlocking the chip must not mark the final stage cleared.");
        slot.clearedStages.Remove("Stage_3-1");
        ensure.Invoke(null, new object[] { slot });
        Assert.IsFalse(slot.unlockedStages.Contains("Stage_3-7"));
        Assert.IsFalse(slot.unlockedStages.Contains("Stage_3-8"));
    }

    [TestCase(0.29f, 0, 0)]
    [TestCase(0.31f, 1, 0)]
    [TestCase(0.61f, 1, 1)]
    [TestCase(0.91f, 2, 1)]
    public void SearchBombAwareness_PredictionPreservesTrailTurns(float until, int x, int y)
    {
        var player = new GameObject("Search prediction player");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        var bombObject = new GameObject("Search prediction bomb");
        if (!bombObject.TryGetComponent<Collider2D>(out _)) bombObject.AddComponent<BoxCollider2D>();
        try
        {
            var awareness = player.AddComponent<BattleModeComSearchBombAwarenessAbility>();
            InitializeAwake(awareness);
            var bomb = bombObject.AddComponent<Bomb>();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(BattleModeComSearchBombAwarenessAbility).GetNestedType("Threat", BindingFlags.NonPublic);
            object threat = System.Activator.CreateInstance(type);
            type.GetField("Bomb").SetValue(threat, bomb);
            type.GetField("StepSeconds").SetValue(threat, 0.3f);
            var cells = new List<Vector2Int> { Vector2Int.right, new(1, 1), new(2, 1) };
            object[] args = { threat, cells, 0, Vector2Int.zero, 0.3f, until, false };
            typeof(BattleModeComSearchBombAwarenessAbility).GetMethod("AdvancePrediction", flags).Invoke(awareness, args);
            Assert.AreEqual(new Vector2Int(x, y), args[3]);
        }
        finally
        {
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(bombObject);
        }
    }

    [Test]
    public void SearchBombAwareness_PredictionStopsAtBlockedTrailTile()
    {
        var player = new GameObject("Search prediction player");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        var bombObject = new GameObject("Search prediction bomb");
        if (!bombObject.TryGetComponent<Collider2D>(out _)) bombObject.AddComponent<BoxCollider2D>();
        var obstacle = new GameObject("Search prediction wall");
        try
        {
            obstacle.layer = LayerMask.NameToLayer("Stage");
            obstacle.transform.position = Vector2.right;
            obstacle.AddComponent<BoxCollider2D>();
            Physics2D.SyncTransforms();
            var awareness = player.AddComponent<BattleModeComSearchBombAwarenessAbility>();
            InitializeAwake(awareness);
            var bomb = bombObject.AddComponent<Bomb>();
            var type = typeof(BattleModeComSearchBombAwarenessAbility).GetNestedType("Threat", BindingFlags.NonPublic);
            object threat = System.Activator.CreateInstance(type);
            type.GetField("Bomb").SetValue(threat, bomb);
            type.GetField("StepSeconds").SetValue(threat, 0.3f);
            object[] args = { threat, new List<Vector2Int> { Vector2Int.right, new(2, 0) },
                0, Vector2Int.zero, 0.3f, 3f, false };
            typeof(BattleModeComSearchBombAwarenessAbility).GetMethod("AdvancePrediction",
                BindingFlags.NonPublic | BindingFlags.Instance).Invoke(awareness, args);
            Assert.AreEqual(Vector2Int.zero, args[3]);
        }
        finally
        {
            Object.DestroyImmediate(obstacle);
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(bombObject);
        }
    }

    [TestCase(false, 2, 1)]
    [TestCase(true, 0, 0)]
    public void SearchBombAwareness_PlantedBarrierStopsPredictedPursuit(bool planted, int x, int y)
    {
        var player = new GameObject("Search barrier player");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        var bombObject = new GameObject("Search pursuing bomb");
        if (!bombObject.TryGetComponent<Collider2D>(out _)) bombObject.AddComponent<BoxCollider2D>();
        try
        {
            var awareness = player.AddComponent<BattleModeComSearchBombAwarenessAbility>();
            InitializeAwake(awareness);
            var bomb = bombObject.AddComponent<Bomb>();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(BattleModeComSearchBombAwarenessAbility).GetField("predictionBlockadeActive", flags)
                .SetValue(awareness, planted);
            typeof(BattleModeComSearchBombAwarenessAbility).GetField("blockadeTile", flags)
                .SetValue(awareness, Vector2Int.right);
            var type = typeof(BattleModeComSearchBombAwarenessAbility).GetNestedType("Threat", BindingFlags.NonPublic);
            object threat = System.Activator.CreateInstance(type);
            type.GetField("Bomb").SetValue(threat, bomb);
            type.GetField("StepSeconds").SetValue(threat, 0.3f);
            object[] args = { threat, new List<Vector2Int> { Vector2Int.right, new(2, 0), new(2, 1) },
                0, Vector2Int.zero, 0.3f, 3f, false };
            typeof(BattleModeComSearchBombAwarenessAbility).GetMethod("AdvancePrediction", flags).Invoke(awareness, args);
            Assert.AreEqual(new Vector2Int(x, y), args[3]);
        }
        finally
        {
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(bombObject);
        }
    }

    [Test]
    public void SearchBombAwareness_ConfirmedBarrierKeepsEscapeWithoutPlantingAgain()
    {
        var player = new GameObject("Search blockade escape");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        player.SetActive(false);
        var bombObject = new GameObject("Confirmed blockade bomb");
        if (!bombObject.TryGetComponent<Collider2D>(out _)) bombObject.AddComponent<BoxCollider2D>();
        bombObject.SetActive(false);
        try
        {
            var awareness = player.AddComponent<BattleModeComSearchBombAwarenessAbility>();
            InitializeAwake(awareness);
            var controller = player.AddComponent<BattleModeComController>();
            InitializeAwake(controller);
            var bomb = bombObject.AddComponent<Bomb>();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(BattleModeComSearchBombAwarenessAbility);
            type.GetField("blockadePending", flags).SetValue(awareness, true);
            type.GetField("blockadeBomb", flags).SetValue(awareness, bomb);
            type.GetField("blockadeAttemptTime", flags).SetValue(awareness, Time.time);
            var route = (List<Vector2Int>)type.GetField("blockadeRoute", flags).GetValue(awareness);
            route.Add(Vector2Int.right);
            route.Add(Vector2Int.one);
            object[] args = { new BattleModeComDifficultySettings(), controller, Vector2Int.zero, null };
            Assert.IsTrue((bool)type.GetMethod("TryContinueBlockade", flags).Invoke(awareness, args));
            var decision = (BattleModeComAbilityDecision)args[3];
            Assert.IsFalse(decision.TapBomb);
            Assert.AreEqual(Vector2.right, decision.FirstMove);
            Assert.AreEqual(Vector2Int.one, decision.TargetTile);

            args[2] = Vector2Int.one;
            Assert.IsTrue((bool)type.GetMethod("TryContinueBlockade", flags).Invoke(awareness, args));
            decision = (BattleModeComAbilityDecision)args[3];
            Assert.IsFalse(decision.TapBomb);
            Assert.AreEqual(Vector2.zero, decision.FirstMove);
        }
        finally
        {
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(bombObject);
        }
    }

    [Test]
    public void SearchBombAwareness_FailedPlacementReleasesCommittedEscape()
    {
        var player = new GameObject("Search failed blockade");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        player.SetActive(false);
        try
        {
            var awareness = player.AddComponent<BattleModeComSearchBombAwarenessAbility>();
            InitializeAwake(awareness);
            var controller = player.AddComponent<BattleModeComController>();
            InitializeAwake(controller);
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var type = typeof(BattleModeComSearchBombAwarenessAbility);
            type.GetField("blockadePending", flags).SetValue(awareness, true);
            type.GetField("blockadeAttemptTime", flags).SetValue(awareness, Time.time - 1f);
            object[] args = { new BattleModeComDifficultySettings(), controller, Vector2Int.zero, null };
            Assert.IsFalse((bool)type.GetMethod("TryContinueBlockade", flags).Invoke(awareness, args));
            Assert.IsFalse((bool)type.GetField("blockadePending", flags).GetValue(awareness));
        }
        finally { Object.DestroyImmediate(player); }
    }

    [Test]
    public void SearchBomb_TileTrailPreservesTurnsAndBacktracking()
    {
        var root = new GameObject("Search bomb trail");
        root.SetActive(false);
        root.AddComponent<CircleCollider2D>();
        try
        {
            var search = root.AddComponent<SearchBomb>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var record = typeof(SearchBomb).GetMethod("RecordTargetTile", flags);
            var trail = (Queue<Vector2Int>)typeof(SearchBomb).GetField("targetTrail", flags).GetValue(search);
            Vector2Int[] visited = { new(1, 0), new(1, 1), new(2, 1), new(1, 1) };
            foreach (var cell in visited) record.Invoke(search, new object[] { cell });
            record.Invoke(search, new object[] { visited[visited.Length - 1] });
            CollectionAssert.AreEqual(visited, trail.ToArray(), "Turns and revisited tiles must not be shortcut.");
            search.SuspendPursuit();
            Assert.AreEqual(0, trail.Count, "External movement invalidates the old target trail.");
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void SearchBomb_TileTrailFillsStraightSamplesAndClearsTeleportGaps()
    {
        var root = new GameObject("Search bomb trail samples");
        root.SetActive(false);
        root.AddComponent<CircleCollider2D>();
        try
        {
            var search = root.AddComponent<SearchBomb>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var record = typeof(SearchBomb).GetMethod("RecordTargetTile", flags);
            var trail = (Queue<Vector2Int>)typeof(SearchBomb).GetField("targetTrail", flags).GetValue(search);
            record.Invoke(search, new object[] { new Vector2Int(3, 0) });
            CollectionAssert.AreEqual(new[] { new Vector2Int(1, 0), new Vector2Int(2, 0), new Vector2Int(3, 0) }, trail.ToArray());
            record.Invoke(search, new object[] { new Vector2Int(20, 0) });
            Assert.AreEqual(0, trail.Count, "Do not invent a trail across teleportation.");
        }
        finally { Object.DestroyImmediate(root); }
    }

    [TestCase(3, 0, true)]
    [TestCase(2, 1, true)]
    [TestCase(4, 0, false)]
    [TestCase(3, 1, false)]
    public void SearchBomb_PursuitRangeRejectsTargetsBeyondThreeTiles(int x, int y, bool expected)
    {
        var root = new GameObject("Search bomb range");
        root.SetActive(false);
        root.AddComponent<CircleCollider2D>();
        try
        {
            var search = root.AddComponent<SearchBomb>();
            var method = typeof(SearchBomb).GetMethod("IsWithinDetectionRange", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual(expected, method.Invoke(search, new object[] { Vector2Int.zero, new Vector2Int(x, y) }));
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void SearchBomb_DuelBlocksUseSceneAmountsAndPreserveOtherHiddenDrops()
    {
        var root = new GameObject("Duel drop distribution", typeof(Grid));
        root.SetActive(false);
        var child = new GameObject("Destructibles", typeof(Tilemap));
        child.transform.SetParent(root.transform, false);
        var tile = ScriptableObject.CreateInstance<Tile>();
        try
        {
            var map = child.GetComponent<Tilemap>();
            map.SetTile(Vector3Int.zero, tile);
            map.SetTile(Vector3Int.right, tile);
            var manager = root.AddComponent<GameManager>();
            manager.destructibleTilemap = map;
            manager.extraBombAmount = 1;
            manager.blastRadiusAmount = 0;
            manager.speedIncreaseAmount = 0;
            var hidden = (Dictionary<Vector3Int, GameObject>)typeof(GameManager)
                .GetField("hiddenObjectSpawnsByCell", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            Vector3Int existing = new(9, 9, 0);
            hidden[existing] = null;
            manager.RegisterSpawnedDestructibles(new[] { Vector3Int.zero, Vector3Int.right, Vector3Int.zero });
            Assert.IsTrue(hidden.ContainsKey(existing));
            Assert.AreEqual(2, hidden.Count, "One scene-configured drop plus the existing unrelated mapping.");
            foreach (var entry in hidden)
                if (entry.Key != existing)
                    Assert.AreEqual(ItemType.ExtraBomb, entry.Value.GetComponent<ItemPickup>().type);
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(tile);
        }
    }

    [Test]
    public void SearchBomb_PathAcceptsEmptyInteriorOfSparseWallBounds()
    {
        var grid = new GameObject("Search bomb bounds", typeof(Grid));
        grid.SetActive(false);
        grid.transform.position = new Vector3(1000f, 1000f, 0f);
        var mapObject = new GameObject("Indestructibles", typeof(Tilemap));
        mapObject.transform.SetParent(grid.transform, false);
        var root = new GameObject("Search bomb bounds test");
        root.SetActive(false);
        root.AddComponent<CircleCollider2D>();
        var wall = ScriptableObject.CreateInstance<Tile>();
        try
        {
            grid.SetActive(true);
            var map = mapObject.GetComponent<Tilemap>();
            map.SetTile(new Vector3Int(-2, -2, 0), wall);
            map.SetTile(new Vector3Int(2, 2, 0), wall);
            var bomb = root.AddComponent<Bomb>();
            bomb.SetStageBoundsTilemap(map);
            typeof(Bomb).GetField("indestructibleTilemap", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(bomb, map);
            Assert.IsFalse(map.HasTile(Vector3Int.zero));
            Assert.IsTrue(bomb.CanSearchMoveTo(new Vector2(1000.5f, 1000.5f), 1f),
                "Free cells inside a wall map's bounds must be usable for pursuit.");
            Assert.IsFalse(bomb.CanSearchMoveTo(new Vector2(1002.5f, 1002.5f), 1f));
            Assert.IsFalse(bomb.CanSearchMoveTo(new Vector2(1004.5f, 1000.5f), 1f));
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(grid);
            Object.DestroyImmediate(wall);
        }
    }

    [Test]
    public void SearchBomb_SheetAndBothPrefabsUseTheFourInGameFrames()
    {
        const string sheetPath = "Assets/Resources/Sprites/BombItems/Itens.png";
        var sprites = new Dictionary<string, Sprite>();
        foreach (var asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(sheetPath))
            if (asset is Sprite sprite) sprites[sprite.name] = sprite;
        Sprite[] expected = new Sprite[4];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.IsTrue(sprites.TryGetValue($"SearchBombFrame{i + 1}", out expected[i]));
            Assert.AreEqual(new Rect((22 + i) * 16, expected[i].texture.height - 32, 16, 16), expected[i].rect);
        }
        foreach (string path in new[] { "Assets/Prefabs/Bombs/SearchBomb.prefab",
                     "Assets/Resources/Bombs/SearchBomb.prefab" })
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab.GetComponent<SearchBomb>());
            var renderer = prefab.GetComponent<AnimatedSpriteRenderer>();
            CollectionAssert.AreEqual(expected, renderer.animationSprite);
            Assert.AreEqual(expected[0], renderer.idleSprite);
            Assert.AreEqual(expected[0], prefab.GetComponent<SpriteRenderer>().sprite);
            Assert.IsFalse(renderer.idle);
            Assert.IsTrue(renderer.loop);
        }
    }

    [Test]
    public void SearchBomb_PrettyBomberUsesSharedAbilityAndRenamedPrefab()
    {
        var pretty = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bombers/PrettyBomber.prefab");
        var search = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bombs/SearchBomb.prefab");
        var normal = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Bombs/Bomb.prefab");
        Assert.IsNotNull(pretty.GetComponent<AbilitySystem>());
        Assert.IsTrue(pretty.GetComponent<SearchBombAbility>().IsEnabled);
        Assert.AreSame(search, pretty.GetComponent<BombController>().searchBombPrefab);
        Assert.AreSame(normal, pretty.GetComponent<BombController>().bombPrefab);
    }

    [TestCase("Player", true)]
    [TestCase("Enemy", false)]
    public void SearchBomb_EnemyOwnerOnlyPursuesPlayers(string candidateLayer, bool expected)
    {
        var owner = new GameObject("Search bomb enemy owner");
        if (!owner.TryGetComponent<Collider2D>(out _)) owner.AddComponent<BoxCollider2D>();
        owner.SetActive(false);
        owner.layer = LayerMask.NameToLayer("Enemy");
        var root = new GameObject("Search bomb targeting");
        root.SetActive(false);
        root.AddComponent<CircleCollider2D>();
        var candidate = new GameObject("Search bomb target");
        candidate.layer = LayerMask.NameToLayer(candidateLayer);
        try
        {
            var controller = owner.AddComponent<BombController>();
            var bomb = root.AddComponent<Bomb>();
            var search = root.AddComponent<SearchBomb>();
            var collider = candidate.AddComponent<CircleCollider2D>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(Bomb).GetField("owner", flags).SetValue(bomb, controller);
            typeof(SearchBomb).GetField("bomb", flags).SetValue(search, bomb);
            Assert.AreEqual(expected, typeof(SearchBomb).GetMethod("IsValidTarget", flags, null, new[] { typeof(Collider2D) }, null)
                .Invoke(search, new object[] { collider }));
        }
        finally
        {
            Object.DestroyImmediate(candidate);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(owner);
        }
    }

    [Test]
    public void SearchBomb_LegacyBattleAmountsPreserveLineBombAndDefaultSearchToZero()
    {
        var previous = new int[20];
        for (int i = 0; i < previous.Length; i++) previous[i] = i;
        var convert = typeof(SaveSystem).GetMethod("ConvertBattleModeItemAmounts",
            BindingFlags.Static | BindingFlags.NonPublic);
        var converted = (int[])convert.Invoke(null, new object[]
        {
            previous, new int[21], GameManager.BattleModeHiddenDropEntries.Length
        });
        for (int i = 0; i < previous.Length; i++) Assert.AreEqual(previous[i], converted[i]);
        Assert.AreEqual(ItemType.LineBomb, GameManager.BattleModeHiddenDropEntries[19].ItemType);
        Assert.AreEqual(ItemType.SearchBomb, GameManager.BattleModeHiddenDropEntries[20].ItemType);
        Assert.AreEqual(0, converted[20]);
    }

    [Test]
    public void SearchBomb_AbilityReplacesOtherBombTypesAndCanBeReplaced()
    {
        var player = new GameObject("Search bomb exclusivity");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        player.SetActive(false);
        try
        {
            var abilities = player.AddComponent<AbilitySystem>();
            abilities.Enable(MagnetBombAbility.AbilityId);
            abilities.Enable(SearchBombAbility.AbilityId);
            Assert.IsTrue(abilities.IsEnabled(SearchBombAbility.AbilityId));
            Assert.IsFalse(abilities.IsEnabled(MagnetBombAbility.AbilityId));
            abilities.Enable(RubberBombAbility.AbilityId);
            Assert.IsFalse(abilities.IsEnabled(SearchBombAbility.AbilityId));
            Assert.IsTrue(abilities.IsEnabled(RubberBombAbility.AbilityId));
        }
        finally { Object.DestroyImmediate(player); }
    }

    [Test]
    public void CherryBomb_ReplacesOtherBombTypesAndCanBeReplaced()
    {
        var player = new GameObject("Cherry bomb exclusivity");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        player.SetActive(false);
        try
        {
            var abilities = player.AddComponent<AbilitySystem>();
            string[] others = { PierceBombAbility.AbilityId, ControlBombAbility.AbilityId, PowerBombAbility.AbilityId,
                RubberBombAbility.AbilityId, MagnetBombAbility.AbilityId, SearchBombAbility.AbilityId };
            foreach (string other in others)
            {
                abilities.Enable(other);
                abilities.Enable(CherryBombAbility.AbilityId);
                Assert.IsTrue(abilities.IsEnabled(CherryBombAbility.AbilityId));
                Assert.IsFalse(abilities.IsEnabled(other), other);
                abilities.Enable(other);
                Assert.IsFalse(abilities.IsEnabled(CherryBombAbility.AbilityId), other);
            }
        }
        finally { Object.DestroyImmediate(player); }

        var state = new PlayerPersistentStats.PlayerState { HasSearchBomb = true };
        PlayerPersistentStats.Take(state, ItemType.CherryBomb);
        Assert.IsTrue(state.HasCherryBomb && !state.HasSearchBomb);
        Assert.IsTrue(PlayerPersistentStats.CloneState(state).HasCherryBomb);
        PlayerPersistentStats.Take(state, ItemType.PierceBomb);
        Assert.IsTrue(state.HasPierceBombs && !state.HasCherryBomb);
    }

    [Test]
    public void CherryBomb_BurnsBlueAndLonger()
    {
        var bomb = Resources.Load<GameObject>("Bombs/CherryBomb");
        Assert.AreEqual("CherryBombMedium", bomb.GetComponent<SpriteRenderer>().sprite.name);
        Assert.AreEqual(4, bomb.GetComponent<AnimatedSpriteRenderer>().animationSprite.Length);
        Assert.AreEqual(ItemType.CherryBomb, AutoItemDatabase.Get(ItemType.CherryBomb).type);

        var root = new GameObject("Cherry bomb"); root.SetActive(false);
        var fire = Object.Instantiate(Resources.Load<BombExplosion>("Explosions/BombExplosion"));
        try
        {
            root.AddComponent<BoxCollider2D>();
            var owner = root.AddComponent<BombController>();
            owner.explosionDuration = 0.5f;
            var planted = root.AddComponent<Bomb>();
            Assert.AreEqual(0.5f, owner.BlastSeconds(planted));
            planted.IsCherryBomb = true;
            Assert.AreEqual(0.875f, owner.BlastSeconds(planted), 0.001f);

            var sound = typeof(BombController).GetMethod("GetExplosionSfx", BindingFlags.Instance | BindingFlags.NonPublic);
            for (int radius = 1; radius <= 10; radius++)
            {
                var own = (AudioClip)sound.Invoke(owner, new object[] { radius, false, true });
                Assert.AreEqual("CherryExplosion" + radius, own.name);
                foreach (bool pierce in new[] { false, true })
                    Assert.Greater(own.length, ((AudioClip)sound.Invoke(owner, new object[] { radius, pierce, false })).length, "level " + radius);
            }

            foreach (var part in new[] { BombExplosion.ExplosionPart.Start, BombExplosion.ExplosionPart.Middle, BombExplosion.ExplosionPart.End })
            {
                var renderer = part == BombExplosion.ExplosionPart.Start ? fire.start : part == BombExplosion.ExplosionPart.Middle ? fire.middle : fire.end;
                fire.Play(part, Vector2.right, 0f, 0.875f, Vector2.zero, false, true);
                Assert.That(renderer.animationSprite, Is.All.Matches<Sprite>(sprite => sprite.name.StartsWith("CherryExplosion" + part)));
                Assert.AreEqual(0.875f, renderer.animationSprite.Length * renderer.animationTime, 0.001f, "The fire goes out with its last picture.");
                fire.Play(part, Vector2.right, 0f, 0.5f, Vector2.zero);
                Assert.That(renderer.animationSprite, Is.All.Matches<Sprite>(sprite => sprite.name.StartsWith("Explosion" + part)));
            }
        }
        finally { Object.DestroyImmediate(root); Object.DestroyImmediate(fire.gameObject); }
    }

    [TestCase(3.7f, 4f)]
    [TestCase(3.3f, 3f)]
    public void YellowLouieKick_StoppedBetweenTilesExplodesWhereItRests(float stoppedAt, float rests)
    {
        var root = new GameObject("Stopped bomb");
        try
        {
            root.AddComponent<CircleCollider2D>();
            var bomb = root.AddComponent<Bomb>();
            bomb.ForceSetLogicalPosition(new Vector2(3f, 2f));
            bomb.SetYellowLouieKickMovement(true);
            root.transform.position = new Vector2(stoppedAt, 2f);
            bomb.StopYellowLouieKick();
            Assert.IsFalse(bomb.IsBeingKicked);
            Assert.AreEqual(new Vector2(rests, 2f), (Vector2)root.transform.position);
            Assert.AreEqual((Vector2)root.transform.position, bomb.GetLogicalPosition());
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void YellowLouieKick_ReturningBombIsStoppedByItsOwnRider()
    {
        var rider = new GameObject("Rider") { layer = LayerMask.NameToLayer("Player") };
        try
        {
            rider.AddComponent<CircleCollider2D>().radius = 0.4f;
            var kick = rider.AddComponent<YellowLouieKickAbility>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(YellowLouieKickAbility).GetField("movement", flags).SetValue(kick, rider.GetComponent<MovementController>());
            rider.transform.position = new Vector3(503f, 500f);
            Physics2D.SyncTransforms();
            bool Stops(float from, float to) => (bool)typeof(YellowLouieKickAbility).GetMethod("TryFindPlayerOnBombPath", flags)
                .Invoke(kick, new object[] { new Vector2(from, 500f), new Vector2(to, 500f), null, null });
            Assert.IsTrue(Stops(504f, 503f), "coming back it meets the rider");
            Assert.IsFalse(Stops(504f, 505f), "leaving it does not");
            Assert.IsFalse(Stops(503.4f, 504.4f), "not even over the rider");
        }
        finally { Object.DestroyImmediate(rider); }
    }

    [TestCase("Glove")]
    [TestCase("YellowLouie")]
    [TestCase("ExternalStop")]
    [TestCase("Moved")]
    public void SearchBomb_ExternalMovementSuspendsThenAllowsSearchAgain(string action)
    {
        var root = new GameObject("Search bomb cancellation");
        root.SetActive(false);
        root.AddComponent<CircleCollider2D>();
        try
        {
            var bomb = root.AddComponent<Bomb>();
            var search = root.AddComponent<SearchBomb>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(SearchBomb).GetField("bomb", flags).SetValue(search, bomb);
            switch (action)
            {
                case "Glove": bomb.SetPowerGloveHeld(true); bomb.SetPowerGloveHeld(false); break;
                case "YellowLouie": bomb.SetYellowLouieKickMovement(true); bomb.SetYellowLouieKickMovement(false); break;
                case "ExternalStop": bomb.StopKickPunchMagnetRoutines(); break;
                case "Moved": bomb.MarkMovedByKickOrPunch(); break;
            }
            Assert.IsTrue((bool)typeof(SearchBomb).GetField("pursuitSuspended",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(search));
            Assert.IsFalse(bomb.HasExploded, "Suspending pursuit must leave the fuse alive.");
            var update = typeof(SearchBomb).GetMethod("Update", flags);
            bomb.SetPowerGloveHeld(true);
            update.Invoke(search, null);
            Assert.IsTrue((bool)typeof(SearchBomb).GetField("pursuitSuspended", flags).GetValue(search),
                "Search cannot resume while the glove holds the bomb.");
            bomb.SetPowerGloveHeld(false);
            update.Invoke(search, null);
            Assert.IsFalse((bool)typeof(SearchBomb).GetField("pursuitSuspended", flags).GetValue(search),
                "After all movement ends the bomb can search again.");
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void SearchBomb_RejectsExternalMagnetPullButCanStillPursue()
    {
        var root = new GameObject("Search bomb magnetic immunity");
        root.SetActive(false);
        root.AddComponent<CircleCollider2D>();
        try
        {
            var bomb = root.AddComponent<Bomb>();
            Assert.IsTrue(bomb.CanBeMagnetPulled);
            root.AddComponent<SearchBomb>();
            Assert.IsFalse(bomb.CanBeMagnetPulled);
            Assert.IsTrue(bomb.CanSearchMove);
            Assert.IsFalse(bomb.StartMagnetPull(Vector2.right, 1f, 1, 0, null, 1f));
            Assert.IsFalse(bomb.IsBeingMagnetPulled);
            bomb.SetPowerGloveHeld(true);
            Assert.IsFalse(bomb.CanSearchMove);
            bomb.SetPowerGloveHeld(false);
            Assert.IsTrue(bomb.CanSearchMove);
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void SearchBomb_LoadoutSnapshotCopiesTheBombType()
    {
        var state = new PlayerPersistentStats.PlayerState { HasSearchBomb = true };
        var snapshot = PlayerPersistentStats.CloneState(state);
        Assert.IsTrue(snapshot.HasSearchBomb);
        Assert.IsFalse(snapshot.HasMagnetBomb);
        state.HasSearchBomb = false;
        Assert.IsTrue(snapshot.HasSearchBomb);
    }

    [Test]
    public void LineBomb_CurrentAllowsPlacementButOverlappingObstaclesStillBlock()
    {
        var current = new GameObject("WaterCycle") { layer = LayerMask.NameToLayer("Stage") };
        var obstacle = new GameObject("Obstacle") { layer = LayerMask.NameToLayer("Enemy") };
        try
        {
            Vector2 position = new Vector2(400, 400);
            current.transform.position = obstacle.transform.position = position;
            current.AddComponent<BoxCollider2D>().isTrigger = true;
            current.AddComponent<WaterCycleCurrent>();
            Physics2D.SyncTransforms();
            Assert.IsFalse(LineBombAbility.IsLineBlocked(position));

            var other = obstacle.AddComponent<BoxCollider2D>();
            other.isTrigger = true;
            Physics2D.SyncTransforms();
            Assert.IsTrue(LineBombAbility.IsLineBlocked(position));
            other.isTrigger = false;
            obstacle.layer = current.layer;
            Physics2D.SyncTransforms();
            Assert.IsTrue(LineBombAbility.IsLineBlocked(position));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(obstacle);
            UnityEngine.Object.DestroyImmediate(current);
        }
    }

    [Test]
    public void LineBombCom_MountedItemAndPurpleSourcesSurviveIndependentRemoval()
    {
        var player = new GameObject("LineBomb COM sources");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        player.SetActive(false);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            var abilities = player.AddComponent<AbilitySystem>();
            abilities.Enable(LineBombAbility.AbilityId);
            var com = player.AddComponent<BattleModeComPurpleLouieBombLineAbility>();
            var movement = player.GetComponent<MovementController>();
            typeof(MovementController).GetField("isMounted", flags).SetValue(movement, true);
            Assert.IsTrue(com.IsAvailable);
            Assert.AreEqual("LineBombItemA", com.DiagnosticName);

            var state = typeof(BattleModeComPurpleLouieBombLineAbility).GetField("sequenceState", flags);
            state.SetValue(com, System.Enum.Parse(state.FieldType, "PreparingItemLine"));
            abilities.Enable(PurpleLouieBombLineAbility.AbilityId);
            Assert.IsTrue(com.IsAvailable);
            Assert.AreEqual("LineBombItemA", com.DiagnosticName, "In-flight item sequence keeps ActionA.");
            abilities.Enable(PowerGloveAbility.AbilityId);
            Assert.IsTrue(com.IsAvailable);
            Assert.AreEqual("PurpleLouieLineC", com.DiagnosticName);
            Assert.AreEqual("None", state.GetValue(com).ToString());

            abilities.Enable(LineBombAbility.AbilityId);
            abilities.Disable(PurpleLouieBombLineAbility.AbilityId);
            Assert.IsTrue(com.IsAvailable);
            Assert.AreEqual("LineBombItemA", com.DiagnosticName);
            Assert.IsFalse(abilities.IsEnabled(PowerGloveAbility.AbilityId));
            abilities.Disable(LineBombAbility.AbilityId);
            Assert.IsFalse(com.IsAvailable);
        }
        finally { Object.DestroyImmediate(player); }
    }

    [Test]
    public void LineBombCom_ItemPlanReservesSeedAndIncludesItsBlast()
    {
        var player = new GameObject("LineBomb COM plan");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        player.SetActive(false);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            var abilities = player.AddComponent<AbilitySystem>();
            abilities.Enable(LineBombAbility.AbilityId);
            var com = player.AddComponent<BattleModeComPurpleLouieBombLineAbility>();
            var bomb = player.GetComponent<BombController>();
            typeof(BombController).GetField("bombsRemaining", flags).SetValue(bomb, 3);
            Assert.IsTrue(com.IsAvailable);
            var type = com.GetType();
            foreach (string map in new[] { "groundTilemap", "destructibleTilemap", "indestructibleTilemap" })
                type.GetField(map, flags).SetValue(com, null);
            Vector2Int origin = new(1000, 1000);
            Assert.AreEqual(2, type.GetMethod("CountPlaceableLine", flags).Invoke(com,
                new object[] { origin, Vector2Int.right }));
            type.GetMethod("BuildPlannedLineBlast", flags).Invoke(com,
                new object[] { origin, Vector2Int.right, 2 });
            var bombs = (List<Vector2Int>)type.GetField("plannedBombTiles", flags).GetValue(com);
            var blast = (List<Vector2Int>)type.GetField("plannedBlastTiles", flags).GetValue(com);
            CollectionAssert.Contains(bombs, origin);
            CollectionAssert.Contains(blast, origin + Vector2Int.left);

            abilities.Enable(PurpleLouieBombLineAbility.AbilityId);
            Assert.IsTrue(com.IsAvailable);
            foreach (string map in new[] { "groundTilemap", "destructibleTilemap", "indestructibleTilemap" })
                type.GetField(map, flags).SetValue(com, null);
            Assert.AreEqual(3, type.GetMethod("CountPlaceableLine", flags).Invoke(com,
                new object[] { origin, Vector2Int.right }));
            type.GetMethod("BuildPlannedLineBlast", flags).Invoke(com,
                new object[] { origin, Vector2Int.right, 3 });
            CollectionAssert.DoesNotContain(bombs, origin);
        }
        finally { Object.DestroyImmediate(player); }
    }

    [Test]
    public void LineBombCom_InPlaceAimAndActionASurviveDecisionConversion()
    {
        var decision = new BattleModeComAbilityDecision
        {
            FaceDirection = Vector2.left,
            FirstMove = Vector2.zero,
            TapActionA = true
        };
        var convert = typeof(BattleModeComController).GetMethod("ToCandidateAction",
            BindingFlags.Static | BindingFlags.NonPublic);
        object candidate = convert.Invoke(null, new object[] { decision });
        var type = candidate.GetType();
        Assert.AreEqual(Vector2.left, type.GetField("FaceDirection").GetValue(candidate));
        Assert.AreEqual(Vector2.zero, type.GetField("FirstMove").GetValue(candidate));
        Assert.AreEqual(true, type.GetField("TapActionA").GetValue(candidate));
        Assert.AreEqual(false, type.GetField("TapActionC").GetValue(candidate));
        Assert.AreEqual(false, type.GetField("TapBomb").GetValue(candidate));
    }

    [TestCase("Generic")]
    [TestCase("PowerZone")]
    [TestCase("Stage6")]
    public void LineBomb_HandicapRoundTripPreservesItemAndNormalizesExclusivity(string profile)
    {
        var source = new SaveData.BattleModeHandicapSave();
        source.players[0].lineBomb = true;
        source.players[0].powerGlove = true;
        source.players[0].mountedLouie = (int)MountedType.Purple;
        source.players[1].powerGlove = true;
        var kind = typeof(SaveSystem).GetNestedType("BattleModeHandicapProfileKind", BindingFlags.NonPublic);
        var normalize = typeof(SaveSystem).GetMethod("NormalizeBattleModeHandicap",
            BindingFlags.NonPublic | BindingFlags.Static);
        // Exercise the JSON shape as well as the normalization used by getters/setters.
        var restored = JsonUtility.FromJson<SaveData.BattleModeHandicapSave>(JsonUtility.ToJson(source));
        var result = (SaveData.BattleModeHandicapSave)normalize.Invoke(null,
            new object[] { restored, System.Enum.Parse(kind, profile) });
        Assert.IsTrue(result.players[0].lineBomb);
        Assert.IsFalse(result.players[0].powerGlove);
        Assert.AreEqual(profile == "PowerZone" ? MountedType.None : MountedType.Purple,
            (MountedType)result.players[0].mountedLouie);
        Assert.IsTrue(result.players[1].powerGlove);
        Assert.IsFalse(result.players[1].lineBomb);
        Assert.IsFalse(JsonUtility.FromJson<SaveData.BattleModeHandicapPlayerSave>(
            "{\"powerGlove\":true}").lineBomb);
    }

    [Test]
    public void LineBomb_ItemSwapsPreservePurpleLouieAbility()
    {
        var player = new GameObject("LineBomb exclusivity test");
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        player.SetActive(false);
        try
        {
            var abilities = player.AddComponent<AbilitySystem>();
            abilities.Enable(PurpleLouieBombLineAbility.AbilityId);
            abilities.Enable(PowerGloveAbility.AbilityId);
            abilities.Enable(LineBombAbility.AbilityId);
            Assert.IsTrue(abilities.IsEnabled(LineBombAbility.AbilityId));
            Assert.IsFalse(abilities.IsEnabled(PowerGloveAbility.AbilityId));
            Assert.IsTrue(abilities.IsEnabled(PurpleLouieBombLineAbility.AbilityId));

            abilities.Enable(PowerGloveAbility.AbilityId);
            Assert.IsFalse(abilities.IsEnabled(LineBombAbility.AbilityId));
            Assert.IsTrue(abilities.IsEnabled(PowerGloveAbility.AbilityId));
            Assert.IsTrue(abilities.IsEnabled(PurpleLouieBombLineAbility.AbilityId));
        }
        finally
        {
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void LineBomb_LegacyBattleItemAmountsKeepExistingPositions()
    {
        var previous = new int[19];
        for (int i = 0; i < previous.Length; i++) previous[i] = i;
        var convert = typeof(SaveSystem).GetMethod("ConvertBattleModeItemAmounts",
            BindingFlags.Static | BindingFlags.NonPublic);
        var converted = (int[])convert.Invoke(null, new object[]
        {
            previous, new int[20], GameManager.BattleModeHiddenDropEntries.Length
        });
        Assert.AreEqual(GameManager.BattleModeHiddenDropEntries.Length, converted.Length);
        for (int i = 0; i < previous.Length; i++) Assert.AreEqual(previous[i], converted[i]);
        Assert.AreEqual(0, converted[19]);
        Assert.AreEqual(ItemType.LineBomb, GameManager.BattleModeHiddenDropEntries[19].ItemType);
    }

    [Test]
    public void PowderTrailAnimation_RestoresTilesAndTransformsWithoutTouchingOtherCells()
    {
        var root = new GameObject("Powder trail test", typeof(Grid));
        root.SetActive(false);
        var mapObject = new GameObject("Ground", typeof(Tilemap));
        mapObject.transform.SetParent(root.transform);
        Tilemap map = mapObject.GetComponent<Tilemap>();
        var controller = root.AddComponent<BattleMode3PowderTrailController>();
        var original = ScriptableObject.CreateInstance<Tile>();
        var explosion = ScriptableObject.CreateInstance<Tile>();
        original.flags = explosion.flags = TileFlags.None;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        System.Type type = typeof(BattleMode3PowderTrailController);
        try
        {
            type.GetField("groundTilemap", flags).SetValue(controller, map);
            type.GetMethod("BuildTrailCells", flags).Invoke(controller, null);
            var cells = (List<Vector3Int>)type.GetField("trailCells", flags).GetValue(controller);
            var transforms = (Dictionary<Vector3Int, Matrix4x4>)type.GetField("explosionTransformByCell", flags).GetValue(controller);
            foreach (string field in new[] { "horizontalExplosionTiles", "horizontalExplosionTilesFlippedY",
                "verticalExplosionTiles", "verticalExplosionTilesFlippedX", "cornerExplosionTiles" })
                type.GetField(field, flags).SetValue(controller, new[] { explosion });
            Matrix4x4 originalTransform = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));
            foreach (Vector3Int cell in cells)
            {
                map.SetTile(cell, original);
                map.SetTransformMatrix(cell, originalTransform);
            }
            object trail = ((System.Collections.IList)type.GetField("trails", flags).GetValue(controller))[0];
            Vector3Int outside = new Vector3Int(20, 20, 0);
            map.SetTile(outside, original);
            map.SetTransformMatrix(outside, originalTransform);
            type.GetMethod("CacheOriginalTiles", flags).Invoke(controller, new object[] { trail, true });
            // Exercise both ordinary completion and restoration on re-ignition.
            foreach (string restore in new[] { "RestoreOriginalTiles", "RestoreStableTrailStateIfNeeded" })
            {
                type.GetMethod("ApplyExplosionTileFrame", flags).Invoke(controller, new object[] { trail, 0 });
                foreach (Vector3Int cell in cells)
                {
                    Assert.AreSame(explosion, map.GetTile(cell));
                    Assert.AreEqual(transforms[cell], map.GetTransformMatrix(cell));
                }
                type.GetMethod(restore, flags).Invoke(controller,
                    restore == "RestoreOriginalTiles" ? new[] { trail } : new object[] { trail, true });
                foreach (Vector3Int cell in cells)
                {
                    Assert.AreSame(original, map.GetTile(cell));
                    Assert.AreEqual(originalTransform, map.GetTransformMatrix(cell));
                }
                Assert.AreSame(original, map.GetTile(outside));
                Assert.AreEqual(originalTransform, map.GetTransformMatrix(outside));
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(original);
            Object.DestroyImmediate(explosion);
        }
    }

    [Test]
    public void PowderFireStaysOnTheConnectedTrail()
    {
        var root = new GameObject("Separate powder trails", typeof(Grid));
        root.SetActive(false);
        var mapObject = new GameObject("Ground", typeof(Tilemap));
        mapObject.transform.SetParent(root.transform);
        Tilemap map = mapObject.GetComponent<Tilemap>();
        var controller = root.AddComponent<BattleMode3PowderTrailController>();
        var floor = ScriptableObject.CreateInstance<Tile>();
        var fire = ScriptableObject.CreateInstance<Tile>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        System.Type type = typeof(BattleMode3PowderTrailController);
        try
        {
            type.GetField("groundTilemap", flags).SetValue(controller, map);
            // The whole ring is one trail. Without its sides, the top and bottom rows do not touch.
            type.GetMethod("BuildTrailCells", flags).Invoke(controller, null);
            Assert.AreEqual(1, controller.TrailCount);
            type.GetField("verticalSegments", flags).SetValue(controller, null);
            type.GetField("cornerCells", flags).SetValue(controller, null);
            type.GetMethod("BuildTrailCells", flags).Invoke(controller, null);
            Assert.AreEqual(2, controller.TrailCount);

            foreach (string field in new[] { "horizontalExplosionTiles", "horizontalExplosionTilesFlippedY" })
                type.GetField(field, flags).SetValue(controller, new[] { fire });
            var cells = new List<Vector3Int>((List<Vector3Int>)type.GetField("trailCells", flags).GetValue(controller));
            foreach (Vector3Int cell in cells) map.SetTile(cell, floor);

            var trailOf = (Dictionary<Vector3Int, int>)type.GetField("trailByCell", flags).GetValue(controller);
            int top = cells[0].y, lit = trailOf[cells[0]];
            Assert.That(cells.Exists(cell => cell.y != top));
            foreach (Vector3Int cell in cells) Assert.AreEqual(cell.y == top, trailOf[cell] == lit, cell.ToString());
            object trail = ((System.Collections.IList)type.GetField("trails", flags).GetValue(controller))[lit];
            type.GetMethod("CacheOriginalTiles", flags).Invoke(controller, new object[] { trail, true });
            type.GetMethod("ApplyExplosionTileFrame", flags).Invoke(controller, new object[] { trail, 0 });
            foreach (Vector3Int cell in cells)
                Assert.AreSame(cell.y == top ? fire : floor, map.GetTile(cell), cell.ToString());
            type.GetMethod("RestoreOriginalTiles", flags).Invoke(controller, new[] { trail });
            foreach (Vector3Int cell in cells) Assert.AreSame(floor, map.GetTile(cell));
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(floor);
            Object.DestroyImmediate(fire);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CandidateScorePruning_PreservesExhaustiveWinnerWithDetoursAndUnreachableTargets(bool farm)
    {
        var random = new System.Random(81723);
        int skipped = 0;
        for (int scenario = 0; scenario < 100; scenario++)
        {
            float exhaustiveScore = float.NegativeInfinity;
            float prunedScore = float.NegativeInfinity;
            int exhaustiveWinner = -1, prunedWinner = -1;
            for (int candidate = 0; candidate < 64; candidate++)
            {
                int minimumDistance = random.Next(0, 15);
                int actualDistance = minimumDistance + random.Next(0, 8);
                float baseScore = farm ? random.Next(1, 6) * 1000f : random.Next(0, 3) * 0.15f;
                float noise = (float)random.NextDouble() - 0.5f;
                bool reachable = random.Next(0, 4) != 0;
                float score = baseScore - actualDistance * 10f + noise;
                if (reachable && score > exhaustiveScore)
                {
                    exhaustiveScore = score;
                    exhaustiveWinner = candidate;
                }
                if (!BattleModeComController.CanDistanceScoredCandidateImprove(
                        minimumDistance, farm ? baseScore : 0.3f, noise, prunedScore))
                {
                    skipped++;
                    continue;
                }
                if (reachable && score > prunedScore)
                {
                    prunedScore = score;
                    prunedWinner = candidate;
                }
            }
            Assert.AreEqual(exhaustiveWinner, prunedWinner, $"Scenario {scenario}");
            Assert.AreEqual(exhaustiveScore, prunedScore);
        }
        Assert.Greater(skipped, 0, "The bound must actually avoid unnecessary searches.");
    }

    [Test]
    public void CandidateScorePruning_PreservesFirstWinnerOnExactTie()
    {
        Assert.IsFalse(BattleModeComController.CanDistanceScoredCandidateImprove(2, 1000f, 0f, 980f));
        Assert.IsTrue(BattleModeComController.CanDistanceScoredCandidateImprove(2, 2000f, 0f, 980f));
        Assert.IsTrue(BattleModeComController.CanDistanceScoredCandidateImprove(20, 0.3f, 0f, float.NegativeInfinity));
    }

    [Test]
    public void PathDirectionOrder_MatchesOriginalScoringAcrossArena()
    {
        var start = new Vector2Int(-3, 5);
        var expected = new Vector2Int[4];
        var actual = new Vector2Int[4];
        foreach (var preference in new[] { Vector2Int.zero, Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down })
        for (int x = -16; x <= 16; x++)
        for (int y = -16; y <= 16; y++)
        {
            var goal = start + new Vector2Int(x, y);
            BattleModeComController.SortPathDirections(start, goal, preference, expected);
            BattleModeComController.FillPathDirectionOrder(start, goal, preference, actual);
            CollectionAssert.AreEqual(expected, actual, $"goal={goal} preference={preference}");
        }
    }

    [Test]
    public void PathDirectionOrder_PreservesTiesMovementPreferenceAndCallerStorage()
    {
        System.Span<Vector2Int> first = stackalloc Vector2Int[4];
        System.Span<Vector2Int> second = stackalloc Vector2Int[4];
        BattleModeComController.FillPathDirectionOrder(Vector2Int.zero, Vector2Int.one, Vector2Int.zero, first);
        Assert.AreEqual(Vector2Int.up, first[0]);
        Assert.AreEqual(Vector2Int.right, first[1]);
        Assert.AreEqual(Vector2Int.down, first[2]);
        Assert.AreEqual(Vector2Int.left, first[3]);
        BattleModeComController.FillPathDirectionOrder(Vector2Int.zero, Vector2Int.zero, Vector2Int.down, second);
        Assert.AreEqual(Vector2Int.down, second[0]);
        Assert.AreEqual(Vector2Int.up, first[0], "Another search must not overwrite its caller's directions.");
        BattleModeComController.FillPathDirectionOrder(Vector2Int.zero, Vector2Int.one, Vector2Int.right, first);
        Assert.AreEqual(Vector2Int.right, first[0]);

        long allocatedBefore = System.GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 64; i++)
            BattleModeComController.FillPathDirectionOrder(Vector2Int.zero, Vector2Int.one, Vector2Int.right, first);
        long allocatedAfter = System.GC.GetAllocatedBytesForCurrentThread();
        Assert.AreEqual(allocatedBefore, allocatedAfter, "Ordering each BFS node must not allocate an array.");
    }

    [Test]
    public void DisabledItemPrioritySummary_DoesNotProbeSceneOrRequireSettings()
    {
        var owner = new GameObject("DisabledSummary_Test");
        if (!owner.TryGetComponent<Collider2D>(out _)) owner.AddComponent<BoxCollider2D>();
        owner.SetActive(false);
        try
        {
            var controller = owner.AddComponent<BattleModeComController>();
            InitializeAwake(controller);
            MethodInfo summary = typeof(BattleModeComController).GetMethod(
                "BuildItemPrioritySummary", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(summary);
            Assert.AreEqual(string.Empty, summary.Invoke(controller, new object[] { null, Vector2Int.zero, 12 }));
        }
        finally
        {
            Object.DestroyImmediate(owner);
        }
    }

    [Test]
    public void ExpensiveCalls_RetainOnlyThreeLargestCallsWithPlayerAndAllocations()
    {
        var frame = new GameplayPerformanceCapture.Frame();
        long millisecond = System.Diagnostics.Stopwatch.Frequency / 1000;
        frame.RecordExpensiveCall("farm", 2, millisecond * 10, 1024);
        frame.RecordExpensiveCall("path", 3, millisecond * 30, 2048);
        frame.RecordExpensiveCall("items", 1, millisecond * 20, 4096);
        frame.RecordExpensiveCall("tiny", 4, millisecond, 128);
        Assert.AreEqual("path", frame.ExpensiveCalls[0].Operation);
        Assert.AreEqual(3, frame.ExpensiveCalls[0].PlayerId);
        Assert.AreEqual(2048, frame.ExpensiveCalls[0].AllocatedBytes);
        Assert.AreEqual("items", frame.ExpensiveCalls[1].Operation);
        Assert.AreEqual("farm", frame.ExpensiveCalls[2].Operation);
    }

    [TestCase(BattleModeComputerLevel.Easy, 0.36f, 0.1f, 6)]
    [TestCase(BattleModeComputerLevel.Normal, 0.22f, 0.06f, 9)]
    [TestCase(BattleModeComputerLevel.Hard, 0.14f, 0.035f, 12)]
    public void DifficultyReset_RestoresEveryFieldWithoutMutatingOtherPlayers(
        BattleModeComputerLevel level, float decisionInterval, float dangerInterval, int searchDepth)
    {
        var playerOne = BattleModeComDifficultySettings.For(level);
        var playerTwo = BattleModeComDifficultySettings.For(level);
        var fields = typeof(BattleModeComDifficultySettings).GetFields(BindingFlags.Public | BindingFlags.Instance);
        var expected = new object[fields.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            expected[i] = fields[i].GetValue(playerTwo);
            object changed = fields[i].FieldType == typeof(float) ? (object)(-123f) :
                fields[i].FieldType == typeof(bool) ? !(bool)expected[i] :
                fields[i].FieldType == typeof(int) ? -123 : (object)(BattleModeComputerLevel)(-123);
            fields[i].SetValue(playerOne, changed);
        }

        playerOne.ResetFor(level);
        Assert.AreNotSame(playerOne, playerTwo);
        for (int i = 0; i < fields.Length; i++)
        {
            Assert.AreEqual(expected[i], fields[i].GetValue(playerOne), fields[i].Name);
            Assert.AreEqual(expected[i], fields[i].GetValue(playerTwo), "Other player: " + fields[i].Name);
        }
        Assert.AreEqual(decisionInterval, playerOne.decisionInterval);
        Assert.AreEqual(dangerInterval, playerOne.dangerDecisionInterval);
        Assert.AreEqual(searchDepth, playerOne.searchDepth);
    }

    [TestCase(BattleModeComputerLevel.Easy, false, 2f, 2f, true)]
    [TestCase(BattleModeComputerLevel.Easy, false, 0.5f, 0.5f, false)]
    [TestCase(BattleModeComputerLevel.Easy, false, 0.3f, 0.3f, false)]
    [TestCase(BattleModeComputerLevel.Easy, false, 0f, 2f, false)]
    [TestCase(BattleModeComputerLevel.Easy, false, 0.8f, 2f, false)]
    [TestCase(BattleModeComputerLevel.Easy, true, 2f, 2f, false)]
    [TestCase(BattleModeComputerLevel.Normal, false, 2f, 2f, false)]
    [TestCase(BattleModeComputerLevel.Hard, false, 2f, 2f, false)]
    [TestCase(BattleModeComputerLevel.Easy, false, float.PositiveInfinity, float.PositiveInfinity, false)]
    public void EasyBombAwareness_DelaysEnemyFuseButPreservesOwnAndImmediateDanger(
        BattleModeComputerLevel level, bool ownDanger, float dangerSeconds, float fuseSeconds, bool expected)
    {
        Assert.AreEqual(expected, BattleModeComController.ShouldDelayEasyBombEscape(
            level, ownDanger, dangerSeconds, fuseSeconds, 0.5f));
    }

    [Test]
    public void EasyBombAwareness_LiveThreatKeepsMovementAndProtectsOwnBombs()
    {
        var player = new GameObject("Easy awareness player", typeof(CircleCollider2D));
        if (!player.TryGetComponent<Collider2D>(out _)) player.AddComponent<BoxCollider2D>();
        player.SetActive(false);
        var bombObject = new GameObject("Easy awareness enemy bomb");
        if (!bombObject.TryGetComponent<Collider2D>(out _)) bombObject.AddComponent<BoxCollider2D>();
        bombObject.SetActive(false);
        bombObject.AddComponent<CircleCollider2D>();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            player.transform.position = new Vector2(1000.5f, 1000.5f);
            var owner = player.AddComponent<BombController>();
            var controller = player.AddComponent<BattleModeComController>();
            InitializeAwake(controller);
            typeof(BattleModeComController).GetField("bombController", flags).SetValue(controller, owner);
            var bomb = bombObject.AddComponent<Bomb>();
            typeof(Bomb).GetField("lastPos", flags).SetValue(bomb, new Vector2(1001.5f, 1000.5f));
            typeof(Bomb).GetProperty("PlacedTime").SetValue(bomb, Time.time);
            bomb.FuseSeconds = 2f;
            Bomb.ActiveBombs.Add(bomb);
            var settings = BattleModeComDifficultySettings.For(BattleModeComputerLevel.Easy);
            var delay = typeof(BattleModeComController).GetMethod("ShouldDelayEnemyBombEscape", flags);
            object[] args = { settings, new Vector2Int(1000, 1000), bomb.RemainingFuseSeconds };
            Assert.IsTrue((bool)delay.Invoke(controller, args));
            Assert.IsTrue((bool)delay.Invoke(controller, args), "Repeated evaluations keep the same response.");

            typeof(BattleModeComController).GetField("currentMoveInput", flags).SetValue(controller, Vector2.right);
            typeof(BattleModeComController).GetField("currentHoldActionA", flags).SetValue(controller, true);
            typeof(BattleModeComController).GetMethod("Think", flags).Invoke(controller,
                new object[] { settings, new Vector2Int(1000, 1000), bomb.RemainingFuseSeconds, true });
            Assert.AreEqual(Vector2.right, typeof(BattleModeComController).GetField("currentMoveInput", flags).GetValue(controller));
            Assert.AreEqual(false, typeof(BattleModeComController).GetField("currentHoldActionA", flags).GetValue(controller));

            bomb.IsControlBomb = true;
            Assert.IsFalse((bool)delay.Invoke(controller, args));
            bomb.IsControlBomb = false;
            typeof(Bomb).GetField("owner", flags).SetValue(bomb, owner);
            Assert.IsFalse((bool)delay.Invoke(controller, args), "Own-bomb escape stays immediate.");
        }
        finally
        {
            Object.DestroyImmediate(bombObject);
            Object.DestroyImmediate(player);
        }
    }

    // A COM that saw its own control bomb as about to go off had no time to leave a long blast, so it stood in it.
    [Test]
    public void OwnControlBombLeavesTimeToWalkOutOfItsBlast()
    {
        var player = new GameObject("Control bomb player", typeof(BoxCollider2D));
        player.SetActive(false);
        var bombObject = new GameObject("Control bomb", typeof(BoxCollider2D));
        bombObject.SetActive(false);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            var owner = player.AddComponent<BombController>();
            var controller = player.AddComponent<BattleModeComController>();
            typeof(BattleModeComController).GetField("bombController", flags).SetValue(controller, owner);
            var bomb = bombObject.AddComponent<Bomb>();
            bomb.IsControlBomb = true;
            var blast = typeof(BattleModeComController).GetMethod("SecondsUntilBlast", flags);
            float Seconds() => (float)blast.Invoke(controller, new object[] { bomb });
            Assert.AreEqual(0.65f, Seconds(), "A rival can set it off at any moment.");
            typeof(Bomb).GetField("owner", flags).SetValue(bomb, owner);
            Assert.AreEqual(owner.bombFuseTime, Seconds(), "It waits for the button of the COM.");
            bomb.Rogue = new RogueBombs.Charge { arming = true };
            Assert.AreEqual(0.65f, Seconds(), "The button was pressed.");
        }
        finally
        {
            Object.DestroyImmediate(bombObject);
            Object.DestroyImmediate(player);
        }
    }

    [Test]
    public void DifficultyReset_HandlesLevelChangesAndUnknownLevelAsNormal()
    {
        var settings = BattleModeComDifficultySettings.For(BattleModeComputerLevel.Hard);
        settings.ResetFor(BattleModeComputerLevel.Easy);
        Assert.AreEqual(0f, settings.advancedBombPlanChance);
        Assert.AreEqual(0.25f, settings.escapeAbilityChance);
        settings.ResetFor((BattleModeComputerLevel)999);
        Assert.AreEqual(BattleModeComputerLevel.Normal, settings.difficulty);
        Assert.AreEqual(1f, settings.advancedBombPlanChance);
        Assert.AreEqual(0.5f, settings.escapeAbilityChance);
    }

    [Test]
    public void FrameStatistics_PreservesLongStallsAndComputesNearestRankPercentiles()
    {
        var stats = new GameplayFrameStatistics();
        for (int i = 1; i <= 99; i++) Assert.IsTrue(stats.Add(i));
        Assert.IsTrue(stats.Add(88436.61f));
        Assert.AreEqual(95f, stats.Percentile(0.95f));
        Assert.AreEqual(99f, stats.Percentile(0.99f));
        Assert.AreEqual(88436.61f, stats.MaximumMilliseconds);
        Assert.That(stats.AverageMilliseconds, Is.EqualTo((4950d + 88436.61f) / 100d).Within(0.001d));
        Assert.AreEqual(84, stats.OverBudget);
        Assert.AreEqual(81, stats.Slow20);
        Assert.AreEqual(67, stats.Slow33);
    }

    [Test]
    public void FrameStatistics_ResetsRejectsInvalidSamplesAndBoundsStorage()
    {
        var stats = new GameplayFrameStatistics();
        Assert.IsFalse(stats.Add(float.NaN));
        Assert.IsFalse(stats.Add(float.PositiveInfinity));
        Assert.IsFalse(stats.Add(-1));
        for (int i = 0; i < GameplayFrameStatistics.Capacity; i++) Assert.IsTrue(stats.Add(10));
        Assert.IsFalse(stats.Add(100));
        Assert.AreEqual(10f, stats.Percentile(0.99f));
        stats.Reset();
        Assert.AreEqual(0, stats.Count);
        Assert.AreEqual(0, stats.Slow20);
        Assert.AreEqual(0f, stats.Percentile(0.95f));
        stats.Add(20);
        stats.Add(5);
        Assert.AreEqual(12.5d, stats.AverageMilliseconds);
        Assert.AreEqual(20f, stats.Percentile(0.95f));
    }

    [Test]
    public void CaptureFrames_ExcludeOnlyConfirmedInterruptionsAndResetReusedSlots()
    {
        GameplayPerformanceCapture.Start();
        try
        {
            var frame = GameplayPerformanceCapture.GetFrame(10);
            frame.Milliseconds = 88436.61f;
            Assert.IsTrue(frame.IsGameplaySample, "A long stall with missing state must remain visible.");
            frame.Interruption = GameplayPerformanceInterruption.EditorPause;
            Assert.IsFalse(frame.IsGameplaySample);
            frame.Metrics[0] = 123;
            var reused = GameplayPerformanceCapture.GetFrame(10 + GameplayPerformanceCapture.Capacity);
            Assert.AreSame(frame, reused);
            Assert.AreEqual(0, reused.Milliseconds);
            Assert.IsTrue(double.IsNaN(reused.Metrics[0]));
            Assert.IsTrue(reused.IsGameplaySample);
            Assert.AreEqual(0, reused.Phases[(int)GameplayPerformancePhase.ComThink].Calls);
        }
        finally
        {
            GameplayPerformanceCapture.Stop();
        }
    }

    [Test]
    public void CaptureScopes_AreDisabledByDefaultAndDoNotDoubleCountNestedCategoryTime()
    {
        GameplayPerformanceCapture.Start();
        try
        {
            using (GameplayPerformanceCapture.Measure(GameplayPerformancePhase.Pathfinding))
            {
                using (GameplayPerformanceCapture.Measure(GameplayPerformancePhase.Pathfinding)) { }
            }
            var frame = GameplayPerformanceCapture.GetFrame(Time.frameCount);
            var sample = frame.Phases[(int)GameplayPerformancePhase.Pathfinding];
            Assert.AreEqual(2, sample.Calls);
            Assert.AreEqual(sample.MaximumTicks, sample.TotalTicks, "Only the outer scope contributes to total.");
            GameplayPerformanceCapture.Stop();
            using (GameplayPerformanceCapture.Measure(GameplayPerformancePhase.Pathfinding)) { }
            Assert.AreEqual(2, frame.Phases[(int)GameplayPerformancePhase.Pathfinding].Calls);
        }
        finally
        {
            GameplayPerformanceCapture.Stop();
        }
    }

    [TearDown]
    public void TearDown()
    {
        DestroyInputManagerIfPresent();
    }

    [TestCase(PlayerAction.ActionA)]
    [TestCase(PlayerAction.Select)]
    public void PlayerInputManager_RecognizesSyntheticHeldAndDown(PlayerAction heldAction)
    {
        DestroyInputManagerIfPresent();

        var go = new GameObject("PlayerInputManager_Test");
        var input = go.AddComponent<PlayerInputManager>();

        // Edit Mode does not run Awake on ordinary MonoBehaviours.
        typeof(PlayerInputManager).GetMethod("EnsureProfilesForPlayerCount", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(input, null);
        try
        {
            input.SetSyntheticHeld(2, heldAction, true);

            Assert.IsTrue(input.Get(2, heldAction));
            Assert.IsTrue(input.GetDown(2, heldAction));

            InvokeLateUpdate(input);

            Assert.IsTrue(input.Get(2, heldAction));
            Assert.IsFalse(input.GetDown(2, heldAction));

            input.TapSynthetic(2, PlayerAction.ActionB);

            Assert.IsTrue(input.Get(2, PlayerAction.ActionB));
            Assert.IsTrue(input.GetDown(2, PlayerAction.ActionB));

            input.ClearSyntheticPlayer(2);

            Assert.IsFalse(input.Get(2, heldAction));
            Assert.IsFalse(input.Get(2, PlayerAction.ActionB));
        }
        finally { Object.DestroyImmediate(go); }

    }

    [Test]
    public void ExplosionLine_IsBlockedBySolidTile()
    {
        var blockers = new HashSet<Vector2Int>
        {
            new(1, 0)
        };

        Assert.IsTrue(BattleModeComController.DebugIsTileInExplosionLine(Vector2Int.zero, new Vector2Int(1, 0), 3, blockers));
        Assert.IsFalse(BattleModeComController.DebugIsTileInExplosionLine(Vector2Int.zero, new Vector2Int(2, 0), 3, blockers));
        Assert.IsFalse(BattleModeComController.DebugIsTileInExplosionLine(Vector2Int.zero, new Vector2Int(1, 1), 3, blockers));
    }

    [Test]
    public void CombatPlantEscape_ReturnsFalseWhenNoRouteLeavesBlast()
    {
        var walkable = new HashSet<Vector2Int>
        {
            Vector2Int.zero,
            Vector2Int.up,
            Vector2Int.down,
            Vector2Int.left,
            Vector2Int.right
        };

        bool canEscape = BattleModeComController.DebugCanPlantBombWithEscape(
            Vector2Int.zero,
            2,
            walkable,
            blockingTiles: null,
            maxDepth: 4);

        Assert.IsFalse(canEscape);
    }

    [Test]
    public void SummaryLog_ContainsActionReasonAndPlayerId()
    {
        string summary = BattleModeComDiagnostics.FormatSummary(
            "BattleMode_1",
            123,
            3,
            BattleModeComputerLevel.Normal,
            BattleModeComActionType.CombatPlant,
            "(2, 0)",
            Vector2Int.zero,
            "safe",
            "found",
            "target in blast line",
            "ActionA");

        StringAssert.Contains("playerId:3", summary);
        StringAssert.Contains("action:CombatPlant", summary);
        StringAssert.Contains("reason:target in blast line", summary);
    }

    private static void InitializeAwake(Component component)
    {
        Assert.IsNotNull(component, "Fixture must supply concrete required colliders before adding gameplay components.");
        component.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(component, null);
    }

    private static void InvokeLateUpdate(PlayerInputManager input)
    {
        MethodInfo method = typeof(PlayerInputManager).GetMethod(
            "LateUpdate",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.NotNull(method);
        method.Invoke(input, null);
    }

    private static void DestroyInputManagerIfPresent()
    {
        if (PlayerInputManager.Instance != null)
            Object.DestroyImmediate(PlayerInputManager.Instance.gameObject);
    }
}
#endif
