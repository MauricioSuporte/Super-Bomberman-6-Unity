using UnityEngine;
using UnityEngine.SceneManagement;

// Granted by the arena, independent of the saved item loadout.
// Claim Y after network input, before the mount abilities check InputLocked.
[DefaultExecutionOrder(-10)]
[DisallowMultipleComponent]
public sealed class MazeJumpAbility : MonoBehaviour
{
    internal static bool InArena => SceneManager.GetActiveScene().name == "BattleMode_16";
    internal static bool InBounds(Vector2 p) => p.x >= -7 && p.x <= 5 && p.y >= -6 && p.y <= 4;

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

    bool FacingStone(Vector2 direction)
    {
        var game = GameManager.Instance;
        if (!game || !game.indestructibleTilemap) return false;
        Vector2 next = (Vector2)Vector2Int.RoundToInt(transform.position) + direction * movement.tileSize;
        return InBounds(next) && game.indestructibleTilemap.HasTile(game.indestructibleTilemap.WorldToCell(next));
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
            if (movement.IsMounted && !FacingStone(direction)) return;
            for (int i = 0; i < (movement.IsMounted ? 1 : 4); i++)
            {
                if (bounce.TryMazeJump(direction, true)) return;
                direction = new Vector2(direction.y, -direction.x);
            }
            return;
        }

        var input = PlayerInputManager.Instance;
        int id = movement.PlayerId;
        // ActionC is the west face button (SNES Y).
        if (!input) return;
        // A synthetic press may arrive after Update, before the next frame's edge snapshot.
        bool pressed = ReadJumpPress(ref jumpHeld, input.Get(id, PlayerAction.ActionC),
            input.GetDown(id, PlayerAction.ActionC));
        if (!pressed && queuedUntil <= Time.time) return;
        if (movement.IsMounted)
        {
            queuedUntil = 0;
            if (pressed && !movement.InputLocked && FacingStone(direction)) bounce.TryMazeJump(direction, false);
            return;
        }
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
        queuedUntil = 0;
        bounce.TryMazeJump(queuedDirection, false);
    }
}
