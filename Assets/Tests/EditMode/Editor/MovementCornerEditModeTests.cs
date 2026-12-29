#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using Mirror;
using NUnit.Framework;
using UnityEngine;

// How the player stands against a block, rounds a corner and walks on after a kick. Every case runs through
// the tick that the server and the owner's prediction use, which calls the same Update and FixedUpdate as offline.
public sealed partial class OnlineRoomEditModeTests
{
    const int HoldUp = 1, HoldDown = 2, HoldLeft = 4, HoldRight = 8;

    static List<Vector2> Hold(ProbeWorld world, int held, int ticks)
    {
        world.movement.enabled = true; // the network tick skips a disabled player
        var path = new List<Vector2> { world.body.position };
        for (int i = 0; i < ticks; i++)
        {
            world.movement.SimulateNetworkMovementTick(held);
            world.Step();
            path.Add(world.body.position);
        }
        return path;
    }

    [Test]
    public void MovementCorner_PressingAgainstTheMiddleOfABlockStays([Values(-3, -2, -1, 0, 1, 2, 3)] int pixels)
    {
        // Pillar in (2,2): from below pressing up, and from the left pressing right.
        foreach (bool vertical in new[] { true, false })
        {
            Vector2 start = vertical ? new Vector2(2 + pixels / 16f, 1) : new Vector2(1, 2 + pixels / 16f);
            using var world = new ProbeWorld(start);
            foreach (var at in Hold(world, vertical ? HoldUp : HoldRight, 60))
                Assert.That(Vector2.Distance(at, start), Is.LessThan(0.001f), "the player slid to " + at);
        }
    }

    [Test]
    public void MovementCorner_PressingNearTheEdgeOfABlockRoundsIt([Values(-8, -6, -4, 4, 6, 8)] int pixels)
    {
        float lane = pixels > 0 ? 3 : 1;
        using (var world = new ProbeWorld(new Vector2(2 + pixels / 16f, 1)))
        {
            var path = Hold(world, HoldUp, 30);
            Assert.AreEqual(lane, path[^1].x, 0.001f); Assert.Greater(path[^1].y, 1.5f);
        }
        using (var world = new ProbeWorld(new Vector2(1, 2 + pixels / 16f)))
        {
            var path = Hold(world, HoldRight, 30);
            Assert.AreEqual(lane, path[^1].y, 0.001f); Assert.Greater(path[^1].x, 1.5f);
        }
    }

    [TestCase(2, 1, HoldRight | HoldUp, 3, 2)]
    [TestCase(4, 5, HoldLeft | HoldDown, 3, 4)]
    [TestCase(1, 2, HoldUp | HoldRight, 2, 3)]
    [TestCase(7, 4, HoldDown | HoldLeft, 6, 3)]
    public void MovementCorner_TwoDirectionsCutTheCorner(int x, int y, int held, int targetX, int targetY)
    {
        Vector2 start = new(x, y), target = new(targetX, targetY);
        int straight;
        using (var world = new ProbeWorld(new Vector2(1, 1)))
            straight = Hold(world, HoldRight, 80).FindIndex(at => at.x >= 3 - 0.001f);
        Assert.Greater(straight, 0);

        using var corner = new ProbeWorld(start);
        var path = Hold(corner, held, 80);
        int arrived = path.FindIndex(at => Vector2.Distance(at, target) < 0.13f);
        Assert.Greater(arrived, 0, "the player never rounded the corner");
        Assert.Less(arrived, straight, "the corner takes as long as walking its two sides");
        int diagonal = 0;
        for (int i = 1; i <= arrived; i++)
            if (Mathf.Abs(path[i].x - path[i - 1].x) > 0.001f && Mathf.Abs(path[i].y - path[i - 1].y) > 0.001f) diagonal++;
        Assert.Greater(diagonal, 0, "the player turned at a right angle");
    }

    [Test]
    public void MovementCorner_TwoDirectionsAreAsFastAsOne([Values(4, 6, 8, 10)] int pixels)
    {
        int Rounded(int held)
        {
            using var world = new ProbeWorld(new Vector2(2 + pixels / 16f, 1));
            return Hold(world, held, 60).FindIndex(at => Mathf.Abs(at.x - 3) < 0.001f && at.y >= 1.75f);
        }
        int one = Rounded(HoldUp), two = Rounded(HoldUp | HoldRight);
        Assert.Greater(one, 0); Assert.Greater(two, 0);
        // The first step still walks along the block, before the turn starts.
        Assert.LessOrEqual(two, one + 1);
    }

