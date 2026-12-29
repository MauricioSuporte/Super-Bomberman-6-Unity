#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Netcode;
using NUnit.Framework;
using UnityEngine;

// The movement step reuses its obstacle boxes (MovementController.GetObstacleHitCount). These
// walk the same routes with and without the reuse and require the same position every step.
public sealed partial class OnlineRoomEditModeTests
{
    const BindingFlags ProbeFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly FieldInfo ProbeCacheDisabled =
        typeof(MovementController).GetField("obstacleProbeCacheDisabled", BindingFlags.Static | BindingFlags.NonPublic);

    [Test]
    public void MovementProbeCache_WalkThroughPillarsMatchesUncachedPath()
    {
        // Straight runs, a turn taken off centre, a run into a wall and a turn into a pillar.
        var route = new List<(Vector2 dir, int steps)>
        {
            (Vector2.right, 50), (Vector2.up, 40), (Vector2.left, 25), (Vector2.down, 30),
            (Vector2.right, 12), (Vector2.up, 18), (Vector2.right, 30), (Vector2.down, 45), (Vector2.left, 60),
        };
        AssertSameRoute(new Vector2(1.0f, 1.3f), route);
    }

    [Test]
    public void MovementProbeCache_TurnsMidTileMatchUncachedPath()
    {
        // Short taps flip the axis while the player is between tile centres.
        var route = new List<(Vector2 dir, int steps)>();
        Vector2[] turns = { Vector2.right, Vector2.up, Vector2.left, Vector2.up, Vector2.right, Vector2.down };
        for (int i = 0; i < 36; i++)
            route.Add((turns[i % turns.Length], 3 + i % 7));
        AssertSameRoute(new Vector2(3.4f, 1.0f), route);
    }

    [Test]
    public void MovementProbeCache_AbilityMovingABlockerMatchesUncachedPath()
    {
        // A kick-like ability clears the block in front of the player from inside the blocked
        // check, which asks the same box again: the reuse must see the block gone.
        int cachedKicks = 0, freshKicks = 0;
        var route = new List<(Vector2 dir, int steps)> { (Vector2.right, 45), (Vector2.left, 20) };
        List<Vector2> cached = WalkRoute(new Vector2(1, 1), route, false, world => world.AddKickable(new Vector2(3, 1), () => cachedKicks++));
        List<Vector2> fresh = WalkRoute(new Vector2(1, 1), route, true, world => world.AddKickable(new Vector2(3, 1), () => freshKicks++));
        Assert.AreEqual(1, freshKicks, "the uncached walk kicks the block once");
        Assert.AreEqual(freshKicks, cachedKicks);
        Assert.Greater(fresh[45].x, 3.5f, "the player walks through the cleared cell");
        Assert.AreEqual(fresh.Count, cached.Count);
        for (int i = 0; i < fresh.Count; i++)
            Assert.AreEqual(fresh[i], cached[i], "step " + i);
    }

    [Test]
    public void MovementProbeCache_ReusesBoxesOnlyInsideAStep()
    {
        using var world = new ProbeWorld(new Vector2(1, 1));
        var hitCount = typeof(MovementController).GetMethod("GetObstacleHitCount", ProbeFlags);
        object[] Probe(Vector2 p) => new object[] { p, Vector2.one * 0.6f };
        var wall = world.walls[0];
        Vector2 at = wall.transform.position;
        Assert.IsTrue((int)hitCount.Invoke(world.movement, Probe(at)) > 0);

        var scope = (IDisposable)typeof(MovementController).GetMethod("BeginObstacleProbeCache", ProbeFlags).Invoke(world.movement, null);
        Assert.IsTrue((int)hitCount.Invoke(world.movement, Probe(at)) > 0);
        wall.transform.position += new Vector3(40, 0); Physics2D.SyncTransforms();
        Assert.IsTrue((int)hitCount.Invoke(world.movement, Probe(at)) > 0, "inside a step the stored box is reused");
        typeof(MovementController).GetMethod("InvalidateObstacleProbes", ProbeFlags).Invoke(world.movement, null);
        Assert.IsFalse((int)hitCount.Invoke(world.movement, Probe(at)) > 0, "invalidation asks Box2D again");
        Assert.IsFalse((int)hitCount.Invoke(world.movement, Probe(at)) > 0, "the empty answer is stored too");
        wall.transform.position -= new Vector3(40, 0); Physics2D.SyncTransforms();
        typeof(MovementController).GetMethod("InvalidateObstacleProbes", ProbeFlags).Invoke(world.movement, null);
        Assert.IsTrue((int)hitCount.Invoke(world.movement, Probe(at)) > 0);
        scope.Dispose();

        wall.transform.position += new Vector3(40, 0); Physics2D.SyncTransforms();
        Assert.IsFalse((int)hitCount.Invoke(world.movement, Probe(at)) > 0, "outside a step every probe is fresh");
    }

    static void AssertSameRoute(Vector2 start, List<(Vector2 dir, int steps)> route)
    {
        List<Vector2> cached = WalkRoute(start, route, disabled: false);
        List<Vector2> fresh = WalkRoute(start, route, disabled: true);
        Assert.AreEqual(fresh.Count, cached.Count);
        float travelled = 0;
        for (int i = 1; i < fresh.Count; i++) travelled += Vector2.Distance(fresh[i - 1], fresh[i]);
        Assert.Greater(travelled, 5f, "the route must move the player");
        int blocked = 0;
        for (int i = 0; i < fresh.Count; i++)
        {
            Assert.AreEqual(fresh[i].x, cached[i].x, 0f, "x at step " + i);
            Assert.AreEqual(fresh[i].y, cached[i].y, 0f, "y at step " + i);
            if (i > 0 && fresh[i] == fresh[i - 1]) blocked++;
        }
        Assert.Greater(blocked, 0, "the route must hit walls");
    }

