using UnityEngine;

/// <summary>
/// A junction-turning Hogera that releases four Mini Hogerás after the core
/// destruction has played.
/// </summary>
public class HogeraMovementController : JunctionTurningEnemyMovementController
{
    private static readonly Vector2[] MiniHogeraSpawnDirections =
    {
        Vector2.up,
        Vector2.right,
        Vector2.down,
        Vector2.left
    };

    [Header("Mini Hogera Spawn")]
    [SerializeField] private GameObject miniHogeraPrefab;
    [SerializeField, Min(1)] private int miniHogeraCount = 4;

    private Vector2 deathTile;
    private bool hasDeathTile;
    private bool spawnedMiniHogeras;

    /// <summary>
    /// Allows a derived large enemy to change its split count without
    /// duplicating Hogera's death and enemy-count bookkeeping.
    /// </summary>
    protected virtual int MiniHogeraCount => miniHogeraCount;

    private int SpawnCount => Mathf.Max(1, MiniHogeraCount);

    public override bool SplitsOnDeath => miniHogeraPrefab != null;
    public override GameObject Pieces => miniHogeraPrefab;

    protected override float GetDeathAnimationDuration() => SplitsOnDeath ? SplitDeathSeconds : base.GetDeathAnimationDuration();

    protected override void Die()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (isDead)
            return;

        deathTile = rb != null ? rb.position : (Vector2)transform.position;
        deathTile.x = Mathf.Round(deathTile.x / tileSize) * tileSize;
        deathTile.y = Mathf.Round(deathTile.y / tileSize) * tileSize;
        hasDeathTile = true;

        // Counted before this one is gone, so the stage does not end between the two.
        GameManager gameManager = FrameObjectCache<GameManager>.Any();
        if (SplitsOnDeath && gameManager != null)
            gameManager.NotifyEnemySpawned(SpawnCount);

        base.Die();
    }

    protected override void OnDeathAnimationEnded()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        SpawnMiniHogeras();
        base.OnDeathAnimationEnded();
    }

    private void SpawnMiniHogeras()
    {
        if (spawnedMiniHogeras || miniHogeraPrefab == null)
            return;

        spawnedMiniHogeras = true;
        Vector3 spawnPosition = hasDeathTile
            ? new Vector3(deathTile.x, deathTile.y, transform.position.z)
            : transform.position;

        for (int i = 0; i < SpawnCount; i++)
        {
            GameObject miniHogera = Instantiate(miniHogeraPrefab, spawnPosition, Quaternion.identity);
            if (miniHogera.TryGetComponent(out CharacterHealth miniHealth))
                miniHealth.StartTemporaryInvulnerability(SplitSafeSeconds);

            if (miniHogera.TryGetComponent(out MiniHogeraMovementController movement))
                movement.SetSpawnDirection(MiniHogeraSpawnDirections[i % MiniHogeraSpawnDirections.Length]);
        }
    }
}
