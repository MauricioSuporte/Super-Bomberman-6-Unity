using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace Assets.Scripts.Explosions
{
    public sealed class BoilerPowderTrailIgniterPrefab : MonoBehaviour
    {
        public enum PowderTileKind
        {
            Horizontal,
            Vertical,
            CurveDownLeft,
            CurveDownRight,
            CurveUpLeft,
            CurveUpRight
        }

        [Serializable]
        public struct PowderTileEntry
        {
            public int x;
            public int y;
            public PowderTileKind kind;
            public readonly Vector3Int Cell => new(x, y, 0);
        }

        [SerializeField] private Tilemap groundTilemap;
        [SerializeField] private PowderIgniterFlame powderIgniterPrefab;
        [SerializeField] private List<PowderTileEntry> orderedTiles = new();

        [SerializeField, Min(0.01f)] private float flameDurationSeconds = 0.5f;
        [SerializeField, Min(0f)] private float stepDelaySeconds = 0.06f;

        [SerializeField, Min(0.1f)] private float restartEverySeconds = 5f;
        [SerializeField] private bool validateTileExistsOnGround = true;

        [Header("Pre Ignite SFX")]
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioClip preIgniteClip;
        [SerializeField, Min(0f)] private float preIgniteLeadSeconds = 1f;
        [SerializeField, Range(0f, 1f)] private float preIgniteVolume = 1f;
        [SerializeField, Min(0f)] private float igniteAfterSfxDelaySeconds = 1.3f;

        [Header("Boiler Steam (child / prefab)")]
        [SerializeField] private bool enableSteam = true;
        [SerializeField] private int steamTileX;
        [SerializeField] private int steamTileY;
        [SerializeField, Min(0.01f)] private float steamDurationSeconds = 2.5f;
        [SerializeField] private bool steamUseGroundTilemapZ = false;
        [SerializeField] private bool steamUsePrefabLocalOffset = true;
        [SerializeField] private bool steamEnforcePositionWhileEnabled = true;

        [Header("Boiler Steam (second instance)")]
        [SerializeField] private bool enableSecondSteam = true;
        [SerializeField] private Vector3 secondSteamWorldOffset = Vector3.zero;

        [Header("Screen Red Flash (UI Image)")]
        [SerializeField] private bool enableScreenRedFlash = true;
        [SerializeField] private Image screenRedOverlay;
        [SerializeField, Min(0.01f)] private float screenRedFadeInSeconds = 1f;
        [SerializeField, Min(0.01f)] private float screenRedHoldSeconds = 2f;
        [SerializeField, Min(0.01f)] private float screenRedFadeOutSeconds = 1f;
        [SerializeField, Range(0f, 1f)] private float screenRedMaxAlpha = 0.4f;

        public Image ScreenRedOverlay => screenRedOverlay;
        internal void UseScene(Tilemap floor, Image overlay) { groundTilemap = floor; screenRedOverlay = overlay; }

        private AnimatedSpriteRenderer steamRendererA;
        private AnimatedSpriteRenderer steamRendererB;

        private GameObject steamInstanceA;
        private GameObject steamInstanceB;

        private Transform steamRootA;
        private Transform steamRootB;

        private Vector3 steamPrefabLocalOffset;
        private bool hasSteamPrefabLocalOffset;

        private Coroutine routine;
        private Coroutine steamRoutine;
        private Coroutine redFlashRoutine;

        private bool hasExpectedSteamPos;
        private Vector3 expectedSteamWorldPos;

        private bool arena;
        private BattleSuddenDeathController suddenDeath;

        private int[] steps; // Null: one tile after the other. Tiles with the same step burn together.
        private int StepOf(int index) => steps != null ? steps[index] : index;

        internal void ConfigureArena(List<PowderTileEntry> trail, List<Vector3Int> vents, int[] order = null)
        {
            steps = order;
            arena = true;
            suddenDeath = FindAnyObjectByType<BattleSuddenDeathController>();
            orderedTiles = trail;
            steamTileX = vents[0].x;
            steamTileY = vents[0].y;
            enableSecondSteam = vents.Count > 1;
            if (enableSecondSteam)
                secondSteamWorldOffset = groundTilemap.GetCellCenterWorld(vents[1]) - groundTilemap.GetCellCenterWorld(vents[0]);
        }

        // Sudden Death tiles smother the powder below them, including tiles that
        // would land while that flame is still burning. The authority decides once
        // per ignition so every peer draws the same gaps.
        internal Vector3Int[] FindSmothered()
        {
            if (!arena || !suddenDeath || !suddenDeath.SuddenDeathStarted) return null;
            // Coroutine steps round up to whole frames.
            const float frameSlack = 1.25f;
            var cells = new List<Vector3Int>();
            for (int i = 0; i < orderedTiles.Count; i++)
            {
                Vector3Int cell = orderedTiles[i].Cell;
                if (suddenDeath.IsClosedWithin(groundTilemap.GetCellCenterWorld(cell),
                        StepOf(i) * stepDelaySeconds * frameSlack + flameDurationSeconds))
                    cells.Add(cell);
            }
            return cells.Count > 0 ? cells.ToArray() : null;
        }

        internal void PresentArena(byte kind, Vector3Int[] smothered)
        {
            if (!arena) return;
            if (kind == BattleMode18BoilerController.Warning) Warn();
            else if (kind == BattleMode18BoilerController.Fire)
                routine = StartCoroutine(IgniteOnceRoutine(visualOnly: true, smothered: smothered));
        }

        private void Awake()
        {
            ResolveGroundTilemapIfNeeded();
            ResolveSfxSourceIfNeeded();
            ResolveSteamRendererIfNeeded();
            ResolveScreenOverlayIfNeeded();
            SetSteamEnabled(false);
            SetOverlayAlpha(0f);
        }

        private void LateUpdate()
        {
            if (!steamEnforcePositionWhileEnabled)
                return;

            if (!hasExpectedSteamPos)
                return;

            if (!IsAnySteamEnabled())
                return;

            ApplySteamWorldPos(expectedSteamWorldPos);
        }

        private void OnDisable()
        {
            StopAll();
        }

        public void IgniteSequence()
        {
            ResolveGroundTilemapIfNeeded();
            ResolveSfxSourceIfNeeded();
            ResolveSteamRendererIfNeeded();
            ResolveScreenOverlayIfNeeded();

            if (!ValidateSetup())
                return;

            StopAll();
            routine = StartCoroutine(LoopRoutine());
        }

        public void StopIgniteSequence()
        {
            StopAll();
        }

        private IEnumerator LoopRoutine()
        {
            float waitBetween = Mathf.Max(0.1f, restartEverySeconds);

            while (true)
            {
                yield return PreIgniteRoutine();
                Vector3Int[] smothered = FindSmothered();
                if (arena) Assets.Scripts.Netcode.BombermanNetworkManager.SendBattleFeedback(BattleMode18BoilerController.Fire, path: smothered);
                yield return IgniteOnceRoutine(smothered: smothered);
                yield return new WaitForSeconds(waitBetween);
            }
        }

        private IEnumerator PreIgniteRoutine()
        {
            float lead = Mathf.Max(0f, preIgniteLeadSeconds);

            if (lead > 0f)
                yield return new WaitForSeconds(lead);

            if (arena) Assets.Scripts.Netcode.BombermanNetworkManager.SendBattleFeedback(BattleMode18BoilerController.Warning);
            if (arena && GameManager.Instance && GameManager.Instance.ArenaWarnings is { } warnings)
            {
                float now = Time.time;
                for (int index = 0; index < orderedTiles.Count; index++)
                {
                    var world = groundTilemap.GetCellCenterWorld(orderedTiles[index].Cell);
                    warnings.Announce(Vector2Int.RoundToInt(world), now,
                        igniteAfterSfxDelaySeconds + StepOf(index) * stepDelaySeconds, flameDurationSeconds);
                }
            }
            Warn();

            float igniteDelay = Mathf.Max(0f, igniteAfterSfxDelaySeconds);
            if (igniteDelay > 0f)
                yield return new WaitForSeconds(igniteDelay);
        }

        private void Warn()
        {
            if (preIgniteClip != null)
            {
                ResolveSfxSourceIfNeeded();
                if (arena) Assets.Scripts.Netcode.BombermanNetworkManager.CoopMachineSound(preIgniteClip, Mathf.Clamp01(preIgniteVolume));
                if (arena && sfxSource != null)
                    sfxSource.PlayOneShot(preIgniteClip, GameAudioSettings.ApplySfxVolume(Mathf.Clamp01(preIgniteVolume)));
                else if (sfxSource != null)
                    GameAudioSettings.PlaySfx(sfxSource, preIgniteClip, Mathf.Clamp01(preIgniteVolume));
            }

            StartSteamForBoiler();
            StartScreenRedFlash();
        }

        internal void Flash() => StartScreenRedFlash();

        private void StartScreenRedFlash()
        {
            if (!enableScreenRedFlash)
                return;

            ResolveScreenOverlayIfNeeded();
            if (screenRedOverlay == null)
                return;

            if (redFlashRoutine != null)
            {
                StopCoroutine(redFlashRoutine);
                redFlashRoutine = null;
            }

            redFlashRoutine = StartCoroutine(ScreenRedFlashRoutine());
        }

        private IEnumerator ScreenRedFlashRoutine()
        {
            SetOverlayAlpha(0f);

            float fadeIn = Mathf.Max(0.01f, screenRedFadeInSeconds);
            float hold = Mathf.Max(0f, screenRedHoldSeconds);
            float fadeOut = Mathf.Max(0.01f, screenRedFadeOutSeconds);
            float maxA = Mathf.Clamp01(screenRedMaxAlpha);

            float t = 0f;
            while (t < fadeIn)
            {
                t += Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(t / fadeIn);
                SetOverlayAlpha(maxA * a);
                yield return null;
            }

            SetOverlayAlpha(maxA);

            if (hold > 0f)
                yield return new WaitForSecondsRealtime(hold);

            t = 0f;
            while (t < fadeOut)
            {
                t += Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(t / fadeOut);
                SetOverlayAlpha(maxA * (1f - a));
                yield return null;
            }

            SetOverlayAlpha(0f);
            redFlashRoutine = null;
        }

        private void SetOverlayAlpha(float a)
        {
            if (screenRedOverlay == null)
                return;

            var c = screenRedOverlay.color;
            c.a = Mathf.Clamp01(a);
            screenRedOverlay.color = c;

            if (screenRedOverlay.gameObject.activeSelf != (c.a > 0f))
                screenRedOverlay.gameObject.SetActive(c.a > 0f);
        }

        private void ResolveScreenOverlayIfNeeded()
        {
            if (screenRedOverlay != null)
                return;

            var found = FindAnyObjectByType<Canvas>();
            if (found == null)
                return;

            var img = found.GetComponentInChildren<Image>(includeInactive: true);
            if (img == null)
                return;

            screenRedOverlay = img;
        }

        private void StartSteamForBoiler()
        {
            hasExpectedSteamPos = false;

            if (!enableSteam)
                return;

            if (groundTilemap == null)
                return;

            ResolveSteamRendererIfNeeded();
            if (steamRendererA == null || steamRootA == null)
                return;

            // Battle floors and obstacles can sort over the prefab's default layer.
            if (arena && groundTilemap.TryGetComponent<TilemapRenderer>(out var floor))
            {
                SortSteam(steamRendererA, floor);
                if (enableSecondSteam) SortSteam(steamRendererB, floor);
            }

            expectedSteamWorldPos = GetExpectedSteamWorldPos();
            hasExpectedSteamPos = true;

            ApplySteamWorldPos(expectedSteamWorldPos);

            if (steamRoutine != null)
            {
                StopCoroutine(steamRoutine);
                steamRoutine = null;
            }

            steamRoutine = StartCoroutine(SteamRoutine(expectedSteamWorldPos));
        }

        private static void SortSteam(AnimatedSpriteRenderer steam, TilemapRenderer floor)
        {
            if (!steam || !steam.TryGetComponent<SpriteRenderer>(out var sprite)) return;
            sprite.sortingLayerID = floor.sortingLayerID;
            // Player and mount sprites use orders 4 and 5. Keep steam above both.
            const int steamOrder = 8;
            sprite.sortingOrder = Mathf.Clamp(floor.sortingOrder + 1, steamOrder, short.MaxValue);
        }

        private IEnumerator SteamRoutine(Vector3 expected)
        {
            SetSteamEnabled(true);
            ApplySteamWorldPos(expected);

            yield return null;

            ApplySteamWorldPos(expected);

            float d = Mathf.Max(0.01f, steamDurationSeconds);
            yield return new WaitForSeconds(d);

            SetSteamEnabled(false);
            steamRoutine = null;
        }

        private void SetSteamEnabled(bool enabled)
        {
            if (steamRendererA != null)
            {
                steamRendererA.enabled = enabled;
                if (enabled) steamRendererA.RefreshFrame();
            }

            if (enableSecondSteam && steamRendererB != null)
            {
                steamRendererB.enabled = enabled;
                if (enabled) steamRendererB.RefreshFrame();
            }
        }

        private bool IsAnySteamEnabled()
        {
            if (steamRendererA != null && steamRendererA.enabled)
                return true;

            if (enableSecondSteam && steamRendererB != null && steamRendererB.enabled)
                return true;

            return false;
        }

        private void ApplySteamWorldPos(Vector3 worldPos)
        {
            if (steamRootA != null)
                steamRootA.position = worldPos;

            if (enableSecondSteam && steamRootB != null)
                steamRootB.position = worldPos + secondSteamWorldOffset;
        }

        private IEnumerator IgniteOnceRoutine(int startIndex = 0, bool visualOnly = false, Vector3Int[] smothered = null)
        {
            int count = orderedTiles != null ? orderedTiles.Count : 0;
            if (count <= 0)
                yield break;

            float stepDelay = Mathf.Max(0f, stepDelaySeconds);
            float flameDur = Mathf.Max(0.01f, flameDurationSeconds);
            var groundRenderer = groundTilemap != null ? groundTilemap.GetComponent<TilemapRenderer>() : null;

            for (int i = startIndex; i < count; i++)
            {
                if (groundTilemap == null || powderIgniterPrefab == null)
                    yield break;

                var e = orderedTiles[i];
                Vector3Int cell = e.Cell;
                bool together = i + 1 < count && StepOf(i + 1) == StepOf(i);

                if (validateTileExistsOnGround)
                {
                    var t = groundTilemap.GetTile(cell);
                    if (t == null)
                    {
                        if (together) continue;
                        if (stepDelay > 0f) yield return new WaitForSeconds(stepDelay);
                        else yield return null;
                        continue;
                    }
                }

                Vector3 pos = groundTilemap.GetCellCenterWorld(cell);
                pos.z = 0f;

                if ((smothered != null && Array.IndexOf(smothered, cell) >= 0) ||
                    (arena && suddenDeath && suddenDeath.IsClosedWithin(pos, 0f)))
                {
                    if (together) continue;
                    if (stepDelay > 0f) yield return new WaitForSeconds(stepDelay);
                    else yield return null;
                    continue;
                }

                // Coroutine steps may span several frames on slower devices.
                if (arena && !visualOnly && GameManager.Instance)
                    GameManager.Instance.ArenaWarnings?.Announce(Vector2Int.RoundToInt(pos), Time.time, 0f, flameDur);
                var inst = Instantiate(powderIgniterPrefab, pos, Quaternion.identity);
                if (inst != null)
                {
                    if (visualOnly)
                        foreach (var hitbox in inst.GetComponentsInChildren<Collider2D>(true))
                            hitbox.enabled = false;
                    inst.SetGroundSorting(groundRenderer);
                    inst.Play(ToFlameKind(e.kind), flameDur);
                }

                if (together) continue;
                if (stepDelay > 0f)
                    yield return new WaitForSeconds(stepDelay);
                else
                    yield return null;
            }
        }

        private PowderIgniterFlame.FlameKind ToFlameKind(PowderTileKind kind)
        {
            return kind switch
            {
                PowderTileKind.Horizontal => PowderIgniterFlame.FlameKind.Horizontal,
                PowderTileKind.Vertical => PowderIgniterFlame.FlameKind.Vertical,
                PowderTileKind.CurveDownLeft => PowderIgniterFlame.FlameKind.CurveDownLeft,
                PowderTileKind.CurveDownRight => PowderIgniterFlame.FlameKind.CurveDownRight,
                PowderTileKind.CurveUpLeft => PowderIgniterFlame.FlameKind.CurveUpLeft,
                PowderTileKind.CurveUpRight => PowderIgniterFlame.FlameKind.CurveUpRight,
                _ => PowderIgniterFlame.FlameKind.Horizontal,
            };
        }

        private void ResolveGroundTilemapIfNeeded()
        {
            if (groundTilemap != null)
                return;

            var tilemaps = FindObjectsByType<Tilemap>();
            if (tilemaps == null || tilemaps.Length == 0)
                return;

            for (int i = 0; i < tilemaps.Length; i++)
            {
                var tm = tilemaps[i];
                if (tm == null)
                    continue;

                string n = tm.name.ToLowerInvariant();
                if (n.Contains("ground"))
                {
                    groundTilemap = tm;
                    return;
                }
            }

            groundTilemap = tilemaps[0];
        }

        private void ResolveSfxSourceIfNeeded()
        {
            if (sfxSource != null)
                return;

            sfxSource = GetComponent<AudioSource>();
            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.playOnAwake = false;
            }
        }

        private void ResolveSteamRendererIfNeeded()
        {
            bool hasA = steamRendererA != null && steamRootA != null;
            bool hasB = !enableSecondSteam || (steamRendererB != null && steamRootB != null);

            if (hasA && hasB)
                return;

            var t = transform.Find("Steam");
            if (t != null)
            {
                steamRendererA = t.GetComponent<AnimatedSpriteRenderer>();
                steamRootA = t;
                steamPrefabLocalOffset = t.localPosition;
                hasSteamPrefabLocalOffset = true;

                if (enableSecondSteam)
                {
                    var t2 = transform.Find("Steam2");
                    if (t2 == null && t.gameObject != null)
                    {
                        var clone = Instantiate(t.gameObject, t.parent, worldPositionStays: false);
                        clone.name = "Steam2";
                        t2 = clone.transform;
                    }

                    if (t2 != null)
                    {
                        steamRendererB = t2.GetComponent<AnimatedSpriteRenderer>();
                        steamRootB = t2;
                        if (steamRendererB != null) steamRendererB.enabled = false;
                    }
                }

                if (steamRendererA != null) steamRendererA.enabled = false;
                return;
            }

            if (powderIgniterPrefab == null)
                return;

            Transform prefabSteam = powderIgniterPrefab.transform.Find("Steam");
            if (prefabSteam == null)
                return;

            var prefabSteamRenderer = prefabSteam.GetComponent<AnimatedSpriteRenderer>();
            if (prefabSteamRenderer == null)
                return;

            steamPrefabLocalOffset = prefabSteam.localPosition;
            hasSteamPrefabLocalOffset = true;

            if (steamInstanceA == null)
            {
                steamInstanceA = Instantiate(prefabSteam.gameObject);
                steamInstanceA.name = "Steam(Runtime)";
                steamInstanceA.transform.SetParent(transform, worldPositionStays: true);
            }

            steamRendererA = steamInstanceA.GetComponent<AnimatedSpriteRenderer>();
            steamRootA = steamRendererA != null ? steamRendererA.transform : steamInstanceA.transform;

            if (steamRendererA != null)
                steamRendererA.enabled = false;

            if (enableSecondSteam)
            {
                if (steamInstanceB == null && steamInstanceA != null)
                {
                    steamInstanceB = Instantiate(steamInstanceA);
                    steamInstanceB.name = "Steam2(Runtime)";
                    steamInstanceB.transform.SetParent(transform, worldPositionStays: true);
                }

                if (steamInstanceB != null)
                {
                    steamRendererB = steamInstanceB.GetComponent<AnimatedSpriteRenderer>();
                    steamRootB = steamRendererB != null ? steamRendererB.transform : steamInstanceB.transform;

                    if (steamRendererB != null)
                        steamRendererB.enabled = false;
                }
            }
        }

        private bool ValidateSetup()
        {
            if (groundTilemap == null)
                return false;

            if (powderIgniterPrefab == null)
                return false;

            if (orderedTiles == null || orderedTiles.Count == 0)
                return false;

            return true;
        }

        private void StopAll()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }

            if (steamRoutine != null)
            {
                StopCoroutine(steamRoutine);
                steamRoutine = null;
            }

            if (redFlashRoutine != null)
            {
                StopCoroutine(redFlashRoutine);
                redFlashRoutine = null;
            }

            SetSteamEnabled(false);
            SetOverlayAlpha(0f);
            hasExpectedSteamPos = false;
        }

        private Vector3 GetExpectedSteamWorldPos()
        {
            if (groundTilemap == null)
                return Vector3.zero;

            Vector3Int cell = new(steamTileX, steamTileY, 0);
            Vector3 cellCenter = groundTilemap.GetCellCenterWorld(cell);

            float z = steamUseGroundTilemapZ ? cellCenter.z : 0f;
            cellCenter.z = z;

            Vector3 expected = cellCenter;

            if (steamUsePrefabLocalOffset && hasSteamPrefabLocalOffset)
                expected += steamPrefabLocalOffset;

            return expected;
        }
    }
}
