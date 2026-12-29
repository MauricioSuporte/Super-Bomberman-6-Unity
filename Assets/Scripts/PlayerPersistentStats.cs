using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class PlayerPersistentStats
{
    static bool sessionBooted;

    public const int MaxBombAmount = 9;
    public const int MaxExplosionRadius = 9;
    public const int SpeedStep = 32;
    public const int BaseSpeedNormal = 224;
    public const int MaxSpeedUps = 8;
    public const int MaxSpeedInternal = BaseSpeedNormal + (MaxSpeedUps * SpeedStep);
    public const int MinSpeedInternal = BaseSpeedNormal;
    public const int SpeedDivisor = 64;
    const int MinimumDroppedBombAmount = 1;
    const int MinimumDroppedExplosionRadius = 2;
    const int MinimumDroppedSpeedLevel = 2;

    public sealed class PlayerState
    {
        public int Life = 1;
        public int BombAmount = 1;
        public int ExplosionRadius = 1;
        public int SpeedInternal = BaseSpeedNormal;
        public bool CanKickBombs = false;
        public bool CanPunchBombs = false;
        public bool HasPowerGlove = false;
        public bool HasLineBomb = false;
        public bool CanPassBombs = false;
        public bool CanPassDestructibles = false;
        public bool HasPierceBombs = false;
        public bool HasControlBombs = false;
        public bool HasPowerBomb = false;
        public bool HasRubberBombs = false;
        public bool HasMagnetBomb = false;
        public bool HasSearchBomb = false;
        public bool HasCherryBomb = false;
        public bool HasFullFire = false;

        public MountedType MountedLouie = MountedType.None;
        public BomberCharacter Character = BomberCharacter.Bomberman;
        public BomberSkin Skin = BomberSkin.Palette1;

        public readonly List<ItemType> QueuedEggs = new(8);

        public PlayerState()
        {
            QueuedEggs.Clear();
        }
    }

    static readonly PlayerState[] _p = new PlayerState[6]
    {
        new(),
        new(),
        new(),
        new(),
        new(),
        new()
    };

    static readonly PlayerState[] _stage = new PlayerState[6]
    {
        new(),
        new(),
        new(),
        new(),
        new(),
        new()
    };

    static bool stageActive;

    public static PlayerState Get(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);
        return _p[playerId - 1];
    }

    public static void EnsureSessionBooted()
    {
        if (sessionBooted)
            return;

        SaveSystem.Reload();
        LoadSelections();
        sessionBooted = true;
    }

    static void LoadSelections()
    {
        for (int i = 1; i <= 6; i++)
        {
            LoadSelectedCharacterInternal(i);
            LoadSelectedSkinInternal(i);
            ClampSelectedSkinIfLocked(i);
        }
    }

    // The Roguelike mode has characters that may still be locked everywhere else.
    public static void RestoreSelections()
    {
        if (sessionBooted && !SaveSystem.HasOnlineBattleSettings) LoadSelections();
    }

    public static void BootSession()
    {
        sessionBooted = false;
        EnsureSessionBooted();
    }

    public static void SaveSelectedSkin(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);

        var s = Get(playerId);
        s.Character = NormalizeCharacter(s.Character);
        s.Skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(
            s.Character,
            UnlockProgress.ClampToUnlocked(s.Skin, GetDefaultSkinForPlayer(playerId)));

        switch (playerId)
        {
            case 1: SaveSystem.BattleConfigurationData.player1SelectedSkin = (int)s.Skin; break;
            case 2: SaveSystem.BattleConfigurationData.player2SelectedSkin = (int)s.Skin; break;
            case 3: SaveSystem.BattleConfigurationData.player3SelectedSkin = (int)s.Skin; break;
            case 4: SaveSystem.BattleConfigurationData.player4SelectedSkin = (int)s.Skin; break;
            case 5: SaveSystem.BattleConfigurationData.player5SelectedSkin = (int)s.Skin; break;
            case 6: SaveSystem.BattleConfigurationData.player6SelectedSkin = (int)s.Skin; break;
        }

        switch (playerId)
        {
            case 1: SaveSystem.BattleConfigurationData.player1SelectedCharacter = (int)s.Character; break;
            case 2: SaveSystem.BattleConfigurationData.player2SelectedCharacter = (int)s.Character; break;
            case 3: SaveSystem.BattleConfigurationData.player3SelectedCharacter = (int)s.Character; break;
            case 4: SaveSystem.BattleConfigurationData.player4SelectedCharacter = (int)s.Character; break;
            case 5: SaveSystem.BattleConfigurationData.player5SelectedCharacter = (int)s.Character; break;
            case 6: SaveSystem.BattleConfigurationData.player6SelectedCharacter = (int)s.Character; break;
        }

        if (!SaveSystem.HasOnlineBattleSettings) SaveSystem.Save();
    }

    static void LoadSelectedCharacterInternal(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);

        var s = Get(playerId);

        int raw = playerId switch
        {
            1 => SaveSystem.BattleConfigurationData.player1SelectedCharacter,
            2 => SaveSystem.BattleConfigurationData.player2SelectedCharacter,
            3 => SaveSystem.BattleConfigurationData.player3SelectedCharacter,
            4 => SaveSystem.BattleConfigurationData.player4SelectedCharacter,
            5 => SaveSystem.BattleConfigurationData.player5SelectedCharacter,
            6 => SaveSystem.BattleConfigurationData.player6SelectedCharacter,
            _ => (int)BomberCharacter.Bomberman
        };

        s.Character = NormalizeCharacter((BomberCharacter)raw);
    }

    static void LoadSelectedSkinInternal(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);

        var s = Get(playerId);

        int raw = playerId switch
        {
            1 => SaveSystem.BattleConfigurationData.player1SelectedSkin,
            2 => SaveSystem.BattleConfigurationData.player2SelectedSkin,
            3 => SaveSystem.BattleConfigurationData.player3SelectedSkin,
            4 => SaveSystem.BattleConfigurationData.player4SelectedSkin,
            5 => SaveSystem.BattleConfigurationData.player5SelectedSkin,
            6 => SaveSystem.BattleConfigurationData.player6SelectedSkin,
            _ => (int)GetDefaultSkinForPlayer(playerId)
        };

        if (!System.Enum.IsDefined(typeof(BomberSkin), raw) &&
            !BomberSkinResourceCatalog.IsGeneratedSkin(s.Character, (BomberSkin)raw))
            raw = (int)GetDefaultSkinForPlayer(playerId);

        s.Skin = (BomberSkin)raw;
        s.Skin = BomberSkinResourceCatalog.NormalizeGeneratedSkin(
            s.Character,
            UnlockProgress.ClampToUnlocked(s.Skin, GetDefaultSkinForPlayer(playerId)));
    }

    public static void ClampSelectedSkinIfLocked(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);
        var s = Get(playerId);
        BomberSkin clamped = BomberSkinResourceCatalog.NormalizeGeneratedSkin(
            s.Character,
            UnlockProgress.ClampToUnlocked(s.Skin, GetDefaultSkinForPlayer(playerId)));

        if (s.Skin != clamped)
        {
            s.Skin = clamped;
            SaveSelectedSkin(playerId);
        }
    }

    public static void ResetToDefaultsAll()
    {
        for (int i = 1; i <= 6; i++)
            ResetToDefaults(i);

        sessionBooted = true;
    }

    public static void ResetToDefaults(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);
        var s = Get(playerId);

        s.BombAmount = 1;
        s.ExplosionRadius = 1;
        s.SpeedInternal = BaseSpeedNormal;

        s.Life = 1;

        s.CanKickBombs = false;
        s.CanPunchBombs = false;
        s.HasPowerGlove = false;
        s.HasLineBomb = false;
        s.CanPassBombs = false;
        s.CanPassDestructibles = false;
        s.HasPierceBombs = false;
        s.HasControlBombs = false;
        s.HasPowerBomb = false;
        s.HasRubberBombs = false;
        s.HasMagnetBomb = false;
        s.HasSearchBomb = false;
        s.HasCherryBomb = false;
        s.HasFullFire = false;

        s.MountedLouie = MountedType.None;
        s.QueuedEggs.Clear();

        s.Character = BomberCharacter.Bomberman;
        s.Skin = UnlockProgress.GetFallbackUnlockedSkin(GetDefaultSkinForPlayer(playerId));
        SaveSelectedSkin(playerId);
    }

    static void ResetGameplayDefaultsPreservingSelection(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);
        var s = Get(playerId);
        BomberCharacter selectedCharacter = s.Character;
        BomberSkin selectedSkin = s.Skin;

        s.BombAmount = 1;
        s.ExplosionRadius = 1;
        s.SpeedInternal = BaseSpeedNormal;

        s.Life = 1;

        s.CanKickBombs = false;
        s.CanPunchBombs = false;
        s.HasPowerGlove = false;
        s.HasLineBomb = false;
        s.CanPassBombs = false;
        s.CanPassDestructibles = false;
        s.HasPierceBombs = false;
        s.HasControlBombs = false;
        s.HasPowerBomb = false;
        s.HasRubberBombs = false;
        s.HasMagnetBomb = false;
        s.HasSearchBomb = false;
        s.HasCherryBomb = false;
        s.HasFullFire = false;

        s.MountedLouie = MountedType.None;
        s.QueuedEggs.Clear();

        s.Character = selectedCharacter;
        s.Skin = selectedSkin;
    }

    public static BomberSkin GetDefaultSkinForPlayer(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);

        return playerId switch
        {
            1 => BomberSkin.Palette1,
            2 => BomberSkin.Palette2,
            3 => BomberSkin.Palette3,
            4 => BomberSkin.Palette4,
            5 => BomberSkin.Palette5,
            6 => BomberSkin.Palette17,
            _ => BomberSkin.Palette1
        };
    }

    static void ResetTemporaryPowerups(PlayerState s)
    {
        if (s == null)
            return;

        s.CanKickBombs = false;
        s.CanPunchBombs = false;
        s.HasPowerGlove = false;
        s.HasLineBomb = false;
        s.CanPassBombs = false;
        s.CanPassDestructibles = false;

        s.HasPierceBombs = false;
        s.HasControlBombs = false;
        s.HasPowerBomb = false;
        s.HasRubberBombs = false;
        s.HasMagnetBomb = false;
        s.HasSearchBomb = false;
        s.HasCherryBomb = false;
        s.HasFullFire = false;

        s.MountedLouie = MountedType.None;
        s.QueuedEggs?.Clear();
    }

    public static void ResetTemporaryPowerups(int playerId)
    {
        var s = Get(playerId);
        ResetTemporaryPowerups(s);
    }

    public static void StageResetTemporaryPowerupsOnDeath(int playerId)
    {
        if (QuickRooms.Active) return; // Who falls comes back in the next room as they entered this one.
        playerId = Mathf.Clamp(playerId, 1, 6);

        BeginStage();

        var sStage = _stage[playerId - 1];
        ResetTemporaryPowerups(sStage);
        sStage.Life = 1;

        var sBase = Get(playerId);
        ResetTemporaryPowerups(sBase);
        sBase.Life = 1;
    }

    public static float InternalSpeedToTilesPerSecond(int internalSpeed)
        => internalSpeed / (float)SpeedDivisor;

    public static int ClampSpeedInternal(int internalSpeed)
        => Mathf.Clamp(internalSpeed, RogueRun.Active ? MinSpeedInternal - 2 * SpeedStep : MinSpeedInternal, MaxSpeedInternal); // Some deals of the roguelike cost speed.

    public static int SpeedLevelToInternal(int speedLevel)
    {
        int clampedLevel = Mathf.Clamp(speedLevel, 1, MaxSpeedUps + 1);
        return ClampSpeedInternal(MinSpeedInternal + ((clampedLevel - 1) * SpeedStep));
    }

    public static int SpeedInternalToLevel(int speedInternal)
    {
        int clampedSpeed = ClampSpeedInternal(speedInternal);
        int diff = clampedSpeed - MinSpeedInternal;
        int steps = diff / SpeedStep;
        return Mathf.Clamp(steps + 1, 1, MaxSpeedUps + 1);
    }

    static int GetPlayerIdFrom(Component c)
    {
        if (c == null) return 1;

        if (c.TryGetComponent<PlayerIdentity>(out var id))
            return Mathf.Clamp(id.playerId, 1, 6);

        var parentId = c.GetComponentInParent<PlayerIdentity>(true);
        if (parentId != null)
            return Mathf.Clamp(parentId.playerId, 1, 6);

        return 1;
    }

    static MountEggQueue GetOrCreateEggQueue(GameObject playerGo, MovementController movement)
    {
        if (playerGo == null)
            return null;

        if (!playerGo.TryGetComponent<MountEggQueue>(out var q) || q == null)
            q = playerGo.AddComponent<MountEggQueue>();

        if (movement != null)
            q.BindOwner(movement);

        return q;
    }

    static void ApplyRuntimeAbilitiesPreservingStageState(
        MovementController movement,
        PlayerState s,
        AbilitySystem abilitySystem)
    {
        bool runtimeKick = false;
        bool runtimePunch = false;
        bool runtimeGlove = false;
        bool runtimeBombPass = false;
        bool runtimeDestructiblePass = false;
        bool runtimeFullFire = false;

        bool runtimePierce = false;
        bool runtimeControl = false;
        bool runtimePower = false;
        bool runtimeRubber = false;
        bool runtimeMagnet = false;
        bool runtimeSearch = false;
        bool runtimeCherry = false;

        if (abilitySystem != null)
        {
            var kick = abilitySystem.Get<BombKickAbility>(BombKickAbility.AbilityId);
            runtimeKick = kick != null && kick.IsEnabled;

            var punch = abilitySystem.Get<BombPunchAbility>(BombPunchAbility.AbilityId);
            runtimePunch = punch != null && punch.IsEnabled;

            var glove = abilitySystem.Get<PowerGloveAbility>(PowerGloveAbility.AbilityId);
            runtimeGlove = glove != null && glove.IsEnabled;

            var passBomb = abilitySystem.Get<BombPassAbility>(BombPassAbility.AbilityId);
            runtimeBombPass = passBomb != null && passBomb.IsEnabled;

            var passDestructibles = abilitySystem.Get<DestructiblePassAbility>(DestructiblePassAbility.AbilityId);
            runtimeDestructiblePass = passDestructibles != null && passDestructibles.IsEnabled;

            var fullFire = abilitySystem.Get<FullFireAbility>(FullFireAbility.AbilityId);
            runtimeFullFire = fullFire != null && fullFire.IsEnabled;

            var pierce = abilitySystem.Get<PierceBombAbility>(PierceBombAbility.AbilityId);
            runtimePierce = pierce != null && pierce.IsEnabled;

            var control = abilitySystem.Get<ControlBombAbility>(ControlBombAbility.AbilityId);
            runtimeControl = control != null && control.IsEnabled;

            var power = abilitySystem.Get<PowerBombAbility>(PowerBombAbility.AbilityId);
            runtimePower = power != null && power.IsEnabled;

            var rubber = abilitySystem.Get<RubberBombAbility>(RubberBombAbility.AbilityId);
            runtimeRubber = rubber != null && rubber.IsEnabled;

            var magnet = abilitySystem.Get<MagnetBombAbility>(MagnetBombAbility.AbilityId);
            runtimeMagnet = magnet != null && magnet.IsEnabled;
            runtimeSearch = abilitySystem.IsEnabled(SearchBombAbility.AbilityId);
            runtimeCherry = abilitySystem.IsEnabled(CherryBombAbility.AbilityId);
        }

        if (runtimeKick)
        {
            s.CanKickBombs = true;
            s.CanPassBombs = false;
        }
        else if (runtimeBombPass)
        {
            s.CanPassBombs = true;
            s.CanKickBombs = false;
        }

        if (runtimePunch)
            PersistPunchAbility(movement, s, abilitySystem);

        if (runtimeGlove)
        {
            s.HasPowerGlove = true;
            s.HasLineBomb = false;
        }
        else if (abilitySystem != null && abilitySystem.IsEnabled(LineBombAbility.AbilityId))
        {
            s.HasLineBomb = true;
            s.HasPowerGlove = false;
        }

        if (runtimeDestructiblePass)
            s.CanPassDestructibles = true;

        if (runtimeFullFire)
            s.HasFullFire = true;

        if (runtimeMagnet)
            s.HasMagnetBomb = true;
        if (runtimeSearch)
        {
            s.HasSearchBomb = true;
            s.HasCherryBomb = false;
            s.HasMagnetBomb = false;
            s.HasControlBombs = false;
            s.HasPierceBombs = false;
            s.HasPowerBomb = false;
            s.HasRubberBombs = false;
        }
        else if (runtimeMagnet || runtimeControl || runtimePierce || runtimePower || runtimeRubber)
            s.HasSearchBomb = false;
            s.HasCherryBomb = false;

        if (runtimeCherry) TakeCherryBomb(s);

        if (runtimeControl)
        {
            s.HasControlBombs = true;
            s.HasPierceBombs = false;
            s.HasPowerBomb = false;
            s.HasRubberBombs = false;
        }
        else if (runtimePierce)
        {
            s.HasPierceBombs = true;
            s.HasControlBombs = false;
            s.HasPowerBomb = false;
            s.HasRubberBombs = false;
        }
        else if (runtimePower)
        {
            s.HasPowerBomb = true;
            s.HasControlBombs = false;
            s.HasPierceBombs = false;
            s.HasRubberBombs = false;
        }
        else if (runtimeRubber)
        {
            s.HasRubberBombs = true;
            s.HasControlBombs = false;
            s.HasPierceBombs = false;
            s.HasPowerBomb = false;
        }
    }

    // A bomber has one kind of bomb at a time.
    static void TakeCherryBomb(PlayerState s)
    {
        s.HasPierceBombs = s.HasControlBombs = s.HasPowerBomb = s.HasRubberBombs = s.HasMagnetBomb = s.HasSearchBomb = false;
        s.HasCherryBomb = true;
    }

    public static void SyncBattleModeComAbilityScripts(GameObject playerGo, int playerId)
    {
        if (playerGo == null)
            return;

        playerId = Mathf.Clamp(playerId, 1, 6);
        var s = GetRuntime(playerId);

        if (s.CanKickBombs)
            EnsureBattleModeComKickBombAbility(playerGo, playerId);
        else
            RemoveBattleModeComKickBombAbility(playerGo);

        if (s.CanPunchBombs)
            EnsureBattleModeComAbility<BattleModeComPunchBombAbility>(playerGo, playerId);
        else
            RemoveBattleModeComAbility<BattleModeComPunchBombAbility>(playerGo);

        if (s.HasPowerGlove && !s.HasLineBomb)
            EnsureBattleModeComAbility<BattleModeComPowerGloveAbility>(playerGo, playerId);
        else
            RemoveBattleModeComAbility<BattleModeComPowerGloveAbility>(playerGo);

        bool hasPurpleLine = playerGo.TryGetComponent<AbilitySystem>(out var abilities) &&
            abilities.IsEnabled(PurpleLouieBombLineAbility.AbilityId);
        if (s.HasLineBomb || hasPurpleLine)
            EnsureBattleModeComAbility<BattleModeComPurpleLouieBombLineAbility>(playerGo, playerId);
        else
            RemoveBattleModeComAbility<BattleModeComPurpleLouieBombLineAbility>(playerGo);
    }

    static void EnsureBattleModeComKickBombAbility(GameObject playerGo, int playerId)
    {
        if (playerGo == null)
            return;

        if (SaveSystem.GetBattleModePlayerControlMode(playerId) != BattleModePlayerControlMode.Com)
        {
            RemoveBattleModeComKickBombAbility(playerGo);
            return;
        }

        if (!playerGo.TryGetComponent<BattleModeComKickBombAbility>(out _))
            playerGo.AddComponent<BattleModeComKickBombAbility>();
    }

    static void RemoveBattleModeComKickBombAbility(GameObject playerGo)
    {
        if (playerGo == null)
            return;

        var abilities = playerGo.GetComponents<BattleModeComKickBombAbility>();
        for (int i = 0; i < abilities.Length; i++)
        {
            BattleModeComKickBombAbility ability = abilities[i];
            if (ability != null &&
                ability.GetType() == typeof(BattleModeComKickBombAbility))
            {
                Object.Destroy(ability);
            }
        }
    }

    static void EnsureBattleModeComAbility<T>(GameObject playerGo, int playerId)
        where T : MonoBehaviour
    {
        if (playerGo == null)
            return;

        if (SaveSystem.GetBattleModePlayerControlMode(playerId) != BattleModePlayerControlMode.Com)
        {
            RemoveBattleModeComAbility<T>(playerGo);
            return;
        }

        if (!playerGo.TryGetComponent<T>(out _))
            playerGo.AddComponent<T>();
    }

    static void RemoveBattleModeComAbility<T>(GameObject playerGo)
        where T : MonoBehaviour
    {
        if (playerGo == null)
            return;

        T ability = playerGo.GetComponent<T>();
        if (ability != null)
        {
            ability.enabled = false;
            Object.Destroy(ability);
        }
    }

    public static void LoadInto(int playerId, MovementController movement, BombController bomb)
    {
        var s = Get(playerId);

        if (s.CanKickBombs && s.CanPassBombs)
            s.CanPassBombs = false;

        s.BombAmount = Mathf.Min(s.BombAmount, MaxBombAmount);
        s.ExplosionRadius = ResolveSceneExplosionRadius(s.ExplosionRadius, SceneManager.GetActiveScene().name, BossRushSession.IsActive, SaveSystem.ActiveSlot);

        s.SpeedInternal = ClampSpeedInternal(s.SpeedInternal);
        s.Life = Mathf.Max(1, s.Life);
        s.Character = NormalizeCharacter(s.Character);
        // The rival of an adventure wears what its author chose, unlocked here or not.
        s.Skin = SaveSystem.HasOnlineBattleSettings || AdventureSession.IsBoss(playerId)
            ? BomberSkinResourceCatalog.NormalizeGeneratedSkin(s.Character, s.Skin)
            : UnlockProgress.ClampToUnlocked(s.Skin);

        if (movement != null)
            movement.ApplySpeedInternal(s.SpeedInternal);

        if (bomb != null)
        {
            bomb.SetPlayerId(playerId);
            bomb.bombAmout = s.BombAmount;
            bomb.explosionRadius = s.ExplosionRadius;
        }

        if (movement != null && movement.CompareTag("Player"))
        {
            if (movement.TryGetComponent<CharacterHealth>(out var health))
                health.life = Mathf.Max(1, s.Life);

            if (!movement.TryGetComponent<AbilitySystem>(out var abilitySystem))
                abilitySystem = movement.gameObject.AddComponent<AbilitySystem>();

            abilitySystem.RebuildCache();

            if (s.CanKickBombs)
            {
                abilitySystem.Enable(BombKickAbility.AbilityId);
                EnsureBattleModeComKickBombAbility(movement.gameObject, playerId);
            }
            else
            {
                abilitySystem.Disable(BombKickAbility.AbilityId);
                RemoveBattleModeComKickBombAbility(movement.gameObject);
            }

            bool shouldEnablePunch =
                s.CanPunchBombs ||
                s.MountedLouie == MountedType.Blue;

            if (shouldEnablePunch) abilitySystem.Enable(BombPunchAbility.AbilityId);
            else abilitySystem.Disable(BombPunchAbility.AbilityId);

            if (s.HasPowerGlove) abilitySystem.Enable(PowerGloveAbility.AbilityId);
            else abilitySystem.Disable(PowerGloveAbility.AbilityId);

            if (s.HasLineBomb) abilitySystem.Enable(LineBombAbility.AbilityId);
            else abilitySystem.Disable(LineBombAbility.AbilityId);

            if (s.HasFullFire) abilitySystem.Enable(FullFireAbility.AbilityId);
            else abilitySystem.Disable(FullFireAbility.AbilityId);

            if (s.HasMagnetBomb) abilitySystem.Enable(MagnetBombAbility.AbilityId);
            else abilitySystem.Disable(MagnetBombAbility.AbilityId);

            if (s.HasSearchBomb) abilitySystem.Enable(SearchBombAbility.AbilityId);
            else abilitySystem.Disable(SearchBombAbility.AbilityId);

            if (s.HasCherryBomb) abilitySystem.Enable(CherryBombAbility.AbilityId);
            else abilitySystem.Disable(CherryBombAbility.AbilityId);

            if (s.CanPassBombs) abilitySystem.Enable(BombPassAbility.AbilityId);
            else abilitySystem.Disable(BombPassAbility.AbilityId);

            if (s.CanPassDestructibles) abilitySystem.Enable(DestructiblePassAbility.AbilityId);
            else abilitySystem.Disable(DestructiblePassAbility.AbilityId);

            if (s.HasControlBombs)
            {
                abilitySystem.Enable(ControlBombAbility.AbilityId);
                abilitySystem.Disable(PierceBombAbility.AbilityId);
                abilitySystem.Disable(PowerBombAbility.AbilityId);
                abilitySystem.Disable(RubberBombAbility.AbilityId);
            }
            else if (s.HasPierceBombs)
            {
                abilitySystem.Enable(PierceBombAbility.AbilityId);
                abilitySystem.Disable(ControlBombAbility.AbilityId);
                abilitySystem.Disable(PowerBombAbility.AbilityId);
                abilitySystem.Disable(RubberBombAbility.AbilityId);
            }
            else if (s.HasPowerBomb)
            {
                abilitySystem.Enable(PowerBombAbility.AbilityId);
                abilitySystem.Disable(ControlBombAbility.AbilityId);
                abilitySystem.Disable(PierceBombAbility.AbilityId);
                abilitySystem.Disable(RubberBombAbility.AbilityId);
            }
            else if (s.HasRubberBombs)
            {
                abilitySystem.Enable(RubberBombAbility.AbilityId);
                abilitySystem.Disable(ControlBombAbility.AbilityId);
                abilitySystem.Disable(PierceBombAbility.AbilityId);
                abilitySystem.Disable(PowerBombAbility.AbilityId);
            }
            else
            {
                abilitySystem.Disable(PierceBombAbility.AbilityId);
                abilitySystem.Disable(ControlBombAbility.AbilityId);
                abilitySystem.Disable(PowerBombAbility.AbilityId);
                abilitySystem.Disable(RubberBombAbility.AbilityId);
            }

            if (movement.TryGetComponent<PlayerMountCompanion>(out var louieCompanion))
            {
                switch (s.MountedLouie)
                {
                    case MountedType.Blue: louieCompanion.RestoreMountedBlueLouie(); break;
                    case MountedType.Black: louieCompanion.RestoreMountedBlackLouie(); break;
                    case MountedType.Purple: louieCompanion.RestoreMountedPurpleLouie(); break;
                    case MountedType.Green: louieCompanion.RestoreMountedGreenLouie(); break;
                    case MountedType.Yellow: louieCompanion.RestoreMountedYellowLouie(); break;
                    case MountedType.Pink: louieCompanion.RestoreMountedPinkLouie(); break;
                    case MountedType.Red: louieCompanion.RestoreMountedRedLouie(); break;
                    case MountedType.Mole: louieCompanion.RestoreMountedMole(); break;
                    case MountedType.Tank: louieCompanion.RestoreMountedTank(); break;
                }
            }

            if (s.QueuedEggs != null && s.QueuedEggs.Count > 0)
            {
                var q = GetOrCreateEggQueue(movement.gameObject, movement);
                if (q != null)
                    q.RestoreQueuedEggTypesOldestToNewest(s.QueuedEggs, idleSpriteFallback: null);
            }
            else
            {
                if (movement.TryGetComponent<MountEggQueue>(out var q) && q != null)
                    q.RestoreQueuedEggTypesOldestToNewest(null, null);
            }
        }

    }

    public static void SaveFrom(MovementController movement, BombController bomb)
    {
        int playerId = 1;

        if (movement != null) playerId = GetPlayerIdFrom(movement);
        else if (bomb != null) playerId = GetPlayerIdFrom(bomb);

        SaveFrom(playerId, movement, bomb);
    }

    public static void SaveFrom(int playerId, MovementController movement, BombController bomb)
    {
        var s = Get(playerId);

        if (movement != null && movement.CompareTag("Player"))
        {
            s.SpeedInternal = ClampSpeedInternal(movement.SpeedInternal);

            if (movement.TryGetComponent<CharacterHealth>(out var health))
                s.Life = Mathf.Max(1, health.life);

            AbilitySystem abilitySystem = null;
            if (movement.TryGetComponent(out AbilitySystem a) && a != null)
            {
                abilitySystem = a;
                abilitySystem.RebuildCache();
            }

            ApplyRuntimeAbilitiesPreservingStageState(movement, s, abilitySystem);

            s.MountedLouie = MountedType.None;

            if (movement.TryGetComponent<PlayerMountCompanion>(out var louieCompanion))
                s.MountedLouie = louieCompanion.GetMountedLouieType();

            if (movement.TryGetComponent<MountEggQueue>(out var q) && q != null)
                q.GetQueuedEggTypesOldestToNewest(s.QueuedEggs);
            else
                s.QueuedEggs.Clear();
        }

        if (bomb != null && bomb.CompareTag("Player"))
        {
            s.BombAmount = Mathf.Min(bomb.bombAmout, MaxBombAmount);
            s.ExplosionRadius = Mathf.Min(bomb.explosionRadius, MaxExplosionRadius);
        }
    }

    private static void PersistPunchAbility(MovementController movement, PlayerState s, AbilitySystem abilitySystem)
    {
        var punch = abilitySystem != null ? abilitySystem.Get<BombPunchAbility>(BombPunchAbility.AbilityId) : null;
        bool punchEnabled = punch != null && punch.IsEnabled;

        bool mountedBlue = false;
        if (movement != null && movement.TryGetComponent<PlayerMountCompanion>(out var mount) && mount != null)
            mountedBlue = mount.GetMountedLouieType() == MountedType.Blue;

        if (punchEnabled && !mountedBlue)
            s.CanPunchBombs = true;
    }

    static void CopyState(PlayerState from, PlayerState to)
    {
        if (from == null || to == null)
            return;

        to.Life = from.Life;

        to.BombAmount = from.BombAmount;
        to.ExplosionRadius = from.ExplosionRadius;

        to.SpeedInternal = from.SpeedInternal;

        to.CanKickBombs = from.CanKickBombs;
        to.CanPunchBombs = from.CanPunchBombs;
        to.HasPowerGlove = from.HasPowerGlove;
        to.HasLineBomb = from.HasLineBomb;
        to.CanPassBombs = from.CanPassBombs;
        to.CanPassDestructibles = from.CanPassDestructibles;
        to.HasPierceBombs = from.HasPierceBombs;
        to.HasControlBombs = from.HasControlBombs;
        to.HasPowerBomb = from.HasPowerBomb;
        to.HasRubberBombs = from.HasRubberBombs;
        to.HasMagnetBomb = from.HasMagnetBomb;
        to.HasSearchBomb = from.HasSearchBomb;
        to.HasCherryBomb = from.HasCherryBomb;
        to.HasFullFire = from.HasFullFire;

        to.MountedLouie = from.MountedLouie;
        to.Character = from.Character;
        to.Skin = from.Skin;

        to.QueuedEggs.Clear();
        if (from.QueuedEggs != null && from.QueuedEggs.Count > 0)
            to.QueuedEggs.AddRange(from.QueuedEggs);
    }

    public static PlayerState CloneState(PlayerState source)
    {
        if (source == null)
            return null;

        PlayerState clone = new();
        CopyState(source, clone);
        return clone;
    }

    public static PlayerState CreateLoadoutSnapshot(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);
        return CloneState(Get(playerId));
    }

    public static void ApplySnapshotToLoadState(int playerId, PlayerState snapshot)
    {
        if (snapshot == null)
            return;

        playerId = Mathf.Clamp(playerId, 1, 6);

        CopyState(snapshot, _p[playerId - 1]);

        if (stageActive)
            CopyState(snapshot, _stage[playerId - 1]);
    }

    public static void ApplyBattleRevengeRespawnLoadout(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);

        var s = Get(playerId);

        ResetBattleRevengeRespawnState(s);

        int battleModeStageIndex = GetActiveBattleModeStageIndex();
        SaveData.BattleModeHandicapSave handicap = ShouldApplyHandicapOnBattleRevengeRespawn(battleModeStageIndex)
            ? SaveSystem.GetBattleModeHandicapForStage(battleModeStageIndex)
            : null;

        ApplyBattleModeHandicap(playerId, s, handicap, battleModeStageIndex);

        if (stageActive)
        {
            var stageState = _stage[playerId - 1];

            ResetBattleRevengeRespawnState(stageState);
            ApplyBattleModeHandicap(playerId, stageState, handicap, battleModeStageIndex);
            stageState.Character = s.Character;
            stageState.Skin = s.Skin;
        }
    }

    static void ResetBattleRevengeRespawnState(PlayerState s)
    {
        if (s == null)
            return;

        s.Life = 1;
        s.BombAmount = 1;
        s.ExplosionRadius = 2;
        s.SpeedInternal = ClampSpeedInternal(BaseSpeedNormal + SpeedStep);

        s.CanKickBombs = false;
        s.CanPunchBombs = false;
        s.HasPowerGlove = false;
        s.HasLineBomb = false;
        s.CanPassBombs = false;
        s.CanPassDestructibles = false;
        s.HasPierceBombs = false;
        s.HasControlBombs = false;
        s.HasPowerBomb = false;
        s.HasRubberBombs = false;
        s.HasMagnetBomb = false;
        s.HasSearchBomb = false;
        s.HasCherryBomb = false;
        s.HasFullFire = false;

        s.MountedLouie = MountedType.None;
        s.QueuedEggs.Clear();
    }

    static bool ShouldApplyHandicapOnBattleRevengeRespawn(int battleModeStageIndex)
    {
        return battleModeStageIndex == 10 || battleModeStageIndex == 11;
    }

    internal static void ResetGameplayStateKeepingSkin(PlayerState s)
    {
        if (s == null)
            return;

        s.Life = 1;
        s.BombAmount = 1;
        s.ExplosionRadius = 1;
        s.SpeedInternal = BaseSpeedNormal;

        s.CanKickBombs = false;
        s.CanPunchBombs = false;
        s.HasPowerGlove = false;
        s.HasLineBomb = false;
        s.CanPassBombs = false;
        s.CanPassDestructibles = false;
        s.HasPierceBombs = false;
        s.HasControlBombs = false;
        s.HasPowerBomb = false;
        s.HasRubberBombs = false;
        s.HasMagnetBomb = false;
        s.HasSearchBomb = false;
        s.HasCherryBomb = false;
        s.HasFullFire = false;

        s.MountedLouie = MountedType.None;
        s.QueuedEggs.Clear();

        s.Character = NormalizeCharacter(s.Character);
        s.Skin = SaveSystem.HasOnlineBattleSettings
            ? BomberSkinResourceCatalog.NormalizeGeneratedSkin(s.Character, s.Skin)
            : UnlockProgress.ClampToUnlocked(s.Skin);
    }

    public static void ResetGameplayPersistenceToBaseValues()
    {
        for (int i = 0; i < _p.Length; i++)
            ResetGameplayStateKeepingSkin(_p[i]);

        for (int i = 0; i < _stage.Length; i++)
            ResetGameplayStateKeepingSkin(_stage[i]);

        stageActive = false;
    }

    public static void ResetBattleModeLoadouts(BattleModeRules rules)
    {
        int battleModeStageIndex = GetActiveBattleModeStageIndex();
        SaveData.BattleModeHandicapSave handicap = SaveSystem.GetBattleModeHandicapForStage(battleModeStageIndex);

        for (int i = 1; i <= 6; i++)
        {
            ResetBattleModeStateKeepingSkin(_p[i - 1]);
            rules?.ApplyStartingLoadout(i, _p[i - 1]);
            ApplyBattleModeHandicap(i, _p[i - 1], handicap, battleModeStageIndex);
            StageStart.AddToBattle(_p[i - 1]);

            CopyState(_p[i - 1], _stage[i - 1]);
        }

        stageActive = false;
    }

    static int GetActiveBattleModeStageIndex()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        const string prefix = "BattleMode_";
        if (!string.IsNullOrEmpty(sceneName) &&
            sceneName.StartsWith(prefix, System.StringComparison.Ordinal) &&
            int.TryParse(sceneName.Substring(prefix.Length), out int parsed))
        {
            return Mathf.Clamp(parsed, 1, 15);
        }

        return SaveSystem.GetBattleModeStageIndex();
    }

    static void ApplyBattleModeHandicap(
        int playerId,
        PlayerState state,
        SaveData.BattleModeHandicapSave handicap,
        int battleModeStageIndex)
    {
        if (state == null || handicap?.players == null)
            return;

        int index = Mathf.Clamp(playerId - 1, 0, handicap.players.Length - 1);
        SaveData.BattleModeHandicapPlayerSave player = handicap.players[index];
        if (player == null)
            return;

        state.Life = 1 + Mathf.Clamp(player.life, 0, 9);
        state.BombAmount = Mathf.Clamp(player.bombAmount, 1, MaxBombAmount);
        state.ExplosionRadius = Mathf.Clamp(player.blastRadius, 1, MaxExplosionRadius);
        state.SpeedInternal = SpeedLevelToInternal(player.speedLevel);
        state.MountedLouie = EnumIsMountedType(player.mountedLouie)
            ? (MountedType)player.mountedLouie
            : MountedType.None;

        state.CanPunchBombs = player.punchBomb;
        state.HasLineBomb = player.lineBomb;
        state.HasPowerGlove = player.powerGlove && !state.HasLineBomb;
        state.HasFullFire = player.fullFire;
        state.CanPassDestructibles = player.destructiblePass;

        ApplyHandicapBombType(state, (BattleModeHandicapBombType)player.bombType);
        ApplyHandicapMovementAbility(state, (BattleModeHandicapMovementAbility)player.movementAbility);

    }

    static bool EnumIsMountedType(int value)
    {
        return System.Enum.IsDefined(typeof(MountedType), value);
    }

    static void ApplyHandicapBombType(PlayerState state, BattleModeHandicapBombType bombType)
    {
        state.HasPierceBombs = false;
        state.HasControlBombs = false;
        state.HasPowerBomb = false;
        state.HasRubberBombs = false;
        state.HasMagnetBomb = false;
        state.HasSearchBomb = false;
        state.HasCherryBomb = false;

        switch (bombType)
        {
            case BattleModeHandicapBombType.Power:
                state.HasPowerBomb = true;
                break;

            case BattleModeHandicapBombType.Rubber:
                state.HasRubberBombs = true;
                break;

            case BattleModeHandicapBombType.Pierce:
                state.HasPierceBombs = true;
                break;

            case BattleModeHandicapBombType.Control:
                state.HasControlBombs = true;
                break;

            case BattleModeHandicapBombType.Search:
                state.HasSearchBomb = true;
                state.HasCherryBomb = false;
                break;

            case BattleModeHandicapBombType.Cherry:
                state.HasCherryBomb = true;
                break;

            case BattleModeHandicapBombType.Magnet:
                state.HasMagnetBomb = true;
                break;
        }
    }

    static void ApplyHandicapMovementAbility(PlayerState state, BattleModeHandicapMovementAbility movementAbility)
    {
        state.CanKickBombs = false;
        state.CanPassBombs = false;

        switch (movementAbility)
        {
            case BattleModeHandicapMovementAbility.Kick:
                state.CanKickBombs = true;
                break;
            case BattleModeHandicapMovementAbility.BombPass:
                state.CanPassBombs = true;
                break;
        }
    }

    static void ResetBattleModeStateKeepingSkin(PlayerState s)
    {
        if (s == null)
            return;

        s.Life = 1;
        s.BombAmount = 1;
        s.ExplosionRadius = 2;
        s.SpeedInternal = SpeedLevelToInternal(2);

        s.CanKickBombs = false;
        s.CanPunchBombs = false;
        s.HasPowerGlove = false;
        s.HasLineBomb = false;
        s.CanPassBombs = false;
        s.CanPassDestructibles = false;
        s.HasPierceBombs = false;
        s.HasControlBombs = false;
        s.HasPowerBomb = false;
        s.HasRubberBombs = false;
        s.HasMagnetBomb = false;
        s.HasSearchBomb = false;
        s.HasCherryBomb = false;
        s.HasFullFire = false;

        s.MountedLouie = MountedType.None;
        s.QueuedEggs.Clear();

        s.Character = NormalizeCharacter(s.Character);
        s.Skin = SaveSystem.HasOnlineBattleSettings
            ? BomberSkinResourceCatalog.NormalizeGeneratedSkin(s.Character, s.Skin)
            : UnlockProgress.ClampToUnlocked(s.Skin);
    }

    static BomberCharacter NormalizeCharacter(BomberCharacter character)
    {
        return BomberSkinResourceCatalog.IsAvailableCharacter(character)
            ? character
            : BomberCharacter.Bomberman;
    }

    static int ResolveSceneExplosionRadius(int radius, string scene, bool bossRush, Assets.Scripts.SaveSystem.StageSlot slot)
    {
        bool hasCampaignProgress = !bossRush && scene != null &&
            scene.StartsWith("Stage_", System.StringComparison.Ordinal) &&
            StageUnlockProgress.GetClearedCampaignStageCount(slot) > 0;
        return Mathf.Clamp(radius, hasCampaignProgress || AdventureSession.Active && !RogueRun.Active ? 2 : 1, MaxExplosionRadius);
    }

    public static void BeginStage()
    {
        if (stageActive)
            return;

        for (int i = 1; i <= 6; i++)
        {
            var baseState = Get(i);
            var st = _stage[i - 1];
            baseState.ExplosionRadius = ResolveSceneExplosionRadius(baseState.ExplosionRadius, SceneManager.GetActiveScene().name, BossRushSession.IsActive, SaveSystem.ActiveSlot);
            CopyState(baseState, st);
        }

        stageActive = true;
    }

    public static void CommitStage()
    {
        if (!stageActive)
            return;

        for (int i = 1; i <= 6; i++)
        {
            var baseState = Get(i);
            var st = _stage[i - 1];
            CopyState(st, baseState);
        }

        stageActive = false;
    }

    public static void RollbackStage()
    {
        if (!stageActive)
            return;

        for (int i = 1; i <= 6; i++)
        {
            var baseState = Get(i);
            var st = _stage[i - 1];
            CopyState(baseState, st);
        }

        stageActive = false;
    }

    static MountedType EggToLouie(ItemType t)
    {
        return t switch
        {
            ItemType.BlueLouieEgg => MountedType.Blue,
            ItemType.BlackLouieEgg => MountedType.Black,
            ItemType.PurpleLouieEgg => MountedType.Purple,
            ItemType.GreenLouieEgg => MountedType.Green,
            ItemType.YellowLouieEgg => MountedType.Yellow,
            ItemType.PinkLouieEgg => MountedType.Pink,
            ItemType.RedLouieEgg => MountedType.Red,
            _ => MountedType.None
        };
    }

    static bool IsEgg(ItemType t)
    {
        return t == ItemType.BlueLouieEgg
            || t == ItemType.BlackLouieEgg
            || t == ItemType.PurpleLouieEgg
            || t == ItemType.GreenLouieEgg
            || t == ItemType.YellowLouieEgg
            || t == ItemType.PinkLouieEgg
            || t == ItemType.RedLouieEgg;
    }

    public static void StageApplyPickup(int playerId, ItemType type)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);
        BeginStage();
        Take(_stage[playerId - 1], type);
    }

    internal static void Take(PlayerState s, ItemType type)
    {
        switch (type)
        {
            case ItemType.ExtraBomb:
                s.BombAmount = Mathf.Min(s.BombAmount + 1, MaxBombAmount);
                break;

            case ItemType.BlastRadius:
                s.ExplosionRadius = Mathf.Min(s.ExplosionRadius + 1, MaxExplosionRadius);
                break;

            case ItemType.SpeedIncrese:
                s.SpeedInternal = ClampSpeedInternal(s.SpeedInternal + SpeedStep);
                break;

            case ItemType.BombKick:
                s.CanKickBombs = true;
                s.CanPassBombs = false;
                break;

            case ItemType.BombPunch:
                s.CanPunchBombs = true;
                break;

            case ItemType.LineBomb:
                s.HasLineBomb = true;
                s.HasPowerGlove = false;
                break;

            case ItemType.PowerGlove:
                s.HasLineBomb = false;
                s.HasPowerGlove = true;
                break;

            case ItemType.FullFire:
                s.HasFullFire = true;
                break;

            case ItemType.BombPass:
                s.CanPassBombs = true;
                s.CanKickBombs = false;
                break;

            case ItemType.DestructiblePass:
                s.CanPassDestructibles = true;
                break;

            case ItemType.PierceBomb:
                s.HasPierceBombs = true;
                s.HasControlBombs = false;
                s.HasPowerBomb = false;
                s.HasRubberBombs = false;
                s.HasMagnetBomb = false;
                s.HasSearchBomb = false;
                s.HasCherryBomb = false;
                break;

            case ItemType.ControlBomb:
                s.HasControlBombs = true;
                s.HasPierceBombs = false;
                s.HasPowerBomb = false;
                s.HasRubberBombs = false;
                s.HasMagnetBomb = false;
                s.HasSearchBomb = false;
                s.HasCherryBomb = false;
                break;

            case ItemType.PowerBomb:
                s.HasPowerBomb = true;
                s.HasPierceBombs = false;
                s.HasControlBombs = false;
                s.HasRubberBombs = false;
                s.HasMagnetBomb = false;
                s.HasSearchBomb = false;
                s.HasCherryBomb = false;
                break;

            case ItemType.RubberBomb:
                s.HasRubberBombs = true;
                s.HasPierceBombs = false;
                s.HasControlBombs = false;
                s.HasPowerBomb = false;
                s.HasMagnetBomb = false;
                s.HasSearchBomb = false;
                s.HasCherryBomb = false;
                break;

            case ItemType.MagnetBomb:
                s.HasSearchBomb = false;
                s.HasCherryBomb = false;
                s.HasMagnetBomb = true;
                s.HasPierceBombs = false;
                s.HasControlBombs = false;
                s.HasPowerBomb = false;
                s.HasRubberBombs = false;
                break;

            case ItemType.CherryBomb:
                TakeCherryBomb(s);
                break;

            case ItemType.SearchBomb:
                s.HasSearchBomb = true;
                s.HasCherryBomb = false;
                s.HasMagnetBomb = false;
                s.HasPierceBombs = false;
                s.HasControlBombs = false;
                s.HasPowerBomb = false;
                s.HasRubberBombs = false;
                break;

            case ItemType.Heart:
                s.Life = Mathf.Max(1, s.Life + 1);
                break;

            default:
                if (IsEgg(type))
                {
                    var louie = EggToLouie(type);

                    if (s.MountedLouie != MountedType.None)
                    {
                        if (s.QueuedEggs.Count < 8)
                            s.QueuedEggs.Add(type);
                    }
                    else
                    {
                        s.MountedLouie = louie;
                    }
                }
                break;
        }
    }

    public static bool StageTryExpelRandomPersistentItem(
        MovementController movement,
        BombController bomb,
        out ItemType expelledType)
    {
        expelledType = default;

        if (movement == null || !movement.CompareTag("Player"))
            return false;

        int playerId = Mathf.Clamp(movement.PlayerId, 1, 6);
        BeginStage();

        var s = _stage[playerId - 1];
        var candidates = new List<ItemType>(16);

        if (s.BombAmount > MinimumDroppedBombAmount)
            candidates.Add(ItemType.ExtraBomb);

        if (s.ExplosionRadius > MinimumDroppedExplosionRadius)
            candidates.Add(ItemType.BlastRadius);

        int minimumDroppedSpeedInternal = SpeedLevelToInternal(MinimumDroppedSpeedLevel);
        if (s.SpeedInternal > minimumDroppedSpeedInternal)
            candidates.Add(ItemType.SpeedIncrese);

        if (s.CanKickBombs)
            candidates.Add(ItemType.BombKick);

        if (s.CanPunchBombs)
            candidates.Add(ItemType.BombPunch);

        if (s.HasPowerGlove)
            candidates.Add(ItemType.PowerGlove);

        if (s.HasLineBomb)
            candidates.Add(ItemType.LineBomb);

        if (s.CanPassBombs)
            candidates.Add(ItemType.BombPass);

        if (s.CanPassDestructibles)
            candidates.Add(ItemType.DestructiblePass);

        if (s.HasPierceBombs)
            candidates.Add(ItemType.PierceBomb);

        if (s.HasControlBombs)
            candidates.Add(ItemType.ControlBomb);

        if (s.HasPowerBomb)
            candidates.Add(ItemType.PowerBomb);

        if (s.HasRubberBombs)
            candidates.Add(ItemType.RubberBomb);

        if (s.HasMagnetBomb)
            candidates.Add(ItemType.MagnetBomb);

        if (s.HasSearchBomb)
            candidates.Add(ItemType.SearchBomb);

        if (s.HasCherryBomb)
            candidates.Add(ItemType.CherryBomb);

        if (s.HasFullFire)
            candidates.Add(ItemType.FullFire);

        if (candidates.Count == 0)
            return false;

        expelledType = candidates[Random.Range(0, candidates.Count)];
        RemoveStageItem(s, expelledType);
        ApplyExpelledRuntimeItem(movement, bomb, expelledType, s);
        return true;
    }

    static void RemoveStageItem(PlayerState s, ItemType type)
    {
        switch (type)
        {
            case ItemType.ExtraBomb:
                s.BombAmount = Mathf.Max(MinimumDroppedBombAmount, s.BombAmount - 1);
                break;

            case ItemType.BlastRadius:
                s.ExplosionRadius = Mathf.Max(MinimumDroppedExplosionRadius, s.ExplosionRadius - 1);
                break;

            case ItemType.SpeedIncrese:
                s.SpeedInternal = Mathf.Max(SpeedLevelToInternal(MinimumDroppedSpeedLevel), s.SpeedInternal - SpeedStep);
                break;

            case ItemType.BombKick:
                s.CanKickBombs = false;
                break;

            case ItemType.BombPunch:
                s.CanPunchBombs = false;
                break;

            case ItemType.LineBomb:
                s.HasLineBomb = false;
                break;

            case ItemType.PowerGlove:
                s.HasPowerGlove = false;
                break;

            case ItemType.BombPass:
                s.CanPassBombs = false;
                break;

            case ItemType.DestructiblePass:
                s.CanPassDestructibles = false;
                break;

            case ItemType.PierceBomb:
                s.HasPierceBombs = false;
                break;

            case ItemType.ControlBomb:
                s.HasControlBombs = false;
                break;

            case ItemType.PowerBomb:
                s.HasPowerBomb = false;
                break;

            case ItemType.RubberBomb:
                s.HasRubberBombs = false;
                break;

            case ItemType.MagnetBomb:
                s.HasMagnetBomb = false;
                break;

            case ItemType.SearchBomb:
                s.HasSearchBomb = false;
                break;

            case ItemType.CherryBomb:
                s.HasCherryBomb = false;
                break;

            case ItemType.FullFire:
                s.HasFullFire = false;
                break;
        }
    }

    static void ApplyExpelledRuntimeItem(
        MovementController movement,
        BombController bomb,
        ItemType type,
        PlayerState s)
    {
        if (movement != null && type == ItemType.SpeedIncrese)
            movement.ApplySpeedInternal(s.SpeedInternal);

        if (bomb != null)
        {
            if (type == ItemType.ExtraBomb)
                bomb.bombAmout = Mathf.Max(MinimumDroppedBombAmount, s.BombAmount);

            if (type == ItemType.BlastRadius)
                bomb.explosionRadius = Mathf.Max(MinimumDroppedExplosionRadius, s.ExplosionRadius);
        }

        if (movement == null)
            return;

        if (!movement.TryGetComponent<AbilitySystem>(out var abilitySystem) || abilitySystem == null)
            return;

        switch (type)
        {
            case ItemType.BombKick:
                abilitySystem.Disable(BombKickAbility.AbilityId);
                RemoveBattleModeComKickBombAbility(movement.gameObject);
                break;
            case ItemType.BombPunch:
                abilitySystem.Disable(BombPunchAbility.AbilityId);
                RemoveBattleModeComAbility<BattleModeComPunchBombAbility>(movement.gameObject);
                break;
            case ItemType.LineBomb:
                abilitySystem.Disable(LineBombAbility.AbilityId);
                SyncBattleModeComAbilityScripts(movement.gameObject, movement.PlayerId);
                break;
            case ItemType.PowerGlove:
                abilitySystem.Disable(PowerGloveAbility.AbilityId);
                RemoveBattleModeComAbility<BattleModeComPowerGloveAbility>(movement.gameObject);
                break;
            case ItemType.BombPass:
                abilitySystem.Disable(BombPassAbility.AbilityId);
                break;
            case ItemType.DestructiblePass:
                abilitySystem.Disable(DestructiblePassAbility.AbilityId);
                break;
            case ItemType.PierceBomb:
                abilitySystem.Disable(PierceBombAbility.AbilityId);
                break;
            case ItemType.ControlBomb:
                abilitySystem.Disable(ControlBombAbility.AbilityId);
                break;
            case ItemType.PowerBomb:
                abilitySystem.Disable(PowerBombAbility.AbilityId);
                break;
            case ItemType.RubberBomb:
                abilitySystem.Disable(RubberBombAbility.AbilityId);
                break;
            case ItemType.MagnetBomb:
                abilitySystem.Disable(MagnetBombAbility.AbilityId);
                break;

            case ItemType.SearchBomb:
                abilitySystem.Disable(SearchBombAbility.AbilityId);
                break;
            case ItemType.CherryBomb:
                abilitySystem.Disable(CherryBombAbility.AbilityId);
                break;
            case ItemType.FullFire:
                abilitySystem.Disable(FullFireAbility.AbilityId);
                break;
        }
    }

    public static void StageCaptureFromRuntime(MovementController movement, BombController bomb)
    {
        if (movement == null && bomb == null)
            return;

        int playerId = 1;
        if (movement != null) playerId = GetPlayerIdFrom(movement);
        else if (bomb != null) playerId = GetPlayerIdFrom(bomb);

        BeginStage();

        var s = _stage[playerId - 1];

        if (movement != null && movement.CompareTag("Player"))
        {
            s.SpeedInternal = ClampSpeedInternal(movement.SpeedInternal);

            if (movement.TryGetComponent<CharacterHealth>(out var health))
                s.Life = Mathf.Max(1, health.life);

            AbilitySystem abilitySystem = null;
            if (movement.TryGetComponent(out AbilitySystem a) && a != null)
            {
                abilitySystem = a;
                abilitySystem.RebuildCache();
            }

            ApplyRuntimeAbilitiesPreservingStageState(movement, s, abilitySystem);

            s.MountedLouie = MountedType.None;
            if (movement.TryGetComponent<PlayerMountCompanion>(out var louieCompanion))
                s.MountedLouie = louieCompanion.GetMountedLouieType();

            if (movement.TryGetComponent<MountEggQueue>(out var q) && q != null)
                q.GetQueuedEggTypesOldestToNewest(s.QueuedEggs);
            else
                s.QueuedEggs.Clear();
        }

        if (bomb != null && bomb.CompareTag("Player"))
        {
            s.BombAmount = Mathf.Min(bomb.bombAmout, MaxBombAmount);
            s.ExplosionRadius = Mathf.Min(bomb.explosionRadius, MaxExplosionRadius);
        }
    }

    public static void ResetSessionForReturnToTitle()
    {
        EnsureSessionBooted();

        for (int i = 1; i <= 6; i++)
            ResetGameplayDefaultsPreservingSelection(i);

        stageActive = false;
        sessionBooted = true;
        BootSession();
    }

    // What a living player carries right now.
    internal static PlayerState Capture(MovementController movement, BombController bomb)
    {
        int id = GetPlayerIdFrom(movement);
        if (stageActive) StageCaptureFromRuntime(movement, bomb);
        else SaveFrom(id, movement, bomb);
        return GetRuntime(id);
    }

    // Changes a living player, and what they come back with.
    internal static void Rewrite(MovementController movement, BombController bomb, System.Action<PlayerState> change)
    {
        var state = Capture(movement, bomb);
        change(state);
        int id = GetPlayerIdFrom(movement);
        if (!ReferenceEquals(state, _p[id - 1])) CopyState(state, _p[id - 1]);
        LoadInto(id, movement, bomb);
    }

    public static PlayerState GetRuntime(int playerId)
    {
        playerId = Mathf.Clamp(playerId, 1, 6);
        return stageActive ? _stage[playerId - 1] : _p[playerId - 1];
    }

}
