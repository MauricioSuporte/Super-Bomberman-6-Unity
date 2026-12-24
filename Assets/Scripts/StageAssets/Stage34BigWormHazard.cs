using System;
using System.Collections;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace StageAssets
{
    /// <summary>
    /// Room 1's invulnerable Big Worm hazard. It telegraphs from one of the four
    /// surrounding holes, then strikes the shared centre tile. The pyramid arena
    /// reuses it with one hazard per pyramid and server-approved bites.
    /// </summary>
    public sealed class Stage34BigWormHazard : MonoBehaviour
    {
        private const string StageSceneName = "Stage_3-4";
        private const string RoomName = "Room 1";
        private const string SpriteSheetPath = "StageAssets/Worm";
        private const string SpritePrefix = "Worm_";
        private const string AttackSfxPath = "Sounds/Worm Attack";
        private const float TelegraphDuration = 1f;
        private const float EmergeFrameDuration = 0.1f;
        private const int RetreatFrameCount = 4;
        private const float RetreatFrameDuration = 0.08f;
        private const int EyeFrameCount = 5;
        private const int EmergeFrameCount = 3;
        // Every 112x112 frame is authored around the shared hole at world (1, 0).
        private static readonly Vector2 SpriteCenter = new(1f, 0f);
        private const int DownFirstFrame = 0, DownFrameCount = 19;
        private const int RightFirstFrame = 19, RightFrameCount = 18;
        private const int UpFirstFrame = 37, UpFrameCount = 19;
        private const int SheetFrameCount = UpFirstFrame + UpFrameCount;
        private const float AttackDuration = 0.5f;
        private const float AttackPeriod = 10f;
        private const float DamageRadius = 0.3f;
        private const float ArenaAttackPeriod = 6f;
        private const float ArenaAttackStagger = 3f;

        private static readonly AttackPoint[] AttackPoints =
        {
            new(new Vector2(0.5f, 0.5f), new Vector2(-1f, 0f), Direction.Left),
            new(new Vector2(1.5f, 1.5f), new Vector2(1f, 2f), Direction.Up),
            new(new Vector2(2.5f, 0.5f), new Vector2(3f, 0f), Direction.Right),
            new(new Vector2(1.5f, -0.5f), new Vector2(1f, -2f), Direction.Down)
        };

        private static bool sceneHooked;

        private enum Direction
        {
            Right,
            Down,
            Left,
            Up
        }

        private readonly struct AttackPoint
        {
            public readonly Vector2 WorldPosition;
            public readonly Vector2 TargetTilePosition;
            public readonly Direction Direction;

            public AttackPoint(Vector2 worldPosition, Vector2 targetTilePosition, Direction direction)
            {
                WorldPosition = worldPosition;
                TargetTilePosition = targetTilePosition;
                Direction = direction;
            }
        }

        private SpriteRenderer spriteRenderer;
        private CircleCollider2D damageAreaCollider;
        private Tilemap destructibleTilemap;
        private Collider2D roomBounds;
        private Sprite[] rightSprites;
        private Sprite[] downSprites;
        private Sprite[] upSprites;
        private AudioSource audioSource;
        private AudioClip attackSfx;
        private Coroutine attackRoutine;
        private bool loggedMissingRoom;
        private int arenaIndex = -1;
        private Vector2 center = SpriteCenter;
        private Tilemap arenaWalls;

        private bool IsArena => arenaIndex >= 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!sceneHooked)
            {
                SceneManager.sceneLoaded += HandleSceneLoaded;
                sceneHooked = true;
            }

            TryCreateForScene(SceneManager.GetActiveScene());
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode _)
        {
            TryCreateForScene(scene);
        }

        private static void TryCreateForScene(Scene scene)
        {
            if (!scene.isLoaded || scene.name != StageSceneName)
                return;

            if (FindAnyObjectByType<Stage34BigWormHazard>() != null)
                return;

            GameObject root = new("BigWorm Hazard");
            root.AddComponent<Stage34BigWormHazard>();
        }

        private void Awake()
        {
            ConfigureAsEnemy();

            spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            spriteRenderer.sortingLayerName = "Default";
            spriteRenderer.sortingOrder = 5;
            spriteRenderer.enabled = false;

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            attackSfx = Resources.Load<AudioClip>(AttackSfxPath);

            CreateDamageAreaCollider();

            CreateSprites();
        }

        internal void ConfigureArena(int index, Vector2 pyramidCenter, Tilemap walls, Tilemap blocks)
        {
            arenaIndex = index;
            center = pyramidCenter;
            arenaWalls = walls;
            destructibleTilemap = blocks;
        }

        internal void PresentArena(int point)
        {
            if (!IsArena || NetSync.ShouldSimulateLocally || point < 0 || point >= AttackPoints.Length) return;
            if (attackRoutine != null) StopCoroutine(attackRoutine);
            audioSource.Stop();
            attackRoutine = StartCoroutine(AttackRoutine(AttackPoints[point]));
        }

        private void OnEnable()
        {
            if (!IsArena) attackRoutine = StartCoroutine(AttackLoop());
            else if (NetSync.ShouldSimulateLocally) attackRoutine = StartCoroutine(ArenaLoop());
        }

        private void OnDisable()
        {
            if (attackRoutine != null)
                StopCoroutine(attackRoutine);

            attackRoutine = null;
            Hide();
        }

        private IEnumerator ArenaLoop()
        {
            // Several worms take turns. Time.time stands still during the intro and pauses.
            yield return new WaitForSeconds(ArenaAttackPeriod + arenaIndex * ArenaAttackStagger);
            while (NetSync.ShouldSimulateLocally)
            {
                float startedAt = Time.time;
                if (TryPickAttackPoint(out AttackPoint point))
                {
                    BombermanNetworkManager.SendBattleFeedback(BattleMode21PyramidController.Bite,
                        steps: arenaIndex * AttackPoints.Length + Array.IndexOf(AttackPoints, point));
                    GameManager.Instance?.ArenaWarnings?.Announce(Vector2Int.RoundToInt(TargetOf(point)),
                        startedAt, TelegraphDuration, AttackDuration);
                    yield return AttackRoutine(point);
                }
                yield return new WaitForSeconds(Mathf.Max(0.5f, startedAt + ArenaAttackPeriod - Time.time));
            }
        }

        private Vector2 TargetOf(AttackPoint point) => center + point.TargetTilePosition - SpriteCenter;

        private IEnumerator AttackLoop()
        {
            float nextAttackAt = Time.time + AttackPeriod;
            while (true)
            {
                if (roomBounds == null && !TryResolveRoomBounds())
                {
                    Hide();
                    nextAttackAt = Time.time + AttackPeriod;
                    yield return null;
                    continue;
                }

                if (!IsRoomOccupied())
                {
                    Hide();
                    nextAttackAt = Time.time + AttackPeriod;
                    yield return null;
                    continue;
                }

                if (Time.time < nextAttackAt)
                {
                    yield return null;
                    continue;
                }

                if (!TryPickAttackPoint(out AttackPoint point))
                {
                    nextAttackAt += AttackPeriod;
                    continue;
                }

                yield return AttackRoutine(point);
                nextAttackAt += AttackPeriod;
                if (nextAttackAt < Time.time)
                    nextAttackAt = Time.time + AttackPeriod;
            }
        }

        private IEnumerator AttackRoutine(AttackPoint point)
        {
            transform.position = center;
            spriteRenderer.flipX = point.Direction == Direction.Left;

            Sprite[] sprites = GetSprites(point.Direction);
            if (sprites == null || sprites.Length <= EyeFrameCount + EmergeFrameCount)
            {
                Debug.LogError($"[BigWorm] Sequência de sprites inválida para {point.Direction}.");
                Hide();
                yield break;
            }

            PositionDamageArea(point);

            // The warning keeps its original 1 s: eyes first, then the worm
            // emerging, and only afterwards the damaging strike.
            float telegraphStartedAt = Time.time;
            float eyesDuration = TelegraphDuration - EmergeFrameDuration * EmergeFrameCount;
            while (Time.time - telegraphStartedAt < TelegraphDuration)
            {
                if (!IsRoomOccupied())
                {
                    Hide();
                    yield break;
                }

                float elapsed = Time.time - telegraphStartedAt;
                int frame = elapsed < eyesDuration
                    ? Mathf.Min(EyeFrameCount - 1, (int)(elapsed / (eyesDuration / EyeFrameCount)))
                    : EyeFrameCount + Mathf.Min(EmergeFrameCount - 1, (int)((elapsed - eyesDuration) / EmergeFrameDuration));
                Show(sprites[frame]);
                yield return null;
            }

            if (!IsRoomOccupied())
            {
                Hide();
                yield break;
            }

            if (!IsArena || NetSync.ShouldSimulateLocally)
            {
                EnableDamageAreaCollider();
                DamagePlayersOnTargetTile(point);
            }
            // The supplied effect is longer than the strike animation. Use the
            // source's clip playback so it can end exactly with the 0.5 s hit.
            if (!IsArena)
                GameAudioSettings.PlaySfxClip(audioSource, attackSfx);
            else if (attackSfx != null)
            {
                // Every peer plays its own strike here, so nothing is sent.
                audioSource.clip = attackSfx;
                audioSource.volume = GameAudioSettings.ApplySfxVolume(1f);
                audioSource.Play();
            }

            int firstAttackFrame = EyeFrameCount + EmergeFrameCount;
            int attackFrameCount = sprites.Length - firstAttackFrame;
            float attackStartedAt = Time.time;
            while (Time.time - attackStartedAt < AttackDuration)
            {
                if (!IsRoomOccupied())
                {
                    audioSource.Stop();
                    Hide();
                    yield break;
                }

                float elapsed = Time.time - attackStartedAt;
                int frame = Mathf.Min(attackFrameCount - 1, (int)(elapsed / (AttackDuration / attackFrameCount)));
                Show(sprites[firstAttackFrame + frame]);
                yield return null;
            }

            audioSource.Stop();
            if (damageAreaCollider != null)
                damageAreaCollider.enabled = false;

            // Retreat without damage: the 4 frames after the eyes, reversed.
            for (int frame = EyeFrameCount + RetreatFrameCount - 1; frame >= EyeFrameCount; frame--)
            {
                if (!IsRoomOccupied())
                    break;

                Show(sprites[frame]);
                yield return new WaitForSeconds(RetreatFrameDuration);
            }

            Hide();
        }

        private void DamagePlayersOnTargetTile(AttackPoint point)
        {
            Vector2 target = TargetOf(point);
            MovementController[] players = StageAssets.World3RoomProgressionController.GetPlayers();
            for (int i = 0; i < players.Length; i++)
            {
                MovementController player = players[i];
                if (player == null)
                    continue;

                if (player.isDead)
                    continue;

                if (!IsPlayer(player))
                    continue;

                Vector2 playerPosition = player.Rigidbody != null ? player.Rigidbody.position : player.transform.position;
                Vector2 offsetFromTarget = playerPosition - target;
                const float positionTolerance = 0.01f;
                float distanceToTarget = offsetFromTarget.magnitude;
                if (distanceToTarget > DamageRadius + positionTolerance)
                    continue;

                CharacterHealth playerHealth = player.GetComponent<CharacterHealth>() ?? player.GetComponentInParent<CharacterHealth>();
                if (playerHealth == null)
                    continue;

                playerHealth.TakeDamage(1);
            }
        }

        private bool IsRoomOccupied()
        {
            if (IsArena) return true;

            MovementController[] players = StageAssets.World3RoomProgressionController.GetPlayers();
            for (int i = 0; i < players.Length; i++)
            {
                MovementController player = players[i];
                if (player == null || player.isDead || !IsPlayer(player))
                    continue;

                Vector2 position = player.Rigidbody != null ? player.Rigidbody.position : player.transform.position;
                if (roomBounds.OverlapPoint(position))
                    return true;
            }

            return false;
        }

        private static bool IsPlayer(MovementController controller) =>
            controller.CompareTag("Player") ||
            controller.GetComponent<PlayerIdentity>() != null ||
            controller.GetComponentInParent<PlayerIdentity>() != null;

        private bool TryPickAttackPoint(out AttackPoint selectedPoint)
        {
            ResolveDestructibleTilemap();

            int availableCount = 0;
            for (int i = 0; i < AttackPoints.Length; i++)
            {
                if (!HasDestructibleTileInDamageArea(AttackPoints[i]))
                    availableCount++;
            }

            if (availableCount == 0)
            {
                selectedPoint = default;
                return false;
            }

            int selectedAvailableIndex = UnityEngine.Random.Range(0, availableCount);
            for (int i = 0; i < AttackPoints.Length; i++)
            {
                AttackPoint candidate = AttackPoints[i];
                if (HasDestructibleTileInDamageArea(candidate))
                    continue;

                if (selectedAvailableIndex-- == 0)
                {
                    selectedPoint = candidate;
                    return true;
                }
            }

            selectedPoint = default;
            return false;
        }

        private bool HasDestructibleTileInDamageArea(AttackPoint point)
        {
            if (destructibleTilemap == null)
                return false;

            Vector3Int cell = destructibleTilemap.WorldToCell(TargetOf(point));
            // Sudden Death can close a bite, and layouts may put one past the border.
            if (IsArena && arenaWalls != null && arenaWalls.HasTile(cell)) return true;
            return destructibleTilemap.HasTile(cell);
        }

        private void ResolveDestructibleTilemap()
        {
            if (destructibleTilemap != null)
                return;

            GameManager manager = GameManager.Instance != null ? GameManager.Instance : FrameObjectCache<GameManager>.Any();
            destructibleTilemap = manager != null ? manager.destructibleTilemap : null;
        }

        private void ConfigureAsEnemy()
        {
            gameObject.tag = "Enemy";

            int enemyLayer = LayerMask.NameToLayer("Enemy");
            if (enemyLayer >= 0)
                gameObject.layer = enemyLayer;
        }

        private Sprite[] GetSprites(Direction direction) => direction switch
        {
            Direction.Down => downSprites,
            Direction.Up => upSprites,
            _ => rightSprites
        };

        private void CreateDamageAreaCollider()
        {
            GameObject areaObject = new("BigWorm Damage Area");
            areaObject.transform.SetParent(transform, false);
            areaObject.tag = "Enemy";
            areaObject.layer = gameObject.layer;
            damageAreaCollider = areaObject.AddComponent<CircleCollider2D>();
            damageAreaCollider.radius = DamageRadius;
            damageAreaCollider.isTrigger = true;
            damageAreaCollider.enabled = false;
        }

        private void PositionDamageArea(AttackPoint point)
        {
            if (damageAreaCollider == null)
                return;

            Vector2 target = TargetOf(point);
            damageAreaCollider.transform.position = new Vector3(target.x, target.y, 0f);
        }

        private void EnableDamageAreaCollider()
        {
            if (damageAreaCollider != null)
                damageAreaCollider.enabled = true;
        }

        private void CreateSprites()
        {
            Sprite[] importedSprites = Resources.LoadAll<Sprite>(SpriteSheetPath);
            if (importedSprites == null || importedSprites.Length == 0)
            {
                Debug.LogError($"[BigWorm] Não foi possível carregar sprites em Resources/{SpriteSheetPath}. Verifique o import do sheet.");
                return;
            }

            Sprite[] indexedSprites = new Sprite[SheetFrameCount];
            for (int i = 0; i < importedSprites.Length; i++)
            {
                Sprite sprite = importedSprites[i];
                if (sprite == null || !TryGetSpriteIndex(sprite.name, out int index))
                    continue;

                indexedSprites[index] = sprite;
            }

            if (Array.Exists(indexedSprites, sprite => sprite == null))
            {
                Debug.LogError($"[BigWorm] O sheet precisa expor {SpritePrefix}0 a {SpritePrefix}{SheetFrameCount - 1}. Foram carregados {importedSprites.Length} sprites.");
                return;
            }

            downSprites = new Sprite[DownFrameCount];
            Array.Copy(indexedSprites, DownFirstFrame, downSprites, 0, DownFrameCount);
            rightSprites = new Sprite[RightFrameCount];
            Array.Copy(indexedSprites, RightFirstFrame, rightSprites, 0, RightFrameCount);
            upSprites = new Sprite[UpFrameCount];
            Array.Copy(indexedSprites, UpFirstFrame, upSprites, 0, UpFrameCount);
        }

        private bool TryResolveRoomBounds()
        {
            roomBounds = World3RoomProgressionController.FindRoomBounds(RoomName);
            if (roomBounds == null)
            {
                if (!loggedMissingRoom)
                {
                    Debug.LogError("[BigWorm] Room 1 não encontrada no World3RoomProgressionController.");
                    loggedMissingRoom = true;
                }

                return false;
            }

            loggedMissingRoom = false;
            return true;
        }

        private static bool TryGetSpriteIndex(string spriteName, out int index)
        {
            index = -1;
            if (string.IsNullOrEmpty(spriteName) || !spriteName.StartsWith(SpritePrefix, StringComparison.Ordinal))
                return false;

            return int.TryParse(spriteName.Substring(SpritePrefix.Length), out index) && index >= 0 && index < SheetFrameCount;
        }

        private void Show(Sprite sprite)
        {
            spriteRenderer.sprite = sprite;
            spriteRenderer.enabled = sprite != null;
        }

        private void Hide()
        {
            if (spriteRenderer != null)
                spriteRenderer.enabled = false;

            if (damageAreaCollider != null)
                damageAreaCollider.enabled = false;
        }
    }
}
