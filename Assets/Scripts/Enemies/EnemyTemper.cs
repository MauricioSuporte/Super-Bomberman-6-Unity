using UnityEngine;

// How bold the common enemies are in the modes that go through room after room. Their own tricks stay the same.
public static class EnemyTemper
{
    // As fast as on the hard level of the Normal Game.
    public const float Speed = 1.5f;
    public static float Pace => EndlessRun.Active ? EndlessRun.Pace : Speed;
    // From how many tiles away they notice somebody in the last world.
    public const int Sight = 4;

    // 0: as drawn. 1: they turn at every crossing. 2: they also go after whoever comes close.
    public static int Level => RogueRun.Active ? RogueRun.World - 1 : EndlessRun.Active ? EndlessRun.Temper : 0;

    static bool Counts(EnemyMovementController enemy) => enemy.gameObject.layer == LayerMask.NameToLayer("Enemy");

    public static bool Hurries(EnemyMovementController enemy) => QuickRooms.Active && Counts(enemy);
    public static bool Turns(EnemyMovementController enemy) => Level > 0 && Counts(enemy);

    // How far an enemy looks for a way to somebody. Zero when it wanders.
    public static int Reach(EnemyMovementController enemy, Vector2 from)
    {
        if (RogueFoeBody.Hunts(enemy)) return int.MaxValue;
        if (Level < 2 || !Counts(enemy) || Prey(from) is not { } prey || !prey) return 0;
        var way = (Vector2)prey.transform.position - from;
        return Mathf.Abs(way.x) + Mathf.Abs(way.y) <= Sight + 0.5f ? Sight + 2 : 0;
    }

    public static MovementController Prey(Vector2 from)
    {
        MovementController best = null;
        float gap = float.MaxValue;
        foreach (var player in FrameObjectCache<MovementController>.Active())
        {
            if (!player || !player.CompareTag("Player") || player.isDead || AdventureSession.IsBoss(player.PlayerId)) continue;
            float far = ((Vector2)player.transform.position - from).sqrMagnitude;
            if (far >= gap) continue;
            gap = far;
            best = player;
        }
        return best;
    }
}
