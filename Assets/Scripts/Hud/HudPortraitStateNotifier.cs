using UnityEngine;

public static class HudPortraitStateNotifier
{
    public static void Set(MovementController player, HudPortraitState state, bool active)
    {
        if (!Assets.Scripts.Netcode.NetSync.ShouldSimulateLocally) return;
        int bit = 1 << (int)state;
        player.PortraitStates = (byte)(active ? player.PortraitStates | bit : player.PortraitStates & ~bit);
        Apply(player.PlayerId, state, active);
    }

    internal static void Apply(int playerId, HudPortraitState state, bool active)
    {
        HudPortraitInGridLayout normalHud = FrameObjectCache<HudPortraitInGridLayout>.AnyTracked();
        normalHud?.SetPlayerPortraitState(playerId, state, active);

        BattleModeHud battleHud = FrameObjectCache<BattleModeHud>.AnyTracked();
        battleHud?.SetPlayerPortraitState(playerId, state, active);
    }
}

public enum HudPortraitState
{
    Cornered,
    Inactive,
    TimeUp,
    Victory
}