    static List<Vector2> WalkRoute(Vector2 start, List<(Vector2 dir, int steps)> route, bool disabled, Action<ProbeWorld> setup = null)
    {
        bool previous = (bool)ProbeCacheDisabled.GetValue(null);
        ProbeCacheDisabled.SetValue(null, disabled);
        try
        {
            using var world = new ProbeWorld(start);
            setup?.Invoke(world);
            var turn = typeof(MovementController).GetMethod("HandleSingleAxisTurn", ProbeFlags);
            var fixedUpdate = typeof(MovementController).GetMethod("FixedUpdate", ProbeFlags);
            var path = new List<Vector2> { world.body.position };
            foreach (var (dir, steps) in route)
            {
                for (int i = 0; i < steps; i++)
                {
                    // Update reads the held direction, FixedUpdate moves; same order as the player loop.
                    var scope = (IDisposable)typeof(MovementController).GetMethod("BeginObstacleProbeCache", ProbeFlags).Invoke(world.movement, null);
                    turn.Invoke(world.movement, new object[] { dir, true, false });
                    scope.Dispose();
                    fixedUpdate.Invoke(world.movement, null);
                    world.Step();
                    path.Add(world.body.position);
                }
            }
            return path;
        }
        finally { ProbeCacheDisabled.SetValue(null, previous); }
    }

    sealed partial class ProbeWorld : IDisposable
    {
        const int WallLayer = 29;
        readonly NetSync.NetMode oldMode = NetSync.Mode;
        readonly bool oldPaused = (bool)PusherFixture.Paused.GetValue(null);
        public readonly GameObject actor;
        public readonly MovementController movement;
        public readonly Rigidbody2D body;
        public readonly List<GameObject> walls = new();

        public ProbeWorld(Vector2 start)
        {
            NetSync.Mode = NetSync.NetMode.Offline; PusherFixture.Paused.SetValue(null, false);
            // An 8x7 arena: border walls and a pillar on every even cell, as in a Battle stage.
            for (int x = 0; x <= 8; x++)
                for (int y = 0; y <= 6; y++)
                    if (x == 0 || y == 0 || x == 8 || y == 6 || (x % 2 == 0 && y % 2 == 0))
                        walls.Add(MakeWall(new Vector2(x, y)));

            actor = new GameObject("ProbePlayer"); actor.SetActive(false); actor.tag = "Player";
            var shape = actor.AddComponent<BoxCollider2D>(); shape.size = Vector2.one * 0.8f;
            movement = actor.AddComponent<MovementController>();
            body = actor.GetComponent<Rigidbody2D>(); body.bodyType = RigidbodyType2D.Kinematic; body.gravityScale = 0; body.freezeRotation = true;
            typeof(MovementController).GetProperty(nameof(MovementController.Rigidbody)).SetValue(movement, body);
            foreach (var behaviour in actor.GetComponents<MonoBehaviour>()) behaviour.enabled = false;
            actor.SetActive(true);
            body.position = start; actor.transform.position = start;
            movement.obstacleMask = 1 << WallLayer; movement.RefreshObstacleContactFilter();
            Physics2D.SyncTransforms();
        }

        public void AddKickable(Vector2 cell, Action kicked)
        {
            var block = MakeWall(cell);
            walls.Add(block);
            Physics2D.SyncTransforms();
            typeof(MovementController).GetField("movementAbilities", ProbeFlags)
                .SetValue(movement, new IMovementAbility[] { new KickAway(block, kicked) });
        }

        sealed class KickAway : IMovementAbility
        {
            readonly GameObject block;
            readonly Action kicked;
            public KickAway(GameObject block, Action kicked) { this.block = block; this.kicked = kicked; }
            public string Id => "ProbeKick";
            public bool IsEnabled => true;
            public void Enable() { }
            public void Disable() { }
            public bool TryHandleBlockedHit(Collider2D hit, Vector2 direction, float tileSize, LayerMask obstacleMask)
            {
                if (hit == null || hit.gameObject != block) return false;
                block.transform.position += new Vector3(50, 0);
                Physics2D.SyncTransforms();
                kicked();
                return true;
            }
        }

        GameObject MakeWall(Vector2 cell)
        {
            var wall = new GameObject("ProbeWall"); wall.layer = WallLayer;
            wall.transform.position = cell;
            wall.AddComponent<BoxCollider2D>().size = Vector2.one;
            return wall;
        }

        public void Step()
        {
            var mode = Physics2D.simulationMode;
            try { Physics2D.simulationMode = SimulationMode2D.Script; Physics2D.Simulate(Time.fixedDeltaTime); }
            finally { Physics2D.simulationMode = mode; }
        }

        public void Dispose()
        {
            if (bomb) Bomb.ActiveBombs.Remove(bomb);
            UnityEngine.Object.DestroyImmediate(actor);
            foreach (var wall in walls) UnityEngine.Object.DestroyImmediate(wall);
            NetSync.Mode = oldMode; PusherFixture.Paused.SetValue(null, oldPaused);
        }
    }
}
#endif