    // In Edit Mode the bomb of these tests only makes its first step. The motor ignores it anyway, because it is on its way.
    [Test]
    public void MovementKick_ThePlayerNeverStopsForIt([Values(0, 3, 5, 6)] int pixelsBefore, [Values(2f, 4f, 6f, 9f)] float speed)
    {
        Vector2 start = new(2 - pixelsBefore / 16f, 1);
        List<Vector2> expected;
        using (var free = new ProbeWorld(start))
        {
            free.movement.speed = speed;
            expected = Hold(free, HoldRight, 12);
        }
        Assert.Greater(expected[^1].x, start.x + 0.4f);
        using var world = new ProbeWorld(start);
        world.movement.speed = speed;
        world.AddKickableBomb(new Vector2(3, 1));
        var path = Hold(world, HoldRight, 12);
        Assert.IsTrue(world.bomb.IsBeingKicked);
        Assert.AreEqual(expected, path, "a kick costs no step");
    }

    [Test]
    public void MovementKick_AWallBehindDoesNotStopThePlayer()
    {
        var path = new List<Vector2>();
        foreach (bool bomb in new[] { false, true })
        {
            using var world = new ProbeWorld(new Vector2(1, 1)); // The border of the arena is at 0.
            if (bomb) world.AddKickableBomb(new Vector2(2, 1));
            var steps = Hold(world, HoldRight, 8);
            if (bomb) Assert.AreEqual(path, steps); else path = steps;
        }
    }

    [Test]
    public void MovementKick_OneTouchFromTheNextTileIsEnough()
    {
        using var world = new ProbeWorld(new Vector2(1, 1));
        world.AddKickableBomb(new Vector2(2, 1));
        Hold(world, HoldRight, 1);
        Assert.IsTrue(world.bomb.IsBeingKicked);
    }

    [Test]
    public void MovementKick_TurningBackOutsideOfTheTileOfAFreshBombKicksIt([Values(9, 10, 12, 15)] int pixels)
    {
        // A bomb just planted is not solid yet. The player left its tile and turns back.
        using var world = new ProbeWorld(new Vector2(3 - pixels / 16f, 1));
        world.AddKickableBomb(new Vector2(3, 1));
        world.bomb.GetComponent<Collider2D>().isTrigger = true;
        Hold(world, HoldRight, 1);
        Assert.IsTrue(world.bomb.IsBeingKicked);
    }

    [Test]
    public void MovementKick_InsideOfTheTileOfAFreshBombNothingHappens([Values(0, 4, 7)] int pixels)
    {
        using var world = new ProbeWorld(new Vector2(3 - pixels / 16f, 1));
        world.AddKickableBomb(new Vector2(3, 1));
        world.bomb.GetComponent<Collider2D>().isTrigger = true;
        Hold(world, HoldRight, 1);
        Assert.IsFalse(world.bomb.IsBeingKicked);
    }

    sealed partial class ProbeWorld
    {
        public Bomb bomb;

        public void AddKickableBomb(Vector2 cell)
        {
            var root = new GameObject("ProbeBomb") { layer = LayerMask.NameToLayer("Bomb") };
            walls.Add(root);
            root.transform.position = cell;
            var shape = root.AddComponent<BoxCollider2D>(); shape.size = Vector2.one * 0.9f;
            bomb = root.AddComponent<Bomb>();
            if (!root.TryGetComponent<Rigidbody2D>(out var bombBody)) bombBody = root.AddComponent<Rigidbody2D>();
            bombBody.bodyType = RigidbodyType2D.Kinematic; bombBody.position = cell;
            typeof(Bomb).GetField("bombCollider", ProbeFlags).SetValue(bomb, shape);
            typeof(Bomb).GetField("rb", ProbeFlags).SetValue(bomb, bombBody);
            typeof(Bomb).GetField("lastPos", ProbeFlags).SetValue(bomb, cell);
            Bomb.ActiveBombs.Add(bomb); // Its OnEnable does not run in Edit Mode.

            var kick = actor.AddComponent<BombKickAbility>();
            foreach (var behaviour in actor.GetComponents<MonoBehaviour>()) behaviour.enabled = false;
            typeof(BombKickAbility).GetField("movement", ProbeFlags).SetValue(kick, movement);
            typeof(BombKickAbility).GetField("enabledAbility", ProbeFlags).SetValue(kick, true);
            typeof(MovementController).GetField("movementAbilities", ProbeFlags).SetValue(movement, new IMovementAbility[] { kick });
            movement.obstacleMask |= 1 << root.layer; movement.RefreshObstacleContactFilter();
            Physics2D.SyncTransforms();
        }
    }
}
#endif
