using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace StageAssets
{
    // Openings in the border of a room. Whoever walks out of one comes back in through the one on the
    // other side, and so do fire and bombs. Stage 3-2 has one, and the stages of the editor have any number.
    [DisallowMultipleComponent]
    public sealed class StageEdgePassages : MonoBehaviour
    {
        sealed class Passage
        {
            public bool across;            // Left and right instead of up and down.
            public float line, low, high;  // The row or column, and the two cells in the border.
            public float width;
            public Border border;          // Null for openings that never close.
        }

        // What stood in the border before it opened.
        internal sealed class Border
        {
            public Tilemap walls;
            public readonly Vector3Int[] ends = new Vector3Int[2]; // The first cells inside, low and high.
            public readonly List<(Vector3Int cell, TileBase tile, Matrix4x4 turn)> tiles = new();
        }

        static StageEdgePassages active;

        readonly List<Passage> passages = new();
        readonly List<EnemyMovementController> enemies = new();
        BattleSuddenDeathController ending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => active = null;

        internal void Open(bool across, float line, float low, float high, float width = 1f, Border border = null)
        {
            if (active != this)
            {
                active = this;
                enemies.AddRange(FindObjectsByType<EnemyMovementController>(FindObjectsInactive.Include));
            }
            passages.Add(new Passage { across = across, line = line, low = low, high = high, width = width, border = border });
        }

        void Start() => ending = FindAnyObjectByType<BattleSuddenDeathController>();

        void OnDestroy()
        {
            if (active == this) active = null;
        }

        internal static void TrackSpawn(EnemyMovementController enemy)
        {
            if (active && !active.enemies.Contains(enemy)) active.enemies.Add(enemy);
        }

        // The cell after one in the border, for fire and for kicked or thrown bombs.
        public static bool TryStep(Vector2 from, Vector2 direction, out Vector2 next)
        {
            next = default;
            if (!active) return false;
            foreach (var item in active.passages)
            {
                float side = item.across ? from.y : from.x, along = item.across ? from.x : from.y;
                float ahead = item.across ? direction.x : direction.y, aside = item.across ? direction.y : direction.x;
                if (Mathf.Abs(side - item.line) > 0.01f || Mathf.Abs(aside) > 0.01f || Mathf.Abs(ahead) <= 0.01f) continue;
                if (Mathf.Abs(along - (ahead > 0f ? item.high : item.low)) > 0.01f) continue;
                float other = ahead > 0f ? item.low : item.high;
                next = item.across ? new Vector2(other, item.line) : new Vector2(item.line, other);
                return true;
            }
            return false;
        }

        // A place on the way between two that lie on both sides of a passage. False for every other pair.
        public static bool TryBlend(Vector3 from, Vector3 to, float t, out Vector3 place)
        {
            place = to;
            if (!active) return false;
            foreach (var item in active.passages)
            {
                float a = item.across ? from.x : from.y, b = item.across ? to.x : to.y, span = item.high - item.low + 1f;
                float aside = Mathf.Max(Mathf.Abs((item.across ? from.y : from.x) - item.line), Mathf.Abs((item.across ? to.y : to.x) - item.line));
                if (aside > item.width * 0.5f || Mathf.Abs(b - a) < span * 0.75f) continue;
                float along = Mathf.Lerp(a, b < a ? b + span : b - span, Mathf.Clamp01(t));
                if (along > item.high + 0.5f) along -= span;
                else if (along < item.low - 0.5f) along += span;
                if (item.across) place.x = along; else place.y = along;
                return true;
            }
            return false;
        }

        // The cells in the border and the ones behind them. Nobody plans a way or a stop there.
        public static bool IsOutside(Vector2Int tile)
        {
            if (!active) return false;
            foreach (var item in active.passages)
            {
                float side = item.across ? tile.y : tile.x, along = item.across ? tile.x : tile.y;
                if (Mathf.Abs(side - item.line) < 0.5f && (along < item.low + 0.5f || along > item.high - 0.5f)) return true;
            }
            return false;
        }

        // How a straight line goes on after a cell.
        public static Vector2Int Next(Vector2Int tile, Vector2Int direction) =>
            TryStep(tile, direction, out var next) ? Vector2Int.RoundToInt(next) : tile + direction;

        // Does the row or the column of these two cells go around?
        public static bool Joins(Vector2Int a, Vector2Int b)
        {
            if (!active || a == b) return false;
            foreach (var item in active.passages)
                if (item.across ? a.y == b.y && Mathf.Abs(a.y - item.line) < 0.5f : a.x == b.x && Mathf.Abs(a.x - item.line) < 0.5f) return true;
            return false;
        }

        void LateUpdate()
        {
            CloseBuried();
            foreach (var player in World3RoomProgressionController.GetPlayers())
                if (player && !player.isDead && player.CompareTag("Player") &&
                    (player.Rigidbody ? player.Rigidbody : player.GetComponent<Rigidbody2D>()) is { } body && body)
                    Carry(body);
            enemies.RemoveAll(static enemy => !enemy);
            foreach (var enemy in enemies)
                if (enemy.isActiveAndEnabled && enemy.TryGetComponent(out Rigidbody2D body) && Carry(body))
                    enemy.RefreshPathAfterExternalTeleport();
        }

        // Keeps the place inside of the opening and what the step went too far.
        bool Carry(Rigidbody2D body)
        {
            var position = body.position;
            foreach (var item in passages)
            {
                if (Mathf.Abs((item.across ? position.y : position.x) - item.line) > item.width * 0.5f) continue;
                float along = item.across ? position.x : position.y, span = item.high - item.low + 1f;
                if (along > item.high + 0.5f) along -= span;
                else if (along < item.low - 0.5f) along += span;
                else continue;
                // Assigning the position of the body keeps collider and picture together.
                body.position = item.across ? new Vector2(along, position.y) : new Vector2(position.x, along);
                return true;
            }
            return false;
        }

        // The blocks that fall in the end never reach the border. It closes with the first one in front of it.
        void CloseBuried()
        {
            if (!ending) return;
            for (int i = passages.Count - 1; i >= 0; i--)
                if (passages[i].border is { } border &&
                    (ending.IsActiveSuddenDeathCell(border.ends[0]) || ending.IsActiveSuddenDeathCell(border.ends[1]))) Close(i);
        }

        void Close(int index)
        {
            var item = passages[index];
            passages.RemoveAt(index);
            foreach (var (cell, tile, turn) in item.border.tiles)
            {
                item.border.walls.SetTile(cell, tile);
                if (turn == Matrix4x4.identity) continue;
                item.border.walls.SetTileFlags(cell, TileFlags.None);
                item.border.walls.SetTransformMatrix(cell, turn);
            }
            if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
            void Inside(Rigidbody2D body)
            {
                var position = body.position;
                if (Mathf.Abs((item.across ? position.y : position.x) - item.line) > item.width * 0.5f) return;
                float along = item.across ? position.x : position.y;
                if (along < item.low + 0.5f) along = item.low + 1f;
                else if (along > item.high - 0.5f) along = item.high - 1f;
                else return;
                body.position = item.across ? new Vector2(along, item.line) : new Vector2(item.line, along);
            }
            foreach (var player in World3RoomProgressionController.GetPlayers())
                if (player && !player.isDead && player.Rigidbody) Inside(player.Rigidbody);
            foreach (var enemy in enemies)
                if (enemy && enemy.TryGetComponent(out Rigidbody2D body)) Inside(body);
        }
    }
}
