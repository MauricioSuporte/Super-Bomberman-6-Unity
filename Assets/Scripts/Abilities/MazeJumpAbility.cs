using UnityEngine;
using UnityEngine.SceneManagement;

// Granted by the arena, independent of the saved item loadout.
// Reads L after network input, before the mount abilities check InputLocked.
[DefaultExecutionOrder(-10)]
[DisallowMultipleComponent]
public sealed class MazeJumpAbility : MonoBehaviour
{
    internal static bool InArena
    {
        get
        {
            string scene = SceneManager.GetActiveScene().name;
            return scene == "BattleMode_16" || CustomArena.Active(scene) && CustomArena.Stage.Has(CustomStage.Rule.WallJump);
        }
    }
    internal static bool InBounds(Vector2 p) => p.x >= -7 && p.x <= 5 && p.y >= -6 && p.y <= 4;
    // The wall frame around the floor: the last place a hop touches before it wraps.
    internal static bool InFrame(Vector2 p) => p.x >= -8 && p.x <= 6 && p.y >= -7 && p.y <= 5;
    internal static Vector2 OppositeFrame(Vector2 p, Vector2 direction) =>
        direction.x > 0 ? new Vector2(-8, p.y) : direction.x < 0 ? new Vector2(6, p.y) :
        direction.y > 0 ? new Vector2(p.x, -7) : new Vector2(p.x, 5);

    MovementController movement;
    PlayerPushedOutOfInvalidTile bounce;
    float nextComAttempt;
    bool jumpHeld;
    float queuedUntil;
    Vector2 queuedDirection;

    internal static bool ReadJumpPress(ref bool previous, bool held, bool down)
    {
        bool pressed = down || (held && !previous);
        previous = held;
        return pressed;
    }

    void Awake()
    {
        movement = GetComponent<MovementController>();
        bounce = GetComponent<PlayerPushedOutOfInvalidTile>();
    }

    bool FacingStone(Vector2 direction) =>
        IsStone((Vector2)Vector2Int.RoundToInt(transform.position) + direction * movement.tileSize);

    internal static bool IsStone(Vector2 point)
    {
        var game = GameManager.Instance;
        return game && game.indestructibleTilemap && InBounds(point) &&
            game.indestructibleTilemap.HasTile(game.indestructibleTilemap.WorldToCell(point));
    }

    internal bool TryComJump(Vector2 direction)
    {
        if ((movement.IsMounted && !FacingStone(direction)) || !bounce || !bounce.TryMazeJump(direction, true)) return false;
        nextComAttempt = Time.time + 2.5f;
        return true;
    }

    void Update()
    {
        if (!movement || !movement.isActiveAndEnabled || movement.isDead ||
            GamePauseController.IsPaused || !bounce)
        {
            queuedUntil = 0;
            return;
        }

        Vector2 direction = movement.FacingDirection;
        if (TryGetComponent<BattleModeComController>(out var com) && com.isActiveAndEnabled)
        {
            if (movement.InputLocked || Time.time < nextComAttempt) return;
            nextComAttempt = Time.time + 2.5f;
            if (TryGetComponent<BattleModeComStage16MazeJumpAbility>(out var planner)) planner.TryRoam(com, direction);
            return;
        }

        var input = PlayerInputManager.Instance;
        int id = movement.PlayerId;
        if (!input) return;
        // A synthetic press may arrive after Update, before the next frame's edge snapshot.
        bool pressed = ReadJumpPress(ref jumpHeld, input.Get(id, PlayerAction.ActionL),
            input.GetDown(id, PlayerAction.ActionL));
        if (!pressed && queuedUntil <= Time.time) return;
        if (pressed)
        {
            if (input.Get(id, PlayerAction.MoveUp)) direction = Vector2.up;
            else if (input.Get(id, PlayerAction.MoveDown)) direction = Vector2.down;
            else if (input.Get(id, PlayerAction.MoveLeft)) direction = Vector2.left;
            else if (input.Get(id, PlayerAction.MoveRight)) direction = Vector2.right;
            queuedDirection = direction;
            queuedUntil = Time.time + 0.15f;
        }
        if (movement.InputLocked)
        {
            if (!bounce.MazeJumpActive) queuedUntil = 0;
            return;
        }
        if (bounce.MazeJumpResting) return; // A press right before the end of the rest still counts.
        queuedUntil = 0;
        bounce.TryMazeJump(queuedDirection, false);
    }
}
