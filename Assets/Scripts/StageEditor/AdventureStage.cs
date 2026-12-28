using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;

// The people of an adventure stage: its enemies, the big bosses and the way out.
// It only exists where the game is decided. The other peers see the result.
public sealed class AdventureStage : MonoBehaviour
{
    // Half of the arena, from its center to where the middle of a big boss may go.
    static readonly Vector2 reach = new(6.5f, 5.5f);

    GameManager game;
    CustomLayout map;
    bool exitShown, giantDown;

    static Vector3 Center => BattleArenaLayout.CellCenter(CustomStage.Width / 2, CustomStage.Height / 2);

    internal static void Create(GameManager game, CustomLayout map)
    {
        if (!NetSync.ShouldSimulateLocally) return;
        var stage = game.gameObject.AddComponent<AdventureStage>();
        stage.game = game;
        stage.map = map;
        // Under the stage, like the enemies that are placed by hand.
        var parent = game.groundTilemap.transform.parent.parent;
        if (RogueRun.Active) RogueDirector.Create(game, map, parent);
        if (EndlessRun.Active) EndlessDirector.Create(game, map, parent);
        // A run that goes on has its own enemies.
        if (RogueRun.Active && RogueDirector.Instance.BringBack() || EndlessRun.Active && EndlessDirector.Instance.BringBack()) return;
        foreach (int cell in map.EnemyCells)
        {
            var kind = StageFoe.Load(map.Stage.Foe(cell));
            if (!kind || !kind.prefab) continue;
            var enemy = Spawn(kind.prefab, BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width), parent);
            if (EndlessRun.Active && EndlessRun.ExtraLife > 0 && enemy.TryGetComponent<CharacterHealth>(out var health)) health.life += EndlessRun.ExtraLife;
        }
    }

    public static GameObject Spawn(GameObject prefab, Vector3 place, Transform parent)
    {
        var enemy = Instantiate(prefab, place, Quaternion.identity, parent);
        enemy.name = prefab.name;
        // The core on their backs is the goal of World 3. Here the goal is the portal.
        foreach (var core in enemy.GetComponentsInChildren<AttachedCoreMechanismsController>(true)) DestroyImmediate(core.gameObject);
        return enemy;
    }

    void Start()
    {
        game.OnAllEnemiesDefeated += ShowExit;
        if (AdventureSession.HasGiantBoss) StartCoroutine(BringGiant());
    }

    void OnDestroy()
    {
        if (game) game.OnAllEnemiesDefeated -= ShowExit;
    }

    // Counts the ones that EnemyMovementController does not.
    internal static int ExtraEnemies => AdventureSession.HasBomberBoss || AdventureSession.HasGiantBoss ? 1 : 0;

    // Called by the big bosses when their last explosion fades. The portal takes it from there.
    public static bool GiantFell()
    {
        if (!AdventureSession.Active) return false;
        if (FindAnyObjectByType<AdventureStage>() is not { } stage || stage.giantDown) return true;
        stage.giantDown = true;
        stage.game.NotifyEnemyDied();
        return true;
    }

    // A stage with blocks hides its portal under one of them. The others open it in the end.
    void ShowExit()
    {
        if (QuickRooms.Active || exitShown || game.PortalIsHidden || FindAnyObjectByType<EndStagePortal>()) return;
        exitShown = true;
        StartCoroutine(OpenExit());
    }

    IEnumerator OpenExit()
    {
        // Some enemies split when they fall. Their halves arrive a moment later and count too.
        do yield return new WaitForSeconds(1f);
        while (!game.AreAllEnemiesCleared());
        PlaceExit();
    }

    internal void PlaceExit() => game.PlacePortal(ExitCell());

    Vector3Int ExitCell()
    {
        int target = map.Stage.portal;
        var goal = target >= 0 ? new Vector2Int(target % CustomStage.Width, target / CustomStage.Width) : new Vector2Int(CustomStage.Width / 2, CustomStage.Height / 2);
        var best = goal;
        float bestScore = float.MaxValue;
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
        {
            if (map.IsWall(x, y) || map.HasFootprint(x, y)) continue;
            var cell = BattleArenaLayout.Origin + new Vector3Int(x, -y, 0);
            if (game.indestructibleTilemap.HasTile(cell) || game.destructibleTilemap.HasTile(cell)) continue;
            if (!map.Reaches(x, y)) continue;
            float score = (goal - new Vector2Int(x, y)).sqrMagnitude;
            // Nobody should stand on it when it opens. The way out is a choice.
            foreach (var player in FrameObjectCache<MovementController>.Active())
                if (player && player.CompareTag("Player") && !player.isDead &&
                    ((Vector2)(player.transform.position - BattleArenaLayout.CellCenter(x, y))).sqrMagnitude < 1.2f) score += 500f;
            if (score >= bestScore) continue;
            bestScore = score;
            best = new Vector2Int(x, y);
        }
        return BattleArenaLayout.Origin + new Vector3Int(best.x, -best.y, 0);
    }

    IEnumerator BringGiant()
    {
        var kind = (StageBoss.Kind)map.Stage.boss;
        var prefab = StageFoe.Load("Boss " + kind)?.prefab;
        if (!prefab) { Debug.LogError("Missing boss " + kind); GiantFell(); yield break; }
        while (!BombermanNetworkManager.OnlineCoopPlayersReady) yield return null;
        yield return null;
        while (StageIntroTransition.Instance && StageIntroTransition.Instance.IntroRunning) yield return null;

        int cell = map.Stage.spawns[CustomStage.BossStart];
        var place = BattleArenaLayout.CellCenter(cell % CustomStage.Width, cell / CustomStage.Width);
        var min = (Vector2)Center - reach;
        var max = (Vector2)Center + reach;
        // The prefabs are saved asleep. They wake up with the measures of this arena.
        var giant = Instantiate(prefab, place, Quaternion.identity, game.groundTilemap.transform.parent.parent);
        giant.name = prefab.name;
        if (giant.TryGetComponent<ClownMaskBoss>(out var clown))
        {
            clown.UseStage(place, Center, min, max);
            giant.SetActive(true);
            yield break;
        }
        if (giant.TryGetComponent<SunMaskBoss>(out var sun))
        {
            sun.UseStage(Center, min, max);
            sun.enabled = false;
            sun.movement.enabled = false;
            var shapes = giant.GetComponentsInChildren<Collider2D>();
            foreach (var shape in shapes) shape.enabled = false;
            giant.SetActive(true);
            yield return Descend(giant, place, 2f);
            foreach (var shape in shapes) shape.enabled = true;
            sun.enabled = true;
            yield break;
        }
        if (giant.TryGetComponent<FreezerVenusBoss>(out var venus))
        {
            giant.SetActive(true);
            yield return Descend(giant, place + Vector3.up * 1.75f, 1.6f, venus);
            for (int i = 0; i < venus.openingFrames.Length; i++)
            {
                venus.SetFrame(venus.openingFrames, i);
                yield return FreezerVenusBoss.WaitUnpaused(0.2f);
            }
            venus.BeginCombat();
        }
    }

    static IEnumerator Descend(GameObject giant, Vector3 place, float seconds, FreezerVenusBoss venus = null)
    {
        var from = place;
        from.y = Center.y + reach.y + 6f;
        var body = giant.GetComponent<Rigidbody2D>();
        for (float elapsed = 0f; elapsed < seconds;)
        {
            var next = FreezerVenusArena.Snap(Vector3.Lerp(from, place, elapsed / seconds));
            giant.transform.position = next;
            if (body) body.position = next;
            if (venus) venus.SetFrame(venus.closedFrames, (int)(elapsed * 4f) % Mathf.Max(1, venus.closedFrames.Length));
            yield return null;
            if (!GamePauseController.IsPaused) elapsed += Time.deltaTime;
        }
        giant.transform.position = place;
        if (body) body.position = place;
    }
}
