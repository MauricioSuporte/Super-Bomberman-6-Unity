using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(Collider2D))]
public sealed class TankShot : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float speed = 8f;
    [SerializeField] private LayerMask hitMask;

    [Header("Visual")]
    [Tooltip("Tank shots must render above the ground and destructible tilemaps (orders 0 and 1).")]
    [SerializeField] private string visualSortingLayerName = "Default";
    [SerializeField] private int visualSortingOrder = 3;

    [Header("Impact -> Explosion (BombController logic)")]
    [SerializeField, Min(0)] private int explosionRadius = 1;
    [SerializeField] private bool pierceExplosion = false;
    [SerializeField] private bool chainBombOnHit = true;

    void OnEnable() => ComSceneObjects<TankShot>.Register(this);
    void OnDisable() => ComSceneObjects<TankShot>.Unregister(this);

    private Rigidbody2D _rb;
    private Collider2D _col;
    private Vector2 _dir;
    private GameObject _owner;

    private AnimatedSpriteRenderer _anim;
    private SpriteRenderer[] _spriteRenderers;
    private ContactFilter2D _filter;
    private readonly RaycastHit2D[] _castHits = new RaycastHit2D[8];

    private BombController _cachedBombController;
    private AudioSource _cachedSfxSource;

    private bool _impactHandled;

    public Vector2 Direction => _dir;
    public float Speed => speed;
    public GameObject Owner => _owner;
    public bool ImpactHandled => _impactHandled;
    public int HitMask => hitMask.value;
    public int ShotId => GetEntityId().GetHashCode();

    // A read-only sweep for presentation. It never invokes impact/explosion code.
    public static Vector2 PreviewNetworkTravel(Vector2 start, Vector2 target, Vector2 size, int mask, GameObject owner, RaycastHit2D[] hits)
    {
        Vector2 delta = target - start;
        if (delta.sqrMagnitude < 0.000001f) return target;
        float distance = delta.magnitude;
        var filter = new ContactFilter2D { useLayerMask = true, layerMask = mask, useTriggers = true };
        int count = Physics2D.BoxCast(start, size, 0, delta / distance, filter, hits, distance);
        for (int i = 0; i < count; i++)
        {
            var collider = hits[i].collider;
            if (collider == null || (owner != null && collider.transform.IsChildOf(owner.transform))) continue;
            distance = Mathf.Min(distance, Mathf.Max(0, hits[i].distance - 0.001f));
        }
        return start + delta.normalized * distance;
    }

    public void Init(Vector2 dir, float projectileSpeed, LayerMask mask, GameObject owner)
    {
        _dir = dir == Vector2.zero ? Vector2.down : dir.normalized;
        speed = Mathf.Max(0.1f, projectileSpeed);
        hitMask = mask;
        _owner = owner;

        ApplyProjectileVisualSorting();

        _filter = new ContactFilter2D { useLayerMask = true, useTriggers = true };
        _filter.SetLayerMask(hitMask);

        CacheBombControllerAndSfxSource();

        if (_anim != null)
        {
            _anim.enabled = true;
            _anim.idle = false;
            _anim.loop = true;
            _anim.CurrentFrame = 0;
            _anim.RefreshFrame();

            if (_anim.TryGetComponent<SpriteRenderer>(out var sr))
                sr.flipX = (_dir == Vector2.right);
        }

    }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _col = GetComponent<Collider2D>();

        if (_rb != null)
        {
            _rb.gravityScale = 0f;
            _rb.freezeRotation = true;
            _rb.bodyType = RigidbodyType2D.Kinematic;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }

        if (_col != null)
            _col.isTrigger = true;

        _anim = GetComponentInChildren<AnimatedSpriteRenderer>(true);
        _spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);

    }

    private void FixedUpdate()
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        if (_impactHandled)
            return;

        if (_rb == null || _col == null)
            return;

        float moveDist = speed * Time.fixedDeltaTime;

        int hitCount = _col.Cast(_dir, _filter, _castHits, moveDist);

        for (int i = 0; i < hitCount; i++)
        {
            var hit = _castHits[i];
            if (hit.collider == null)
                continue;

            if (_owner != null && hit.collider.gameObject == _owner)
                continue;

            HandleImpact(hit.collider, hit.centroid);
            return;
        }

        _rb.MovePosition(_rb.position + _dir * moveDist);
    }

    private void HandleImpact(Collider2D other, Vector2 impactPos)
    {
        if (_impactHandled)
            return;

        _impactHandled = true;

        if (_rb != null)
            _rb.MovePosition(impactPos);

        if (chainBombOnHit && other != null && other.gameObject.layer == LayerMask.NameToLayer("Bomb"))
            TryChainBomb(other);

        TrySpawnExplosion(impactPos);

        Assets.Scripts.Netcode.NetSpawn.Despawn(gameObject);
    }

    private void TryChainBomb(Collider2D other)
    {
        var bombGo = other.attachedRigidbody != null ? other.attachedRigidbody.gameObject : other.gameObject;
        if (bombGo == null)
            return;

        if (bombGo.TryGetComponent<Bomb>(out var bomb) && bomb != null && bomb.Owner != null)
        {
            bomb.Owner.ExplodeBombChained(bombGo);
            return;
        }

        CacheBombControllerAndSfxSource();
        if (_cachedBombController != null)
            _cachedBombController.ExplodeBombChained(bombGo);
    }

    private void TrySpawnExplosion(Vector2 worldPos)
    {
        CacheBombControllerAndSfxSource();
        if (_cachedBombController == null)
            return;

        worldPos.x = Mathf.Round(worldPos.x);
        worldPos.y = Mathf.Round(worldPos.y);

        _cachedBombController.SpawnExplosionCrossForEffectWithTileEffects(
            origin: worldPos,
            radius: Mathf.Max(0, explosionRadius),
            pierce: pierceExplosion,
            sfxSource: _cachedSfxSource
        );
    }

    private void CacheBombControllerAndSfxSource()
    {
        if (_cachedBombController == null)
        {
            if (_owner != null && _owner.TryGetComponent(out _cachedBombController) && _cachedBombController != null)
            {
            }
            else
            {
                var all = FindObjectsByType<BombController>();
                for (int i = 0; i < all.Length; i++)
                {
                    var bc = all[i];
                    if (bc == null)
                        continue;

                    if (!bc.CompareTag("Player"))
                        continue;

                    _cachedBombController = bc;
                    break;
                }
            }
        }

        if (_cachedSfxSource == null)
        {
            if (_owner != null && _owner.TryGetComponent(out _cachedSfxSource) && _cachedSfxSource != null)
            {
                _cachedSfxSource.playOnAwake = false;
                _cachedSfxSource.spatialBlend = 0f;
            }
            else if (_cachedBombController != null && _cachedBombController.playerAudioSource != null)
            {
                _cachedSfxSource = _cachedBombController.playerAudioSource;
            }
        }
    }

    private void ApplyProjectileVisualSorting()
    {
        if (_spriteRenderers == null)
            _spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);

        for (int i = 0; i < _spriteRenderers.Length; i++)
        {
            SpriteRenderer renderer = _spriteRenderers[i];
            if (renderer == null)
                continue;

            renderer.sortingLayerName = visualSortingLayerName;
            renderer.sortingOrder = visualSortingOrder;
            renderer.enabled = true;
        }
    }

}
