public static class SkinUnlockHintCatalog
{
    public static string GetHint(string character)
    {
        UnlockText text = GameTextDatabase.Unlocks;
        return character switch
        {
            "TinyBomber" => text.HintCheatKode,
            "MechaBomber" => text.HintStage16Hard,
            "MinerBomber" => text.HintClearNormalAny,
            "KamikazeBomber" => text.HintClearNormalHard,
            "BigBomber" => text.HintClearBossRushNightmare,
            "Bookworm" => text.HintClearBossRushHardUnder10,
            "GrampaBomber" => text.HintClearBossRushEasy,
            "BonsaberBomber" => text.HintEndlessRound30,
            "CossackBomber" => text.HintClearNormalHardcore,
            _ => string.Empty
        };
    }
}
