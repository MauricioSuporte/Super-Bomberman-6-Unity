using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
public sealed class BirdRobotRocket : MonoBehaviour
{
    private Rigidbody2D body;
    private Vector2 direction;
    private GameObject owner;
    private GameObject impactTemplate;
    private float tileSize;
    private float elapsed;
    private bool impacted;
    private bool singleImpact;
    private float impactRemaining;

    public void Init(Vector2 travelDirection, GameObject shotOwner, AnimatedSpriteRenderer explosion, float gridSize, bool useSingleImpact = false, SpriteRenderer visualSource = null)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        foreach (var renderer in GetComponentsInChildren<SpriteRenderer>(true))
            Assets.Scripts.Netcode.BombermanNetworkManager.CoopTrackProjectile(renderer, nameof(BirdRobotRocket));
        var health = shotOwner != null ? shotOwner.GetComponent<CharacterHealth>() : null;
        if (TryGetComponent<SpriteRenderer>(out var projectileSprite))
        {
            projectileSprite.color = health != null && visualSource != null ? health.GetOriginalRendererColor(visualSource) : Color.white;
            projectileSprite.enabled = true; projectileSprite.forceRenderingOff = false;
        }
        singleImpact = useSingleImpact;
        direction = travelDirection;
        owner = shotOwner;
        tileSize = gridSize;
        // Keep a detached template so rockets still explode after their owner dies.
        impactTemplate = Instantiate(explosion.gameObject);
        impactTemplate.SetActive(false);
        if (impactTemplate.TryGetComponent<SpriteRenderer>(out var impactSprite))
            impactSprite.color = health != null ? health.GetOriginalRendererColor(explosion.GetComponent<SpriteRenderer>()) : Color.white;
        if (singleImpact)
            foreach (var renderer in impactTemplate.GetComponentsInChildren<SpriteRenderer>(true))
                Assets.Scripts.Netcode.BombermanNetworkManager.CoopTrackProjectile(renderer, nameof(BirdRobotRocketImpact));
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.gravityScale = 0f;
        body.freezeRotation = true;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        GetComponent<CircleCollider2D>().isTrigger = true;
        GetComponent<CircleCollider2D>().radius = 0.15f;
    }

    private void FixedUpdate()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (GamePauseController.IsPaused)
            return;
        if (impacted)
        {
            impactRemaining -= Time.fixedDeltaTime;
            if (impactRemaining <= 0f) Destroy(gameObject);
            return;
        }
        elapsed += Time.fixedDeltaTime;
        if (elapsed >= 5f)
        {
            Destroy(gameObject);
            return;
        }
        body.MovePosition(body.position + direction * 5f * Time.fixedDeltaTime);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (impacted || other == null || (owner != null && other.transform.IsChildOf(owner.transform)))
            return;
        Bomb bomb = other.GetComponentInParent<Bomb>();
        PlayerIdentity player = other.GetComponentInParent<PlayerIdentity>();
        bool stage = other.gameObject.layer == LayerMask.NameToLayer("Stage");
        if (bomb == null && player == null && !stage)
            return;
        impacted = true;
        GetComponent<CircleCollider2D>().enabled = false;
        body.linearVelocity = Vector2.zero;
        Vector2 contact = other.ClosestPoint(body.position) + direction * 0.2f;
        Tilemap map = other.GetComponentInParent<Tilemap>();
        Vector2 center = map != null ? (Vector2)map.GetCellCenterWorld(map.WorldToCell(contact))
            : new Vector2(Mathf.Round(contact.x / tileSize) * tileSize, Mathf.Round(contact.y / tileSize) * tileSize);
        if (bomb != null)
        {
            center = bomb.transform.position;
            if (bomb.Owner != null)
                bomb.Owner.ExplodeBomb(bomb.gameObject);
            else
                Destroy(bomb.gameObject);
        }
        else if (player != null)
        {
            ApplyPlayerHit(player);
        }
        else if (stage)
        {
            foreach (PlayerIdentity activePlayer in PlayerIdentity.ActivePlayers)
            {
                if (activePlayer != null && activePlayer.TryGetComponent<BombController>(out var controller))
                {
                    controller.TriggerDestructibleTileEffectWithoutExplosion(center);
                    break;
                }
            }
        }
        SpawnImpact(center);
        if (!singleImpact) Destroy(gameObject);
    }

    private static void ApplyPlayerHit(PlayerIdentity player)
    {
        CharacterHealth health = player.GetComponent<CharacterHealth>();
        if (health != null && (health.life <= 0 || health.IsInvulnerable || health.HasExternalInvulnerability))
            return;

        if (player.TryGetComponent<PlayerMountCompanion>(out var companion))
        {
            if (companion.HandleDamageWhileMounting(1))
                return;

            if (companion.HasMountedLouie())
            {
                companion.OnMountedLouieHit(1, fromExplosion: false);
                return;
            }
        }

        if (health != null)
            health.TakeDamage(1);
    }

    private void SpawnImpact(Vector2 center)
    {
        if (impactTemplate == null)
        {
            Destroy(gameObject);
            return;
        }
        if (singleImpact)
        {
            GetComponent<AnimatedSpriteRenderer>().enabled = false;
            impactTemplate.transform.SetParent(transform);
            impactTemplate.transform.position = center;
            impactTemplate.SetActive(true);
            AnimatedSpriteRenderer animation = impactTemplate.GetComponent<AnimatedSpriteRenderer>();
            animation.loop = false;
            animation.idle = false;
            animation.enabled = true;
            animation.RestartAnimation();
            int frames = Mathf.Max(1, animation.animationSprite.Length);
            impactRemaining = animation.useSequenceDuration ? animation.sequenceDuration : frames * animation.animationTime;
            if (animation.frameDurations != null && animation.frameDurations.Length == frames)
            {
                impactRemaining = 0f;
                foreach (float duration in animation.frameDurations) impactRemaining += Mathf.Max(0.0001f, duration);
            }
            return;
        }
        GameObject effect = new("RocketImpact");
        effect.transform.position = center;
        effect.AddComponent<BirdRobotRocketImpact>().Init(impactTemplate, tileSize);
        impactTemplate = null;
    }

    private void OnDestroy()
    {
        if (impactTemplate != null) Destroy(impactTemplate);
    }
}
