using UnityEngine;
using UnityEngine.SceneManagement;

public static class BattleModeComStageAbilityLoader
{
    private const string BattleMode2SceneName = "BattleMode_2";
    private const string BattleMode3SceneName = "BattleMode_3";
    private const string BattleMode4SceneName = "BattleMode_4";
    private const string BattleMode5SceneName = "BattleMode_5";
    private const string BattleMode6SceneName = "BattleMode_6";
    private const string BattleMode7SceneName = "BattleMode_7";
    private const string BattleMode8SceneName = "BattleMode_8";
    private const string BattleMode9SceneName = "BattleMode_9";
    private const string BattleMode10SceneName = "BattleMode_10";
    private const string BattleMode11SceneName = "BattleMode_11";
    private const string BattleMode12SceneName = "BattleMode_12";
    private const string BattleMode14SceneName = "BattleMode_14";
    private const string BattleMode15SceneName = "BattleMode_15";
    private const string BattleMode16SceneName = "BattleMode_16";
    private const string BattleMode20SceneName = "BattleMode_20";
    private const string BattleMode21SceneName = "BattleMode_21";

    public static bool EnsureForActiveStage(GameObject playerObject)
    {
        if (playerObject == null)
            return false;

        string scene = SceneManager.GetActiveScene().name;
        if (CustomArena.Active(scene)) return EnsureForCustomStage(playerObject);
        bool extra = scene == BattleMode14SceneName && BattleArenaLayout.Current(scene) >= 2 &&
            EnsureAbility<BattleModeComStage8PowerGroundAwarenessAbility>(playerObject);
        if (scene is BattleMode10SceneName or BattleMode11SceneName)
        {
            extra = BattleArenaLayout.ActiveMechanic(scene) switch
            {
                2 => EnsureAbility<BattleModeComStage2FallingBombAbility>(playerObject),
                6 => EnsureAbility<BattleModeComStage6RedirectionKickAbility>(playerObject),
                7 => EnsureAbility<BattleModeComStage7PortalEscapeAbility>(playerObject),
                _ => false
            };
        }
        return scene switch
        {
            BattleMode2SceneName =>
                EnsureAbility<BattleModeComStage2FallingBombAbility>(playerObject),
            BattleMode3SceneName =>
                EnsureAbility<BattleModeComStage3PowderTrailAbility>(playerObject),
            BattleMode4SceneName =>
                EnsureAbility<BattleModeComStage4SpringEscapeAbility>(playerObject),
            BattleMode5SceneName =>
                EnsureAbility<BattleModeComStage5ConveyorAwarenessAbility>(playerObject),
            BattleMode6SceneName =>
                EnsureAbility<BattleModeComStage6RedirectionKickAbility>(playerObject),
            BattleMode7SceneName =>
                EnsureAbility<BattleModeComStage7PortalEscapeAbility>(playerObject),
            BattleMode8SceneName =>
                EnsureAbility<BattleModeComStage8PowerGroundAwarenessAbility>(playerObject),
            BattleMode9SceneName =>
                EnsureAbility<BattleModeComStage9MinecartAbility>(playerObject),
            BattleMode10SceneName =>
                EnsureAbility<BattleModeComStage10PowerZoneAggressionAbility>(
                    playerObject) || extra,
            BattleMode11SceneName =>
                EnsureAbility<BattleModeComStage11ImpulseRopeAbility>(
                    playerObject) || extra,
            BattleMode12SceneName =>
                EnsureAbility<BattleModeComStage9MinecartAbility>(playerObject),
            BattleMode14SceneName =>
                EnsureAbility<BattleModeComStage14DynamiteMagnetAbility>(
                    playerObject) || extra,
            BattleMode15SceneName =>
                EnsureAbility<BattleModeComStage15PassThroughBlastAbility>(
                    playerObject),
            BattleMode16SceneName =>
                EnsureAbility<BattleModeComStage16MazeJumpAbility>(playerObject),
            BattleMode20SceneName =>
                EnsureAbility<BattleModeComStage20ReefAbility>(playerObject),
            BattleMode21SceneName =>
                EnsureAbility<BattleModeComStage5ConveyorAwarenessAbility>(playerObject) |
                EnsureAbility<BattleModeComStage21SandAbility>(playerObject),
            _ => false
        };
    }

    // A custom stage may mix every gimmick. Give the COMs exactly the skills it needs.
    private static bool EnsureForCustomStage(GameObject player)
    {
        var map = CustomArena.Layout;
        bool added = BattleFoes.Current && EnsureAbility<BattleModeComFoesAbility>(player);
        if (map.Uses(2)) added |= EnsureAbility<BattleModeComStage2FallingBombAbility>(player);
        if (map.Uses(3)) added |= EnsureAbility<BattleModeComStage3PowderTrailAbility>(player);
        if (map.Uses(4)) added |= EnsureAbility<BattleModeComStage4SpringEscapeAbility>(player);
        if (map.Uses(5)) added |= EnsureAbility<BattleModeComStage5ConveyorAwarenessAbility>(player);
        if (map.Uses(6)) added |= EnsureAbility<BattleModeComStage6RedirectionKickAbility>(player);
        if (map.Uses(7)) added |= EnsureAbility<BattleModeComStage7PortalEscapeAbility>(player);
        if (map.Uses(9)) added |= EnsureAbility<BattleModeComStage9MinecartAbility>(player);
        if (map.Uses(11)) added |= EnsureAbility<BattleModeComStage11ImpulseRopeAbility>(player);
        if (map.Uses(14)) added |= EnsureAbility<BattleModeComStage14DynamiteMagnetAbility>(player);
        if (map.Has(StageGimmick.PowerGround)) added |= EnsureAbility<BattleModeComStage8PowerGroundAwarenessAbility>(player);
        if (map.Uses(15)) added |= EnsureAbility<BattleModeComStage15PassThroughBlastAbility>(player);
        if (MazeJumpAbility.InArena) added |= EnsureAbility<BattleModeComStage16MazeJumpAbility>(player);
        if (map.Uses(20)) added |= EnsureAbility<BattleModeComStage20ReefAbility>(player);
        if (map.Uses(StageGimmick.Hazards)) added |= EnsureAbility<BattleModeComStageHazardsAbility>(player);
        if (map.Uses(21)) added |= EnsureAbility<BattleModeComStage21SandAbility>(player);
        return added;
    }

    private static bool EnsureAbility<T>(GameObject playerObject)
        where T : MonoBehaviour
    {
        if (playerObject.TryGetComponent<T>(out _))
            return false;

        playerObject.AddComponent<T>();
        return true;
    }
}
