#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using Mirror;
using NUnit.Framework;
using UnityEngine;

// How the player stands against a block, rounds a corner and stays in place after a kick. Every case runs through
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

    [Test]
    public void MovementKick_PlayerHoldsThePlaceForThreeStepsWhilePressingTowardsTheBomb()
    {
        using var world = new ProbeWorld(new Vector2(1, 1));
        world.AddKickableBomb(new Vector2(2, 1));
        var path = Hold(world, HoldRight, 1);
        Assert.IsTrue(world.bomb.IsBeingKicked);
        // Its coroutine does not run in Edit Mode: take the bomb out of the way as the kick would.
        world.bomb.transform.position = new Vector3(6, 5); Physics2D.SyncTransforms();
        path.AddRange(Hold(world, HoldRight, 12).GetRange(1, 12));
        for (int i = 1; i <= 3; i++) Assert.AreEqual(path[0], path[i], "step " + i);
        Assert.Greater(path[^1].x, 1.3f, "the hold must end");
    }

    [Test]
    public void MovementKick_AnotherDirectionEndsTheHold()
    {
        using var world = new ProbeWorld(new Vector2(1, 1));
        world.AddKickableBomb(new Vector2(2, 1));
        Hold(world, HoldRight, 1);
        Assert.IsTrue(world.bomb.IsBeingKicked);
        Assert.Greater(Hold(world, HoldUp, 2)[^1].y, 1);
        Assert.AreEqual(0, world.movement.CaptureNetworkMovementState().kickHold);
    }

    [Test]
    public void MovementKick_HoldSurvivesTheSnapshotOfTheOwner()
    {
        using var world = new ProbeWorld(new Vector2(1, 1));
        typeof(MovementController).GetMethod("StartKickHold", ProbeFlags).Invoke(world.movement, new object[] { Vector2.right });
        Hold(world, HoldRight, 1); // the direction of the previous step is not the kick's yet when the hold starts here
        var state = world.movement.CaptureNetworkMovementState();
        Assert.AreEqual(2, state.kickHold);
        using (var writer = NetworkWriterPool.Get())
        { writer.Write(state); state = new NetworkReader(writer.ToArray()).Read<MovementController.NetworkMovementState>(); }
        Hold(world, HoldRight, 6);
        world.movement.RestoreNetworkMovementState(state);
        var replay = Hold(world, HoldRight, 6);
        Assert.AreEqual(replay[0], replay[2], "the two steps that were left are held again");
        Assert.Greater(replay[^1].x, replay[0].x);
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
