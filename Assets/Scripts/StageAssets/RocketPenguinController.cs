using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace StageAssets
{
    public sealed class RocketPenguinController : MonoBehaviour
    {
        private const float PreparationSeconds = 1f;
        private const float AscentSeconds = 1f;
        private const float TargetWarningSeconds = 5f;
        private const float DescentSeconds = 1f;
        private const float LaunchingSeconds = 5f;
        private const float MinimumReloadSeconds = 5f;
        private const float MaximumReloadSeconds = 10f;
        private const float MinimumRoomLaunchGapSeconds = 3f;
        private const float MaximumRoomLaunchGapSeconds = 5f;
        private const float ExplosionSeconds = 0.5f; // How long the hit harms.
        internal const float ImpactSeconds = 8 * 0.07f; // The smoke on the ground: eight drawings of 70 ms.
        // The cross flashes when the rocket is about to hit the ground.
        private const float FlashSeconds = 1.25f;
        // Three pictures of 70 ms. A puff stays where the rocket left it and only sinks a little.
        internal const float SmokeSeconds = 0.21f;
        internal const float SmokeSinkTiles = 0.25f;
        // The first one is born above the penguin, where it is not hidden by it.
        internal const float FirstSmokeTiles = 2f;
        internal const int SmokePuffs = 8;

        // The higher the rocket, the closer together the puffs.
        internal static float SmokeGapTiles(float rise) => Mathf.Max(0.6f, 2.4f - 0.18f * rise);

        [Header("Penguin")]
        [SerializeField] private AnimatedSpriteRenderer penguin;
        [SerializeField] private AnimatedSpriteRenderer launching;
        [SerializeField] private AnimatedSpriteRenderer reload;
        [Header("Rocket")]
        [SerializeField] private AnimatedSpriteRenderer ascend;
        [SerializeField] private AnimatedSpriteRenderer ascendShadow;
        [SerializeField] private AnimatedSpriteRenderer descend;
        [SerializeField] private AnimatedSpriteRenderer target;
        [SerializeField] private AnimatedSpriteRenderer explosion;
        [SerializeField, Min(0f)] private float arcHeightTiles = 10f;
        [Header("Cycle")]
        [SerializeField, Min(0.1f)] private float minimumRepeatSeconds = 5f;
        [SerializeField, Min(0.1f)] private float maximumRepeatSeconds = 10f;
        [Tooltip("Optional. Automatically resolves the room nearest to the launcher when empty.")]
        [SerializeField] private Collider2D roomBounds;
        [Header("Audio")]
        [SerializeField] private AudioClip launchSfx;
        [SerializeField] private AudioClip descendSfx;
        [SerializeField] private AudioClip explosionSfx;

        private AudioSource audioSource;
        private bool audioPaused;

        private readonly List<Vector3> availableTargets = new();
        private float waitRemaining;
        private float shotAge;
        private float reloadSeconds;
        private float roomLaunchCooldown;
        private float tileHeight = 1f;
        private float roomRetryRemaining;
        private bool firing;
        private bool roomActive;
        private bool configurationValid;
        private int flightPhase;
        private Vector3 launchLocalPosition;
        private Vector3 origin;
        private Vector3 impactPosition;
        private readonly List<AnimatedSpriteRenderer> puffs = new();
        private readonly float[] puffAges = new float[SmokePuffs];
        private readonly Vector3[] puffPositions = new Vector3[SmokePuffs];
        private float nextSmokeTiles;
        private int nextPuff;

        private void Awake()
        {
            configurationValid = penguin != null && launching != null && reload != null &&
                ascend != null && ascendShadow != null && descend != null && target != null && explosion != null;
            if (!configurationValid)
            {
                enabled = false;
                return;
            }

            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
                audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            launchLocalPosition = ascend.transform.localPosition;
            explosion.idle = false;
            explosion.loop = false;
            explosion.useSequenceDuration = true;
            explosion.sequenceDuration = ImpactSeconds;
        }

        private void OnEnable()
        {
            ComSceneObjects<RocketPenguinController>.Invalidate();
            if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
            if (!configurationValid)
                return;
            ResetVisuals();
            ScheduleNextShot();
        }

        private void OnDisable()
        {
            ComSceneObjects<RocketPenguinController>.Invalidate();
            if (!configurationValid)
                return;
            ResetVisuals();
            roomActive = false;
        }

        private void Update()
        {
            if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
            if (!configurationValid)
                return;
            if (audioPaused != GamePauseController.IsPaused)
            {
                audioPaused = GamePauseController.IsPaused;
                if (audioPaused)
                    audioSource.Pause();
                else
                    audioSource.UnPause();
            }
            if (GamePauseController.IsPaused)
                return;

            if (roomBounds == null)
            {
                roomRetryRemaining -= Time.deltaTime;
                if (roomRetryRemaining > 0f)
                    return;
                roomRetryRemaining = 1f;
                ResolveRoom();
                if (roomBounds == null)
                    return;
            }
            bool occupied = roomBounds != null && World3RoomProgressionController.IsRoomOccupied(roomBounds);
            if (!occupied)
            {
                if (roomActive)
                {
                    ResetVisuals();
                    ScheduleNextShot();
                }
                roomActive = false;
                return;
            }
            roomActive = true;
            roomLaunchCooldown = Mathf.Max(0f, roomLaunchCooldown - Time.deltaTime);

            if (!firing)
            {
                waitRemaining -= Time.deltaTime;
                return;
            }

            shotAge += Time.deltaTime;
            if (shotAge >= LaunchingSeconds && launching.gameObject.activeSelf)
            {
                Show(launching, false);
                Show(reload, true);
            }
            UpdateFlight();
            if (shotAge >= LaunchingSeconds + reloadSeconds)
            {
                ResetVisuals();
                ScheduleNextShot();
            }
        }

        private void LateUpdate()
        {
            if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
            if (GamePauseController.IsPaused || !IsReadyToLaunch() || roomLaunchCooldown > 0f)
                return;

            // All launchers have updated their timers before this arbitration.
            // Reservoir sampling selects a ready launcher without depending on Update order.
            RocketPenguinController[] launchers = ComSceneObjects<RocketPenguinController>.Get();
            RocketPenguinController selected = null;
            int readyCount = 0;
            foreach (RocketPenguinController launcher in launchers)
            {
                if (!launcher.isActiveAndEnabled || launcher.roomBounds != roomBounds)
                    continue;
                if (launcher.roomLaunchCooldown > 0f)
                    return;
                if (launcher.IsReadyToLaunch() && Random.Range(0, ++readyCount) == 0)
                    selected = launcher;
            }

            if (selected == null || !selected.BeginShot())
                return;

            float gap = Random.Range(MinimumRoomLaunchGapSeconds, MaximumRoomLaunchGapSeconds);
            foreach (RocketPenguinController launcher in launchers)
            {
                if (launcher.roomBounds == roomBounds)
                    launcher.roomLaunchCooldown = gap;
            }
        }

        private bool IsReadyToLaunch() =>
            configurationValid && roomActive && roomBounds != null && !firing && waitRemaining <= 0f;

        private bool BeginShot()
        {
            if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return false;
            Tilemap ground = GameManager.Instance != null ? GameManager.Instance.groundTilemap : null;
            Tilemap walls = GameManager.Instance != null ? GameManager.Instance.indestructibleTilemap : null;
            availableTargets.Clear();
            if (ground != null)
            {
                tileHeight = Vector3.Distance(ground.GetCellCenterWorld(Vector3Int.zero),
                    ground.GetCellCenterWorld(Vector3Int.up));
                foreach (Vector3Int cell in ground.cellBounds.allPositionsWithin)
                {
                    if (!ground.HasTile(cell))
                        continue;
                    Vector3 center = ground.GetCellCenterWorld(cell);
                    if (roomBounds.OverlapPoint(center) && (walls == null || !walls.HasTile(walls.WorldToCell(center))))
                        availableTargets.Add(center);
                }
            }
            if (availableTargets.Count == 0)
            {
                ScheduleNextShot();
                return false;
            }

            impactPosition = availableTargets[Random.Range(0, availableTargets.Count)];
            origin = transform.TransformPoint(launchLocalPosition);
            impactPosition.z = origin.z;
            firing = true;
            reloadSeconds = Random.Range(MinimumReloadSeconds, MaximumReloadSeconds);
            shotAge = 0f;
            flightPhase = 0;
            Show(penguin, false);
            Show(launching, true);
            Show(ascend, true);
            Show(ascendShadow, false);
            if (puffs.Count == 0)
                puffs.Add(ascendShadow);
            while (puffs.Count < SmokePuffs)
                puffs.Add(Instantiate(ascendShadow, ascendShadow.transform.parent));
            nextSmokeTiles = FirstSmokeTiles;
            Move(ascend, origin);
            return true;
        }

        private void UpdateFlight()
        {
            float flightAge = shotAge - PreparationSeconds;
            if (flightAge < 0f)
                return;
            if (flightPhase == 0)
            {
                flightPhase = 1;
                GameAudioSettings.PlaySfx(audioSource, launchSfx);
            }
            if (flightAge >= AscentSeconds && flightPhase == 1)
            {
                flightPhase = 2;
                Show(target, true);
                Move(target, impactPosition);
            }
            if (flightPhase is 2 or 3 && target.idle && flightAge >= AscentSeconds + TargetWarningSeconds - FlashSeconds)
                target.idle = false;
            float descentStartsAt = AscentSeconds + TargetWarningSeconds - DescentSeconds;
            if (flightAge >= descentStartsAt && flightPhase == 2)
            {
                flightPhase = 3;
                audioSource.Stop();
                GameAudioSettings.PlaySfx(audioSource, descendSfx);
                Show(ascend, false);
                Show(descend, true);
            }
            float flightDuration = AscentSeconds + TargetWarningSeconds;
            if (flightAge >= flightDuration && flightPhase == 3)
            {
                flightPhase = 4;
                audioSource.Stop();
                if (explosionSfx != null)
                {
                    Assets.Scripts.Netcode.BombermanNetworkManager.CoopPlaySound(explosionSfx, 2f);
                    audioSource.PlayOneShot(explosionSfx, 2f * GameAudioSettings.ApplySfxVolume(1f));
                }
                Show(descend, false);
                Show(target, false);
                Show(explosion, true);
                Move(explosion, impactPosition + Vector3.up * (0.5f * tileHeight));
                TriggerZubattoRocketEvasion();
                BombController damageSource = FindAnyObjectByType<BombController>();
                if (damageSource != null)
                {
                    damageSource.SpawnSingleTileExplosionDamageForEffect(impactPosition, ExplosionSeconds);
                }
            }
            if (flightPhase == 4)
            {
                if (flightAge >= flightDuration + ImpactSeconds)
                {
                    Show(explosion, false);
                    flightPhase = 5;
                }
                return;
            }
            if (flightPhase >= 5)
                return;

            // Quadratic ease-in starts the launch at rest, keeping the one-second ascent.
            float ascentProgress = Mathf.Clamp01(flightAge / AscentSeconds);
            // Freeze the arc at its midpoint while the target countdown runs.
            float progress = flightPhase == 1
                ? 0.5f * ascentProgress * ascentProgress
                : flightPhase == 2 ? 0.5f
                : 0.5f + 0.5f * Mathf.Clamp01((flightAge - descentStartsAt) / DescentSeconds);
            Vector3 position = Vector3.Lerp(origin, impactPosition, progress);
            position.y += 4f * arcHeightTiles * tileHeight * progress * (1f - progress);
            if (flightPhase == 3)
                position += Vector3.up * (0.5f * tileHeight);
            Move(flightPhase <= 2 ? ascend : descend, position);
            UpdateSmoke(position);
        }

        // Like the ice of Todora: every puff plays where it began, while the rocket goes on without it.
        private void UpdateSmoke(Vector3 rocket)
        {
            for (int i = 0; i < puffs.Count; i++)
            {
                if (!puffs[i].gameObject.activeSelf)
                    continue;
                puffAges[i] += Time.deltaTime;
                if (puffAges[i] < SmokeSeconds)
                    Move(puffs[i], puffPositions[i] + Vector3.down * (SmokeSinkTiles * tileHeight * puffAges[i] / SmokeSeconds));
                else
                    Show(puffs[i], false);
            }
            float rise = (rocket.y - origin.y) / tileHeight;
            if (flightPhase != 1 || rise < nextSmokeTiles)
                return;
            nextSmokeTiles = rise + SmokeGapTiles(rise);
            Show(puffs[nextPuff], false);
            puffAges[nextPuff] = 0f;
            puffPositions[nextPuff] = rocket + Vector3.down * tileHeight;
            Move(puffs[nextPuff], puffPositions[nextPuff]);
            Show(puffs[nextPuff], true);
            nextPuff = (nextPuff + 1) % SmokePuffs;
        }

        private void TriggerZubattoRocketEvasion()
        {
            Collider2D[] hits = Physics2D.OverlapBoxAll(impactPosition, Vector2.one * 0.5f, 0f);
            foreach (Collider2D hit in hits)
            {
                ZubattoMovementController zubatto = hit.GetComponentInParent<ZubattoMovementController>();
                if (zubatto != null && zubatto.TryEvadeRocketImpact(impactPosition))
                    return;
            }
        }

        private void ResolveRoom()
        {
            roomBounds = World3RoomProgressionController.FindRoomBoundsContaining(transform.position);
            if (roomBounds != null)
                return;
            // Decorative launchers can sit just outside the playable bounds.
            Tilemap ground = GameManager.Instance != null ? GameManager.Instance.groundTilemap : null;
            if (ground == null)
                return;
            float nearestDistance = float.PositiveInfinity;
            Vector3 nearest = transform.position;
            foreach (Vector3Int cell in ground.cellBounds.allPositionsWithin)
            {
                if (!ground.HasTile(cell))
                    continue;
                Vector3 center = ground.GetCellCenterWorld(cell);
                float distance = (center - transform.position).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = center;
                }
            }
            roomBounds = World3RoomProgressionController.FindRoomBoundsContaining(nearest);
        }

        private void ScheduleNextShot()
        {
            if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
            waitRemaining = Random.Range(Mathf.Max(0.1f, Mathf.Min(minimumRepeatSeconds, maximumRepeatSeconds)),
                Mathf.Max(0.1f, Mathf.Max(minimumRepeatSeconds, maximumRepeatSeconds)));
        }

        private void ResetVisuals()
        {
            audioSource.Stop();
            audioPaused = false;
            firing = false;
            Show(penguin, true);
            Show(launching, false);
            Show(reload, false);
            Show(ascend, false);
            Show(ascendShadow, false);
            foreach (AnimatedSpriteRenderer puff in puffs)
                if (puff != null)
                    Show(puff, false);
            Show(descend, false);
            Show(target, false);
            target.idle = true;
            Show(explosion, false);
        }

        private static void Show(AnimatedSpriteRenderer visual, bool active) => visual.gameObject.SetActive(active);

        private static void Move(AnimatedSpriteRenderer visual, Vector3 position)
        {
            visual.SetExternalBaseLocalPosition(visual.transform.parent.InverseTransformPoint(position));
        }
    }
}
