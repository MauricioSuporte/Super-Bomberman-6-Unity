using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class PlayersSpawner : MonoBehaviour
{
    [Header("Player Prefab")]
    [SerializeField] private GameObject playerPrefab;

    [Header("Legacy Spawn Points (1..6)")]
    [SerializeField] private Transform[] spawnPoints = new Transform[6];

    [Header("Per Player Spawn Override")]
    [SerializeField] private SpawnOverride[] playerOverrides = new SpawnOverride[6];

    [Header("Optional Parent")]
    [SerializeField] private Transform playersParent;

    [Header("Stage Type")]
    [SerializeField] private bool isBossStage;

    [Header("Spawn Control")]
    [SerializeField] private bool clearExistingPlayersBeforeSpawn = true;

    public bool IsBossStage => isBossStage;

    bool spawned;
    int[] battleSpawnIndices;
    readonly List<int> configuredPlayerIds = new(GameSession.MaxPlayerId);

    static readonly Vector2[] NormalStagePositions =
    {
        new(-7f,  4f),
        new( 5f,  4f),
        new(-7f, -6f),
        new( 5f, -6f),
        new(-5f, -1f),
        new( 3f, -1f) 
    };

    static readonly Vector2[] BossStagePositions =
    {
        new(-3f, -6f),
        new( 1f, -6f),
        new(-5f, -6f),
        new( 3f, -6f),
        new(-7f, -6f),
        new( 5f, -6f) 
    };

    [Serializable]
    private struct SpawnOverride
    {
        [SerializeField] private bool useCustomSpawn;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private Vector2 positionXY;

        public readonly bool TryGetPosition(out Vector3 pos)
        {
            pos = default;

            if (!useCustomSpawn)
                return false;

            if (spawnPoint != null)
            {
                pos = spawnPoint.position;
                return true;
            }

            if (positionXY == Vector2.zero)
                return false;

            pos = (Vector3)positionXY;
            return true;
        }
    }

    public void SpawnNow()
    {
        // Online: quem spawna os players é o BombermanNetworkManager.
        if (Assets.Scripts.Netcode.NetSync.IsOnline)
            return;

        if (spawned)
            return;

        if (playerPrefab == null)
            return;

        if (FindAnyPlayerInScene())
        {
            spawned = true;
            return;
        }

        if (clearExistingPlayersBeforeSpawn)
            DestroyExistingPlayers();

        SpawnPlayersInternal();
        spawned = true;
    }

    public GameObject GetPlayerMountPrefabForType(MountedType type)
    {
        if (playerPrefab == null)
            return null;

        var companion = playerPrefab.GetComponent<PlayerMountCompanion>();
        if (companion == null)
            return null;

        return type switch
        {
            MountedType.Mole => companion.molePrefab,
            MountedType.Tank => companion.tankPrefab,
            _ => null
        };
    }

    bool FindAnyPlayerInScene()
    {
        var ids = FrameObjectCache<PlayerIdentity>.Active();
        return ids != null && ids.Length > 0;
    }

    void DestroyExistingPlayers()
    {
        var ids = FindObjectsByType<PlayerIdentity>(FindObjectsInactive.Include);
        if (ids == null)
            return;

        for (int i = 0; i < ids.Length; i++)
        {
            if (ids[i] == null)
                continue;

            var go = ids[i].gameObject;
            if (go == null)
                continue;

            Destroy(go);
        }
    }

    void SpawnPlayersInternal()
    {
        ResolveConfiguredPlayerIds(configuredPlayerIds);

        PlayerPersistentStats.EnsureSessionBooted();

        Vector2[] preset = isBossStage ? BossStagePositions : NormalStagePositions;

        // Assign the identity before Awake/OnEnable load stats and mounts.
        GameObject stagingRoot = new("PlayerSpawnStaging");
        stagingRoot.SetActive(false);

        for (int i = 0; i < configuredPlayerIds.Count; i++)
        {
            int playerId = configuredPlayerIds[i];

            if (BossRushSession.IsActive && !BossRushSession.ShouldSpawnPlayer(playerId))
                continue;

            if (!BossRushSession.IsActive &&
                !IsBattleModeScene() &&
                SaveSystem.GetActiveNormalGameDifficulty() == Assets.Scripts.SaveSystem.NormalGameDifficulty.Hardcore &&
                GameSession.Instance != null &&
                !GameSession.Instance.ShouldSpawnHardcorePlayer(playerId))
            {
                continue;
            }

            int index = playerId - 1;
            Vector3 spawnPos = ResolveSpawnPosition(ResolveBattleSpawnIndex(index), preset);

            LoadProbe.Begin();
            var go = Instantiate(playerPrefab, spawnPos, Quaternion.identity, stagingRoot.transform);
            LoadProbe.Mark("instantiate p" + playerId);
            if (!go.TryGetComponent<PlayerIdentity>(out var id))
                id = go.AddComponent<PlayerIdentity>();
            id.playerId = playerId;
            if (go.TryGetComponent<BombController>(out var spawnedBomb))
                spawnedBomb.SetPlayerId(playerId);

            go.transform.SetParent(playersParent, true);
            LoadProbe.Mark("activate p" + playerId);

            EnsureWorld3PlayerWaterEffect(go);

            var move = go.GetComponent<MovementController>();
            var bomb = go.GetComponent<BombController>();

            if (move != null)
                move.SetPlayerId(playerId);

            if (bomb != null)
                bomb.SetPlayerId(playerId);

            if (go.TryGetComponent<PlayerMountCompanion>(out var louie))
                louie.RestoreMountedFromPersistent();
            LoadProbe.Mark("mount p" + playerId);

            var skins = go.GetComponentsInChildren<PlayerBomberSkinController>(true);
            for (int s = 0; s < skins.Length; s++)
            {
                if (skins[s] != null)
                    skins[s].ApplyFromIdentity();
            }

            LoadProbe.Mark("skin p" + playerId);
            ConfigureBattleModeComController(go, playerId);
            LoadProbe.Mark("com p" + playerId);
        }

        Destroy(stagingRoot);
    }

    public void ConfigureBattleModeComController(GameObject playerObject, int playerId)
    {
        if (playerObject == null)
            return;

        bool isBattleModeScene = IsBattleModeScene() || AdventureSession.Active;
        BattleModePlayerControlMode controlMode = isBattleModeScene
            ? SaveSystem.GetBattleModePlayerControlMode(playerId)
            : BattleModePlayerControlMode.Off;

        if (isBattleModeScene && controlMode == BattleModePlayerControlMode.Com)
        {
            var com = playerObject.GetComponent<BattleModeComController>();
            if (com == null)
                com = playerObject.AddComponent<BattleModeComController>();

            com.enabled = true;
            com.Initialize(playerId);
            return;
        }

        if (playerObject.TryGetComponent<BattleModeComController>(out var existingCom) && existingCom != null)
            existingCom.enabled = false;

        if (PlayerInputManager.Instance != null)
            PlayerInputManager.Instance.ClearSyntheticPlayer(playerId);
    }

    void ResolveConfiguredPlayerIds(List<int> results)
    {
        if (results == null)
            return;

        results.Clear();

        if (BossRushSession.IsActive)
            BossRushSession.GetRunPlayerIds(results);
        else if (GameSession.Instance != null)
            GameSession.Instance.GetActivePlayerIds(results);

        if (results.Count <= 0)
            results.Add(GameSession.MinPlayerId);

        if (AdventureSession.Active)
        {
            results.RemoveAll(id => id > CustomStage.BossStart);
            if (results.Count == 0) results.Add(GameSession.MinPlayerId);
            if (AdventureSession.HasBomberBoss) results.Add(StageBoss.PlayerId);
        }

#if ENABLE_NORMAL_GAME_AI
        TryFillNormalGameAiPlayers(results);
#endif
    }

#if ENABLE_NORMAL_GAME_AI
    // Dev-only (sob ENABLE_NORMAL_GAME_AI): quando o Normal Game está rodando
    // só com P1 e a IA está ligada, completa a lista com P2/P3/P4 para gravar
    // gameplays de 4 jogadores estando sozinho. Sincroniza o GameSession para
    // manter HUD e condições de jogo coerentes. Não age em Battle Mode/Boss Rush.
    void TryFillNormalGameAiPlayers(List<int> results)
    {
        if (!NormalGameAIManager.EnableAI)
            return;
        if (BossRushSession.IsActive || IsBattleModeScene())
            return;
        if (results.Count != 1 || !results.Contains(GameSession.MinPlayerId))
            return;

        for (int id = 2; id <= 4; id++)
        {
            if (!results.Contains(id))
                results.Add(id);
        }

        if (GameSession.Instance != null)
            GameSession.Instance.SetActivePlayerIds(results);
    }
#endif

    Vector3 ResolveSpawnPosition(int index, Vector2[] preset)
    {
        if (RogueDirector.PlaceOf(index + 1) is { } kept)
            return kept;

        if (TryGetOverridePosition(index, out var customPos))
            return customPos;

        if (spawnPoints != null && index < spawnPoints.Length && spawnPoints[index] != null)
            return spawnPoints[index].position;

        int stage = BattleArenaLayout.Stage(gameObject.scene.name);
        if (stage != BattleArenaLayout.None)
            return BattleArenaLayout.WorldSpawn(BattleArenaLayout.Current(gameObject.scene.name), index, stage);

        if (preset != null && index < preset.Length)
            return new Vector3(preset[index].x, preset[index].y, 0f);

        return Vector3.zero;
    }

    int ResolveBattleSpawnIndex(int index)
    {
        if (!IsBattleModeScene() || (Assets.Scripts.Netcode.NetSync.IsOnline && !Mirror.NetworkServer.active))
            return index;
        InitializeBattleSpawnIndices();
        return battleSpawnIndices[index];
    }

    void InitializeBattleSpawnIndices()
    {
        if (battleSpawnIndices == null)
        {
            battleSpawnIndices = new[] { 0, 1, 2, 3, 4, 5 };
            int setting = SaveSystem.GetBattleModeShufflePlayers();
            bool shuffle = setting == 1 || (setting == 2 && UnityEngine.Random.value >= 0.5f);
            if (shuffle)
            {
                var active = new List<int>();
                for (int i = 0; i < battleSpawnIndices.Length; i++)
                    if (SaveSystem.GetBattleModePlayerControlMode(i + 1) != BattleModePlayerControlMode.Off)
                        active.Add(i);
                for (int i = active.Count - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    (battleSpawnIndices[active[i]], battleSpawnIndices[active[j]]) =
                        (battleSpawnIndices[active[j]], battleSpawnIndices[active[i]]);
                }
            }
        }
    }

    bool TryGetOverridePosition(int playerIndex, out Vector3 pos)
    {
        pos = default;

        if (playerOverrides == null)
            return false;

        if (playerIndex < 0 || playerIndex >= playerOverrides.Length)
            return false;

        return playerOverrides[playerIndex].TryGetPosition(out pos);
    }

    public Vector2 GetResolvedSpawnPosition(int playerId)
    {
        int idx = Mathf.Clamp(playerId - 1, 0, 5);

        Vector2[] preset = isBossStage ? BossStagePositions : NormalStagePositions;

        Vector3 pos = ResolveSpawnPosition(ResolveBattleSpawnIndex(idx), preset);
        return (Vector2)pos;
    }

    static bool IsBattleModeScene()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        return sceneName.StartsWith("BattleMode_", StringComparison.OrdinalIgnoreCase);
    }

    public static void EnsureWorld3PlayerWaterEffect(GameObject player)
    {
        if (!player || !IsWorld3WaterStage()) return;
        if (!player.TryGetComponent<PlayerWaterSubmersionEffect>(out _))
            player.AddComponent<PlayerWaterSubmersionEffect>();
        if (!player.TryGetComponent<StageAssets.World3WaterRippleTrail>(out _))
            player.AddComponent<StageAssets.World3WaterRippleTrail>();
    }

    internal static bool IsWorld3WaterStage()
    {
        if (QuickRooms.Swamp) return true;
        string scene = SceneManager.GetActiveScene().name;
        return string.Equals(scene, "Stage_3-1", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(scene, "BattleMode_8", StringComparison.OrdinalIgnoreCase);
    }
}
