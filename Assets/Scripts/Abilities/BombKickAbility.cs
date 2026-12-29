using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(BombController))]
[RequireComponent(typeof(MovementController))]
public class BombKickAbility : MonoBehaviour, IMovementAbility
{
    public const string AbilityId = "BombKick";

    private const string KickClipResourcesPath = "Sounds/KickBomb";
    private static AudioClip cachedKickClip;

    private const string KickStopClipResourcesPath = "Sounds/kickstop";
    private static AudioClip cachedKickStopClip;
    private const float MaxKickAxisReachTiles = 1f;
    private const float MaxKickAxisReachToleranceTiles = 0.05f;
    private const float DefaultNonSolidKickMinCenterOffset = 0.625f;

    private static readonly object kickSfxGate = new();
    private static AudioSource kickSfxOwner;

    [SerializeField] private bool enabledAbility;

    private AudioSource audioSource;
    private BombController bombController;
    private MovementController movement;

    private readonly HashSet<Bomb> kickedByMe = new();
    private readonly Dictionary<Bomb, Vector2> _bombPlantDirection = new();
    private readonly HashSet<Bomb> _bombEarlyKickUnlocked = new();
    private Vector2 _lastOwnerDirection = Vector2.zero;

    public string Id => AbilityId;
    public bool IsEnabled => enabledAbility;

    private float GetNonSolidKickMinCenterOffset()
    {
        if (movement != null)
            return Mathf.Max(0f, movement.BombKickMinCenterOffset);

        return DefaultNonSolidKickMinCenterOffset;
    }

    private static string VecToStr(Vector2 v)
    {
        return $"({v.x:F2}, {v.y:F2})";
    }

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        bombController = GetComponent<BombController>();
        movement = GetComponent<MovementController>();

        if (cachedKickClip == null)
            cachedKickClip = Resources.Load<AudioClip>(KickClipResourcesPath);

