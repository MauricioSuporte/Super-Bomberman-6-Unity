using Assets.Scripts.SaveSystem;
using System;
using System.Collections.Generic;

[Serializable]
public class PersonalAchievementData
{
    public List<string> earnedAchievementIds = new();
    public List<string> unlockedSkins = new();

    public List<string> unlockedCharacters = new();
    public bool characterUnlocksMigrated;

    public bool bossRushUnlocked = false;
    public bool nightmareUnlocked = false;
    public bool hardcoreUnlocked = false;
    public bool battleModeStage11Unlocked = false;
    public bool battleModeStage12Unlocked = false;
    public bool battleModeStage13Unlocked = false;
    public bool battleModeStage14Unlocked = false;
    public bool battleModeStage15Unlocked = false;
    public int battleModeStagesOpen; // One bit for each stage after 15. See BattleStageUnlocks.
    public bool[] battleModeManStageWins = new bool[BattleArenaLayout.Last];

    // Only fields declared by the achievement model are kept when applying the owner's campaign save.
    static readonly System.Reflection.FieldInfo[] fields = typeof(PersonalAchievementData).GetFields(
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);

    public void CopyAchievementsTo(PersonalAchievementData destination)
    {
        foreach (var field in fields)
            field.SetValue(destination, field.GetValue(this));
    }
}

[Serializable]
public sealed class AdventureProgress
{
    public string id = "";
    public int reached; // Index of the last stage that was opened.
    public int cleared; // One bit for each difficulty.
    public float bestTime;
}

[Serializable]
public sealed class SaveData : PersonalAchievementData
{
    public SavedTouchControls touchControls = new();
    public int activeSlotIndex = -1;
    public int language = (int)GameLanguage.English;

    public int battleModeMatchMode = (int)BattleModeRules.MatchMode.SingleMatch;
    public int battleModeComputerLevel = (int)BattleModeComputerLevel.Normal;
    public int battleModeBattlesToWin = 3;
    public int battleModeRoundTimerMode = (int)BattleModeRules.RoundTimerMode.TwoMinutes;
    public int battleModeSuddenDeath = (int)BattleModeSuddenDeathSetting.On;
    public bool battleModeRevengeBomber = true;
    public int battleModeShufflePlayers;
    public bool battleModeDomino;
    public int battleModeThrowRange = 3;
    public int battleModeStageIndex = 1;
    public int battleVariant;
    public int battleLayoutSeed;
    // The stage file in play. Travels with the match settings, so every peer builds the same arena.
    public string battleCustomStage = "";
    public List<CustomStage> customStages = new();
    // Adventures are kept as their sharing codes. They are many times smaller than the plain text.
    public List<string> customAdventures = new();
    public RogueProfile rogue = new();
    public EndlessRecord endless = new();
    public List<AdventureProgress> adventureProgress = new();
    public List<CommunityPick> communityPicks = new(); // The last stages of other players that were played here.
    public string communityChosen = "";
    public string stageEditorMusic = "";
    public bool stageEditorTourSeen;
    public int stageEditorTouchButtons; // 0 = when the screen has room beside the picture, 1 = on, 2 = off
    // Work that was still open when the game closed.
    public string stageEditorDraft = "";
    public int battleModeMusicSelectionMask = 0;
    public int[] battleModePlayerControlModes =
    {
        (int)BattleModePlayerControlMode.Man,
        (int)BattleModePlayerControlMode.Com,
        (int)BattleModePlayerControlMode.Com,
        (int)BattleModePlayerControlMode.Com,
        (int)BattleModePlayerControlMode.Com,
        (int)BattleModePlayerControlMode.Com
    };
    public int[] battleModePlayerTeams =
    {
        (int)BattleModeRules.TeamId.Blue,
        (int)BattleModeRules.TeamId.Red,
        (int)BattleModeRules.TeamId.Green,
        (int)BattleModeRules.TeamId.Blue,
        (int)BattleModeRules.TeamId.Red,
        (int)BattleModeRules.TeamId.Green
    };

    public int player1SelectedSkin = (int)BomberSkin.Palette1;
    public int player2SelectedSkin = (int)BomberSkin.Palette2;
    public int player3SelectedSkin = (int)BomberSkin.Palette3;
    public int player4SelectedSkin = (int)BomberSkin.Palette4;
    public int player5SelectedSkin = (int)BomberSkin.Palette5;
    public int player6SelectedSkin = (int)BomberSkin.Palette17;
    public int player1SelectedCharacter = (int)BomberCharacter.Bomberman;
    public int player2SelectedCharacter = (int)BomberCharacter.Bomberman;
    public int player3SelectedCharacter = (int)BomberCharacter.Bomberman;
    public int player4SelectedCharacter = (int)BomberCharacter.Bomberman;
    public int player5SelectedCharacter = (int)BomberCharacter.Bomberman;
    public int player6SelectedCharacter = (int)BomberCharacter.Bomberman;

    public List<StageSlot> slots = new()
    {
        new StageSlot(),
        new StageSlot(),
        new StageSlot()
    };

    public List<SavedPlayerControls> controls = new()
    {
        new SavedPlayerControls { playerId = 1, active = true },
        new SavedPlayerControls { playerId = 2, active = false },
        new SavedPlayerControls { playerId = 3, active = false },
        new SavedPlayerControls { playerId = 4, active = false },
        new SavedPlayerControls { playerId = 5, active = false },
        new SavedPlayerControls { playerId = 6, active = false }
    };

    public List<BossRushDifficultyTimesSave> bossRushTimes = new();
    public int[] battleModeItemAmounts;
    public int[] battleModeLouieAmounts;
    public BattleModeHandicapSave battleModeHandicapGeneric = new();
    public BattleModeHandicapSave battleModeHandicapPowerZone = new();
    public bool battleModeHandicapPowerZoneInitialized;
    public BattleModeHandicapSave battleModeHandicapStage6 = new();
    public bool battleModeHandicapStage6Initialized;
    public SavedVideoSettings videoSettings = new();

    [Serializable]
    public sealed class BattleModeHandicapSave
    {
        public BattleModeHandicapPlayerSave[] players =
        {
            new(),
            new(),
            new(),
            new(),
            new(),
            new()
        };
    }

    [Serializable]
    public sealed class BattleModeHandicapPlayerSave
    {
        public int mountedLouie = (int)MountedType.None;
        public int life = 0;
        public int bombAmount = 1;
        public int blastRadius = 2;
        public int speedLevel = 2;
        public int bombType = (int)BattleModeHandicapBombType.Default;
        public bool punchBomb;
        public bool powerGlove;
        public bool lineBomb;
        public int movementAbility = (int)BattleModeHandicapMovementAbility.None;
        public bool fullFire;
        public bool destructiblePass;
    }
}

public enum BattleModeHandicapBombType
{
    Default = 0,
    Power = 1,
    Rubber = 2,
    Pierce = 3,
    Control = 4,
    Magnet = 5,
    Search = 6,
    Cherry = 7
}

public enum BattleModeHandicapMovementAbility
{
    None = 0,
    Kick = 1,
    BombPass = 2
}
