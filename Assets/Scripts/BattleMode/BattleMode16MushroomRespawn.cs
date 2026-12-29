using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.Tilemaps;

[DisallowMultipleComponent, RequireComponent(typeof(GameManager))]
public sealed class BattleMode16MushroomRespawn : MonoBehaviour
{
    [SerializeField] Vector2 respawnSeconds = new(7f, 13f);
    readonly System.Random respawnRandom = new();
    [SerializeField] TileBase mushroom;
    bool custom;

    internal const byte Preview = 6, Cancel = 7, Restore = 8;
    const float RetrySeconds = 0.25f;
    const float AnimationSeconds = 0.5f;

    readonly HashSet<Vector3Int> pending = new();
    readonly Dictionary<Vector3Int, SpriteRenderer> previews = new();
    readonly Collider2D[] hits = new Collider2D[1];
    ContactFilter2D filter;
    GameManager game;
    Sprite[] frames;
    SpriteRenderer template;

    void OnEnable()
    {
        game = GetComponent<GameManager>();
        custom = CustomArena.Active(gameObject.scene.name);
        filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(LayerMask.GetMask("Player", "Louie", "Bomb", "Explosion", "Item", "Enemy", "Projectile"));
        if (game.destructiblePrefab)
        {
            template = game.destructiblePrefab.GetComponent<SpriteRenderer>();
            frames = game.destructiblePrefab.GetComponent<AnimatedSpriteRenderer>()?.animationSprite;
        }
        game.DestructibleDestroyed += OnDestroyed;
    }

    void OnDisable()
    {
        if (game) game.DestructibleDestroyed -= OnDestroyed;
        StopAllCoroutines();
        pending.Clear();
        foreach (var renderer in previews.Values)
            if (renderer) Destroy(renderer.gameObject);
        previews.Clear();
    }

    // Custom stages grow back whatever block stood there.
    TileBase BlockAt(Vector3Int cell) => custom ? CustomArena.BlockAt(cell) : mushroom;

    void OnDestroyed(Vector3Int cell)
    {
        if (!NetSync.ShouldSimulateLocally || !BlockAt(cell) || !pending.Add(cell)) return;
        StartCoroutine(Regrow(cell));
    }

    bool CanRestore(Vector3Int cell) =>
        game.groundTilemap.HasTile(cell) && !game.indestructibleTilemap.HasTile(cell) &&
        !game.destructibleTilemap.HasTile(cell);

    bool Occupied(Vector3Int cell)
    {
        if (game.IsItemSpawnCellReserved(cell)) return true;
        var map = game.destructibleTilemap;
        if (Physics2D.OverlapBox(map.GetCellCenterWorld(cell), Vector2.one * 0.96f, 0f, filter, hits) > 0)
            return true;

        // Bouncing players temporarily disable their colliders.
        foreach (var player in ComSceneObjects<PlayerIdentity>.Get())
            if (player && player.gameObject.activeInHierarchy && map.WorldToCell(player.transform.position) == cell &&
                player.TryGetComponent<MovementController>(out var movement) && !movement.isDead)
                return true;
        return false;
    }

    internal static float NextDelay(Vector2 range, System.Random random)
    {
        float min = Mathf.Max(0.01f, Mathf.Min(range.x, range.y));
        float max = Mathf.Max(min, Mathf.Max(range.x, range.y));
        return Mathf.Lerp(min, max, (float)random.NextDouble());
    }

    IEnumerator Regrow(Vector3Int cell)
    {
        yield return new WaitForSeconds(NextDelay(respawnSeconds, respawnRandom));
        var retry = new WaitForSeconds(RetrySeconds);
        while (CanRestore(cell))
        {
            if (!Occupied(cell))
            {
                Publish(Preview, cell);
                float finish = Time.time + AnimationSeconds;
                do
                {
                    yield return null;
                    if (!CanRestore(cell) || Occupied(cell)) break;
                    if (Time.time < finish) continue;
                    pending.Remove(cell);
                    Publish(Restore, cell);
                    yield break;
                } while (true);
                Publish(Cancel, cell);
            }
            yield return retry;
        }
        pending.Remove(cell);
    }

    void Publish(byte phase, Vector3Int cell)
    {
        ApplyPhase(phase, cell);
        BombermanNetworkManager.SendBattleFeedback(phase, cell: cell);
    }

    internal void ApplyPhase(byte phase, Vector3Int cell)
    {
        if (previews.Remove(cell, out var old) && old) Destroy(old.gameObject);
        if (phase == Restore)
        {
            // Restore only collision and artwork. Never reroll a destroyed block's reward.
            if (CanRestore(cell)) game.destructibleTilemap.SetTile(cell, BlockAt(cell));
        }
        else if (phase == Preview && (!Application.isBatchMode || BombermanNetworkManager.IsCoopStage) && frames is { Length: > 0 })
        {
            var visual = new GameObject("Mushroom regrowth", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            visual.transform.SetParent(game.destructibleTilemap.transform, false);
            visual.transform.position = game.destructibleTilemap.GetCellCenterWorld(cell);
            visual.sortingLayerID = template.sortingLayerID;
            visual.sortingOrder = template.sortingOrder;
            previews[cell] = visual;
            var sprites = frames;
            if (custom && game.GetDestructiblePrefab(BlockAt(cell)) is { } prefab &&
                prefab.TryGetComponent<AnimatedSpriteRenderer>(out var broken) && broken.animationSprite is { Length: > 0 })
                sprites = broken.animationSprite;
            StartCoroutine(Animate(visual, sprites));
        }
    }

    internal static int ReverseFrame(float elapsed, int count) =>
        Mathf.Clamp(count - 1 - Mathf.FloorToInt(elapsed * count / AnimationSeconds), 0, count - 1);

    IEnumerator Animate(SpriteRenderer visual, Sprite[] frames)
    {
        float start = Time.time;
        while (visual && Time.time - start < AnimationSeconds)
        {
            visual.sprite = frames[ReverseFrame(Time.time - start, frames.Length)];
            yield return null;
        }
        // Clients wait for the authoritative restore or cancellation before changing collision.
    }
}