        if (cachedKickStopClip == null)
            cachedKickStopClip = Resources.Load<AudioClip>(KickStopClipResourcesPath);
    }

    private void Update()
    {
        using var performanceSample = BattleModePerformanceMarkers.AbilityUpdate.Auto();

        if (!enabledAbility)
            return;

        if (movement == null || !movement.CompareTag("Player"))
            return;

        if (movement.InputLocked || GamePauseController.IsPaused || movement.isDead)
            return;

        PruneKickedSet();

        var input = PlayerInputManager.Instance;
        if (input == null)
            return;

        if (input.GetDown(movement.PlayerId, PlayerAction.ActionR))
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick($"ActionR pressed -> StopKickedBombsNow kickedByMe:{kickedByMe.Count}");
            StopKickedBombsNow();
        }
    }

    public void Enable()
    {
        enabledAbility = true;

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick("Enable BombKickAbility");

        if (TryGetComponent<AbilitySystem>(out var abilitySystem))
            abilitySystem.Disable(BombPassAbility.AbilityId);
    }

    public void Disable()
    {
        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"Disable BombKickAbility clearing states kickedByMe:{kickedByMe.Count} " +
            $"plantDirCount:{_bombPlantDirection.Count} unlockedCount:{_bombEarlyKickUnlocked.Count}");

        enabledAbility = false;
        kickedByMe.Clear();
        _bombPlantDirection.Clear();
        _bombEarlyKickUnlocked.Clear();
        _lastOwnerDirection = Vector2.zero;
    }

    public bool TryHandleBlockedHit(Collider2D hit, Vector2 direction, float tileSize, LayerMask obstacleMask)
    {
        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"TryHandleBlockedHit START hit:{(hit != null ? hit.name : "null")} " +
            $"dir:{VecToStr(direction)} tileSize:{tileSize:F2} obstacleMask:{obstacleMask.value}",
            verbose: true);

        if (!enabledAbility)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick("TryHandleBlockedHit -> false (ability disabled)");
            return false;
        }

        if (hit == null)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick("TryHandleBlockedHit -> false (hit null)");
            return false;
        }

        int bombLayer = LayerMask.NameToLayer("Bomb");
        if (hit.gameObject.layer != bombLayer)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"TryHandleBlockedHit -> false (hit layer is not Bomb) " +
                $"hit:{hit.name} layer:{LayerMask.LayerToName(hit.gameObject.layer)}",
                verbose: true);
            return false;
        }

        var bomb = hit.GetComponent<Bomb>();
        if (bomb == null)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick($"TryHandleBlockedHit -> false (no Bomb component on {hit.name})");
            return false;
        }

        Vector2 ownerPos = movement != null
            ? movement.transform.position
            : transform.position;

        Vector2 bombPos = bomb.GetLogicalPosition();
        Vector2 delta = ownerPos - bombPos;
        Vector2 normalizedDir = direction.normalized;

        float playerToBombDist = Vector2.Distance(ownerPos, bombPos);
        float signedAxisOffset =
            Mathf.Abs(normalizedDir.x) > 0.01f
                ? delta.x * Mathf.Sign(normalizedDir.x)
                : delta.y * Mathf.Sign(normalizedDir.y);

        float perpendicularOffset =
            Mathf.Abs(normalizedDir.x) > 0.01f
                ? Mathf.Abs(delta.y)
                : Mathf.Abs(delta.x);

        bool ownerIsMe = bomb.Owner == bombController;
        bool earlyUnlocked = _bombEarlyKickUnlocked.Contains(bomb);
        bool hasPlantDir = _bombPlantDirection.TryGetValue(bomb, out var plantDirRaw);
        Vector2 plantDir = hasPlantDir ? plantDirRaw.normalized : Vector2.zero;

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"TryHandleBlockedHit CONTEXT bomb:{bomb.name} ownerPos:{VecToStr(ownerPos)} bombPos:{VecToStr(bombPos)} " +
            $"delta:{VecToStr(delta)} playerToBombDist:{playerToBombDist:F3} " +
            $"signedAxisOffset:{signedAxisOffset:F3} perpendicularOffset:{perpendicularOffset:F3} " +
            $"ownerIsMe:{ownerIsMe} bombIsSolid:{bomb.IsSolid} canBeKicked:{bomb.CanBeKicked} " +
            $"canBeKickedEarly:{bomb.CanBeKickedEarly} earlyUnlocked:{earlyUnlocked} hasPlantDir:{hasPlantDir} " +
            $"plantDir:{VecToStr(plantDir)} isBeingKicked:{bomb.IsBeingKicked}",
            verbose: false);

        if (bomb.IsBeingKicked)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"TryHandleBlockedHit -> false (bomb already being kicked) " +
                $"bomb:{bomb.name}");
            return false;
        }

        if (!bomb.CanBeKicked && !bomb.CanBeKickedEarly)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"TryHandleBlockedHit -> false (bomb cannot be kicked) " +
                $"bomb:{bomb.name} canBeKicked:{bomb.CanBeKicked} canBeKickedEarly:{bomb.CanBeKickedEarly} " +
                $"isSolid:{bomb.IsSolid}");
            return false;
        }

        direction = normalizedDir;

        float maxKickAxisDistance = movement != null
            ? movement.KickReach
            : tileSize > 0.0001f
                ? tileSize * (MaxKickAxisReachTiles + MaxKickAxisReachToleranceTiles)
                : MaxKickAxisReachTiles + MaxKickAxisReachToleranceTiles;

        float axisDistanceFromBomb = Mathf.Abs(signedAxisOffset);

        if (axisDistanceFromBomb > maxKickAxisDistance)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"TryHandleBlockedHit -> false (bomb too far for kick) " +
                $"bomb:{bomb.name} axisDistanceFromBomb:{axisDistanceFromBomb:F3} " +
                $"maxKickAxisDistance:{maxKickAxisDistance:F3} " +
                $"playerToBombDist:{playerToBombDist:F3} " +
                $"signedAxisOffset:{signedAxisOffset:F3} perpendicularOffset:{perpendicularOffset:F3}");
            return false;
        }

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"TryHandleBlockedHit bomb:{bomb.name} normalizedDir:{VecToStr(direction)} " +
            $"TryHandleBlockedHit bomb:{bomb.name} normalizedDir:{VecToStr(direction)} " +
            $"bombPos:{VecToStr(bombPos)} " +
            $"isSolid:{bomb.IsSolid} canBeKicked:{bomb.CanBeKicked} canBeKickedEarly:{bomb.CanBeKickedEarly} " +
            $"isBeingKicked:{bomb.IsBeingKicked} ownerIsMe:{ownerIsMe}");

        if (!bomb.IsSolid)
        {
            float minNonSolidKickAxisOffset = GetNonSolidKickMinCenterOffset();
            if (axisDistanceFromBomb < minNonSolidKickAxisOffset)
            {
                if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                    $"TryHandleBlockedHit -> false (too close to bomb center for non-solid kick) " +
                    $"bomb:{bomb.name} axisDistanceFromBomb:{axisDistanceFromBomb:F3} " +
                    $"minCenterOffset:{minNonSolidKickAxisOffset:F3} " +
                    $"playerToBombDist:{playerToBombDist:F3} " +
                    $"signedAxisOffset:{signedAxisOffset:F3} perpendicularOffset:{perpendicularOffset:F3}");
                return false;
            }

            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"EarlyKick check bomb:{bomb.name} hasPlantDir:{hasPlantDir} alreadyUnlocked:{earlyUnlocked} " +
                $"ownerPos:{VecToStr(ownerPos)} bombPos:{VecToStr(bombPos)} playerToBombDist:{playerToBombDist:F3} " +
                $"signedAxisOffset:{signedAxisOffset:F3} perpendicularOffset:{perpendicularOffset:F3} " +
                $"minCenterOffset:{minNonSolidKickAxisOffset:F3}",
                verbose: true);

            if (hasPlantDir)
            {
                float dot = Vector2.Dot(plantDir, direction);
                bool changedEnoughToUnlock = dot <= 0.1f;

                if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                    $"EarlyKick compare bomb:{bomb.name} plantDir:{VecToStr(plantDir)} " +
                    $"inputDir:{VecToStr(direction)} dot:{dot:F3} changedEnoughToUnlock:{changedEnoughToUnlock} " +
                    $"earlyUnlocked:{earlyUnlocked}",
                    verbose: false);

                if (!earlyUnlocked)
                {
                    if (changedEnoughToUnlock)
                    {
                        _bombEarlyKickUnlocked.Add(bomb);
                        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                            $"EarlyKick UNLOCKED bomb:{bomb.name} plantDir:{VecToStr(plantDir)} " +
                            $"inputDir:{VecToStr(direction)} dot:{dot:F3}");
                    }
                    else
                    {
                        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                            $"TryHandleBlockedHit -> false (early kick locked by direction) " +
                            $"bomb:{bomb.name} plantDir:{VecToStr(plantDir)} inputDir:{VecToStr(direction)} " +
                            $"dot:{dot:F3} changedEnoughToUnlock:{changedEnoughToUnlock}");
                        return false;
                    }
                }
                else
                {
                    if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                        $"EarlyKick already unlocked bomb:{bomb.name} " +
                        $"playerToBombDist:{playerToBombDist:F3} signedAxisOffset:{signedAxisOffset:F3} " +
                        $"perpendicularOffset:{perpendicularOffset:F3}",
                        verbose: true);
                }
            }
            else
            {
                if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                    $"TryHandleBlockedHit non-solid bomb without plant direction. " +
                    $"bomb:{bomb.name} -> proceeding without early-kick direction gate " +
                    $"playerToBombDist:{playerToBombDist:F3} signedAxisOffset:{signedAxisOffset:F3} " +
                    $"perpendicularOffset:{perpendicularOffset:F3}",
                    verbose: false);
            }
        }
        else
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"SolidKick check bomb:{bomb.name} ownerPos:{VecToStr(ownerPos)} bombPos:{VecToStr(bombPos)} " +
                $"playerToBombDist:{playerToBombDist:F3} signedAxisOffset:{signedAxisOffset:F3} " +
                $"perpendicularOffset:{perpendicularOffset:F3}",
                verbose: true);
        }

        // On a real owner tick, predict only the local presentation. The server
        // runs the same ability gates and remains the only caller of StartKick.
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally)
            return movement != null && movement.PredictLocally &&
                TryGetComponent<Assets.Scripts.Netcode.NetworkBombFx>(out var presenter) &&
                presenter.TryPredictKick(bomb, direction, tileSize);

        LayerMask bombObstacles = obstacleMask | LayerMask.GetMask("Enemy");

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"StartKick CALL bomb:{bomb.name} dir:{VecToStr(direction)} tileSize:{tileSize:F2} " +
            $"bombObstacles:{bombObstacles.value} destructibleTilesNull:{(bombController == null || bombController.destructibleTiles == null)} " +
            $"ownerPos:{VecToStr(ownerPos)} bombPos:{VecToStr(bombPos)} playerToBombDist:{playerToBombDist:F3} " +
            $"signedAxisOffset:{signedAxisOffset:F3} perpendicularOffset:{perpendicularOffset:F3}",
            verbose: true);

        bool kicked = bomb.StartKick(
            direction,
            tileSize,
            bombObstacles,
            bombController != null ? bombController.destructibleTiles : null,
            LayerMask.GetMask("Player", "Stage", "Bomb", "Enemy", "Louie"),
            0.60f,
            0.90f,
            false,
            GetComponent<Assets.Scripts.Netcode.NetworkBombFx>()
        );

        MotionDiagnosticProbe.KickResult(movement, bomb, kicked, playerToBombDist, signedAxisOffset, perpendicularOffset);

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"StartKick RESULT bomb:{bomb.name} kicked:{kicked} " +
            $"isSolidNow:{bomb.IsSolid} isBeingKickedNow:{bomb.IsBeingKicked} " +
            $"ownerPos:{VecToStr(ownerPos)} bombPos:{VecToStr(bombPos)} playerToBombDist:{playerToBombDist:F3}");

        if (!kicked)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"TryHandleBlockedHit -> false (StartKick returned false) bomb:{bomb.name}");
            return false;
        }

        kickedByMe.Add(bomb);
        _bombPlantDirection.Remove(bomb);
        _bombEarlyKickUnlocked.Remove(bomb);

        movement?.CancelBombReentryCentering();

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"Kick SUCCESS bomb:{bomb.name} kickedByMe:{kickedByMe.Count} " +
            $"plantDirCount:{_bombPlantDirection.Count} unlockedCount:{_bombEarlyKickUnlocked.Count} " +
            $"ownerPos:{VecToStr(ownerPos)} bombPos:{VecToStr(bombPos)} " +
            $"playerToBombDist:{playerToBombDist:F3} signedAxisOffset:{signedAxisOffset:F3} " +
            $"perpendicularOffset:{perpendicularOffset:F3}");

        var networkFx = GetComponent<Assets.Scripts.Netcode.NetworkBombFx>();
        if (Assets.Scripts.Netcode.NetSync.IsServer && networkFx != null && networkFx.isServer && networkFx.netId != 0)
        {
            PlayNetworkKickSound();
            networkFx.ServerEmitKickSound(bomb);
        }
        else PlayKick_InterruptPrevious(cachedKickClip, 1f);

        return true;
    }

    // Host: executa o chute pedido por um cliente-dono via
    // NetworkPlayerInput.CmdKickBomb. Espelha os parâmetros do StartKick do
    // caminho local; re-valida no host (não confia cegamente no cliente).
    public bool ServerExecuteKick(Bomb bomb, Vector2 direction, float tileSize, LayerMask obstacleMask)
    {
        if (!enabledAbility || bomb == null || direction == Vector2.zero)
            return false;
        if (bomb.IsBeingKicked || (!bomb.CanBeKicked && !bomb.CanBeKickedEarly))
            return false;

        LayerMask bombObstacles = obstacleMask | LayerMask.GetMask("Enemy");
        bool kicked = bomb.StartKick(
            direction,
            tileSize,
            bombObstacles,
            bombController != null ? bombController.destructibleTiles : null,
            LayerMask.GetMask("Player", "Stage", "Bomb", "Enemy", "Louie"),
            0.60f,
            0.90f,
            false);

        if (!kicked)
            return false;

        kickedByMe.Add(bomb);
        _bombPlantDirection.Remove(bomb);
        _bombEarlyKickUnlocked.Remove(bomb);
        return true;
    }

    private void StopKickedBombsNow()
    {
        if (kickedByMe.Count == 0)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick("StopKickedBombsNow skipped (kickedByMe empty)", verbose: true);
            return;
        }

        bool stoppedAny = false;

        var toRemove = ListPool<Bomb>.Get();

        foreach (var b in kickedByMe)
        {
            if (b == null)
            {
                if (GameplayLatencyDiagnostics.Enabled) LogBombKick("StopKickedBombsNow found null bomb in kickedByMe", verbose: true);
                toRemove.Add(b);
                continue;
            }

            if (!b.IsBeingKicked)
            {
                if (GameplayLatencyDiagnostics.Enabled) LogBombKick($"StopKickedBombsNow removing non-moving bomb:{b.name}", verbose: true);
                toRemove.Add(b);
                continue;
            }

            if (GameplayLatencyDiagnostics.Enabled) LogBombKick($"StopKickedBombsNow stopping bomb:{b.name}");
            b.StopKickAndSnapToGrid(movement != null ? movement.tileSize : 1f);
            stoppedAny = true;
            toRemove.Add(b);
        }

        for (int i = 0; i < toRemove.Count; i++)
            kickedByMe.Remove(toRemove[i]);

        ListPool<Bomb>.Release(toRemove);

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick($"StopKickedBombsNow finished stoppedAny:{stoppedAny} remaining:{kickedByMe.Count}");

        if (stoppedAny)
            PlayKickStop_InterruptPrevious(cachedKickStopClip, 1f);
    }

    public void RegisterExternallyKickedBomb(Bomb bomb, bool playSfx = false)
    {
        if (!enabledAbility || bomb == null || bomb.HasExploded)
            return;

        kickedByMe.Add(bomb);
        _bombPlantDirection.Remove(bomb);
        _bombEarlyKickUnlocked.Remove(bomb);
        movement?.CancelBombReentryCentering();

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick($"RegisterExternallyKickedBomb bomb:{bomb.name} kickedByMe:{kickedByMe.Count}");

        if (playSfx)
            PlayKick_InterruptPrevious(cachedKickClip, 1f);
    }

    public bool CanConvertKickToPunch(Bomb bomb)
    {
        return enabledAbility &&
               bomb != null &&
               kickedByMe.Contains(bomb) &&
               bomb.IsBeingKicked &&
               !bomb.HasExploded;
    }

    public bool TryConvertKickToPunch(Bomb bomb)
    {
        if (!CanConvertKickToPunch(bomb))
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"TryConvertKickToPunch -> false bomb:{(bomb != null ? bomb.name : "null")} " +
                $"enabled:{enabledAbility} tracked:{(bomb != null && kickedByMe.Contains(bomb))} " +
                $"beingKicked:{(bomb != null && bomb.IsBeingKicked)} exploded:{(bomb != null && bomb.HasExploded)}",
                verbose: true);
            return false;
        }

        float snapTileSize = movement != null ? movement.tileSize : 1f;

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"TryConvertKickToPunch stopping kicked bomb:{bomb.name} snapTileSize:{snapTileSize:F2}",
            verbose: false);

        bomb.StopKickAndSnapToGrid(snapTileSize);
        kickedByMe.Remove(bomb);

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"TryConvertKickToPunch success bomb:{bomb.name} remainingKickedByMe:{kickedByMe.Count}",
            verbose: false);

        return true;
    }

    private void PruneKickedSet()
    {
        if (kickedByMe.Count > 0)
        {
            var toRemove = ListPool<Bomb>.Get();

            foreach (var b in kickedByMe)
            {
                if (b == null || !b.IsBeingKicked)
                    toRemove.Add(b);
            }

            if (toRemove.Count > 0)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    var bomb = toRemove[i];
                    if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                        $"PruneKickedSet removing bomb:{(bomb != null ? bomb.name : "null")} " +
                        $"reason:{(bomb == null ? "null" : "not being kicked")}",
                        verbose: true);
                    kickedByMe.Remove(bomb);
                }
            }

            ListPool<Bomb>.Release(toRemove);
        }

        var deadBombs = ListPool<Bomb>.Get();

        foreach (var b in _bombPlantDirection.Keys)
        {
            if (b == null || b.HasExploded || b.IsSolid || b.IsBeingKicked)
                deadBombs.Add(b);
        }

        if (deadBombs.Count > 0)
        {
            for (int i = 0; i < deadBombs.Count; i++)
            {
                var bomb = deadBombs[i];
                if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                    $"PruneKickedSet clearing early-kick tracking bomb:{(bomb != null ? bomb.name : "null")} " +
                    $"null:{(bomb == null)} exploded:{(bomb != null && bomb.HasExploded)} " +
                    $"solid:{(bomb != null && bomb.IsSolid)} beingKicked:{(bomb != null && bomb.IsBeingKicked)}",
                    verbose: true);

                _bombPlantDirection.Remove(bomb);
                _bombEarlyKickUnlocked.Remove(bomb);
            }
        }

        ListPool<Bomb>.Release(deadBombs);
    }

    public void PlayNetworkKickSound() => PlayKick_InterruptPrevious(cachedKickClip, 1f, localOnly: true);

    private void PlayKick_InterruptPrevious(AudioClip clip, float volume, bool localOnly = false)
    {
        if (audioSource == null || clip == null)
            return;

        lock (kickSfxGate)
        {
            if (kickSfxOwner != null && kickSfxOwner != audioSource)
                kickSfxOwner.Stop();

            kickSfxOwner = audioSource;
            audioSource.Stop();
            if (localOnly) audioSource.PlayOneShot(clip, GameAudioSettings.ApplySfxVolume(volume));
            else GameAudioSettings.PlaySfx(audioSource, clip, volume);
        }
    }

    private void PlayKickStop_InterruptPrevious(AudioClip clip, float volume)
    {
        if (audioSource == null || clip == null)
            return;

        lock (kickSfxGate)
        {
            if (kickSfxOwner != null && kickSfxOwner != audioSource)
                kickSfxOwner.Stop();

            kickSfxOwner = audioSource;
            audioSource.Stop();
            GameAudioSettings.PlaySfx(audioSource, clip, volume);
        }
    }

    private static class ListPool<T>
    {
        private static readonly Stack<List<T>> pool = new();

        public static List<T> Get()
        {
            if (pool.Count > 0)
            {
                var l = pool.Pop();
                l.Clear();
                return l;
            }
            return new List<T>(8);
        }

        public static void Release(List<T> list)
        {
            if (list == null) return;
            list.Clear();
            pool.Push(list);
        }
    }

    public void NotifyBombPlanted(Bomb bomb, Vector2 movementDirectionAtPlant)
    {
        if (bomb == null)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick("NotifyBombPlanted skipped (bomb null)");
            return;
        }

        Vector2 originalDirection = movementDirectionAtPlant;

        if (movementDirectionAtPlant == Vector2.zero)
        {
            if (movement != null && movement.FacingDirection != Vector2.zero)
                movementDirectionAtPlant = movement.FacingDirection.normalized;
            else
                movementDirectionAtPlant = Vector2.down;
        }
        else
        {
            movementDirectionAtPlant = movementDirectionAtPlant.normalized;
        }

        _bombPlantDirection[bomb] = movementDirectionAtPlant;
        _bombEarlyKickUnlocked.Remove(bomb);

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"NotifyBombPlanted bomb:{bomb.name} bombPos:{VecToStr(bomb.GetLogicalPosition())} " +
            $"originalDir:{VecToStr(originalDirection)} storedDir:{VecToStr(movementDirectionAtPlant)} " +
            $"lastOwnerDirKept:{VecToStr(_lastOwnerDirection)} " +
            $"plantDirCount:{_bombPlantDirection.Count} unlockedCount:{_bombEarlyKickUnlocked.Count}");
    }

    public void NotifyOwnerDirectionChanged(Vector2 newDirection)
    {
        if (newDirection == Vector2.zero)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick("NotifyOwnerDirectionChanged skipped (zero direction)", verbose: true);
            return;
        }

        newDirection = newDirection.normalized;

        if (_lastOwnerDirection == newDirection)
        {
            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"NotifyOwnerDirectionChanged skipped (same direction) dir:{VecToStr(newDirection)} " +
                $"trackedBombs:{_bombPlantDirection.Count}",
                verbose: true);
            return;
        }

        Vector2 previousDirection = _lastOwnerDirection;
        _lastOwnerDirection = newDirection;

        if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
            $"NotifyOwnerDirectionChanged prev:{VecToStr(previousDirection)} new:{VecToStr(newDirection)} " +
            $"trackedBombs:{_bombPlantDirection.Count}",
            verbose: true);

        if (_bombPlantDirection.Count == 0)
            return;

        var bombsToUnlock = ListPool<Bomb>.Get();

        foreach (var kv in _bombPlantDirection)
        {
            var bomb = kv.Key;
            var plantDir = kv.Value.normalized;

            if (bomb == null || bomb.HasExploded || bomb.IsSolid || bomb.IsBeingKicked)
            {
                if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                    $"NotifyOwnerDirectionChanged skip tracked bomb:{(bomb != null ? bomb.name : "null")} " +
                    $"null:{(bomb == null)} exploded:{(bomb != null && bomb.HasExploded)} " +
                    $"solid:{(bomb != null && bomb.IsSolid)} beingKicked:{(bomb != null && bomb.IsBeingKicked)}",
                    verbose: true);
                continue;
            }

            Vector2 ownerPos = movement != null
                ? (Vector2)movement.transform.position
                : (Vector2)transform.position;

            Vector2 bombPos = bomb.GetLogicalPosition();
            Vector2 delta = ownerPos - bombPos;

            float playerToBombDist = Vector2.Distance(ownerPos, bombPos);
            float signedAxisOffset =
                Mathf.Abs(newDirection.x) > 0.01f
                    ? delta.x * Mathf.Sign(newDirection.x)
                    : delta.y * Mathf.Sign(newDirection.y);

            float perpendicularOffset =
                Mathf.Abs(newDirection.x) > 0.01f
                    ? Mathf.Abs(delta.y)
                    : Mathf.Abs(delta.x);

            float dot = Vector2.Dot(plantDir, newDirection);
            bool changedEnoughToUnlock = dot <= 0.1f;

            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"NotifyOwnerDirectionChanged compare bomb:{bomb.name} " +
                $"plantDir:{VecToStr(plantDir)} newDir:{VecToStr(newDirection)} dot:{dot:F3} " +
                $"changedEnoughToUnlock:{changedEnoughToUnlock} " +
                $"bombPos:{VecToStr(bombPos)} ownerPos:{VecToStr(ownerPos)} " +
                $"playerToBombDist:{playerToBombDist:F3} signedAxisOffset:{signedAxisOffset:F3} " +
                $"perpendicularOffset:{perpendicularOffset:F3} alreadyUnlocked:{_bombEarlyKickUnlocked.Contains(bomb)}",
                verbose: true);

            if (changedEnoughToUnlock)
                bombsToUnlock.Add(bomb);
        }

        for (int i = 0; i < bombsToUnlock.Count; i++)
        {
            _bombEarlyKickUnlocked.Add(bombsToUnlock[i]);

            Vector2 bombPos = bombsToUnlock[i] != null
                ? bombsToUnlock[i].GetLogicalPosition()
                : Vector2.zero;

            if (GameplayLatencyDiagnostics.Enabled) LogBombKick(
                $"NotifyOwnerDirectionChanged UNLOCK early kick bomb:{bombsToUnlock[i].name} " +
                $"ownerLastDirNow:{VecToStr(_lastOwnerDirection)} bombPos:{VecToStr(bombPos)}");
        }

        ListPool<Bomb>.Release(bombsToUnlock);
    }

    private void LogBombKick(string message, bool verbose = false)
    {
        MotionDiagnosticProbe.KickDetail(movement, message, verbose);
    }
}
