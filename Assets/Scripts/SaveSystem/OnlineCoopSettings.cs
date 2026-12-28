using System;
using System.IO;
using UnityEngine;

public static partial class SaveSystem
{
    static SaveData coopOfflineData;
    public static SaveData PersonalProfile => coopOfflineData ?? Data;
    public static bool HasOnlineCoopSettings => coopOfflineData != null;

    public static void BeginOnlineCoopSettings()
    {
        EnsureLoaded();
        if (coopOfflineData != null) return;
        coopOfflineData = data;
        data = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(data));
    }

    // Only gameplay/progress travels over the network. Hardware bindings,
    // language, touch layout and video settings always belong to this machine.
    static SaveData GameplayCopy(SaveData source)
    {
        var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(source));
        copy.controls = null; copy.touchControls = null; copy.videoSettings = null;
        copy.language = 0;
        return copy;
    }

    public static ushort PersonalCharacterUnlockMask => UnlockProgress.CharacterUnlockMask(coopOfflineData ?? Data);

    // A room plays battles or the campaign. Sending both kinds of creations could pass the size limit.
    public static string CaptureRoomOwnerSave(bool? battle = null)
    {
        var copy = GameplayCopy(coopOfflineData ?? Data);
        if (battle == true) copy.customAdventures.Clear();
        if (battle == false) { copy.customStages.Clear(); copy.battleCustomStage = ""; }
        // Pictures from the owner's folder stay there. The others play with the standard tiles.
        foreach (var stage in copy.customStages) stage.DropUserTiles();
        DropUserTiles(copy.customAdventures);
        PackPicks(copy, battle);
        PersonalProfile.communityChosen = ""; // The room opens on it once.
        copy.stageEditorDraft = "";
        copy.battleCustomStage = CustomStage.FromJson(copy.battleCustomStage)?.DropUserTiles().ToJson() ?? "";
        return JsonUtility.ToJson(copy);
    }
    public static string CaptureRoomProgress()
    {
        var copy = GameplayCopy(Data);
        // The server already has the owner's stages. Progress updates go to everybody and stay small.
        copy.customStages = new System.Collections.Generic.List<CustomStage>();
        copy.customAdventures = new System.Collections.Generic.List<string>();
        copy.communityPicks = new System.Collections.Generic.List<CommunityPick>();
        copy.communityChosen = "";
        copy.stageEditorDraft = "";
        copy.battleCustomStage = "";
        if (HasOnlineBattleSettings)
        {
            var selections = BattleConfigurationData;
            copy.player1SelectedCharacter = selections.player1SelectedCharacter;
            copy.player2SelectedCharacter = selections.player2SelectedCharacter;
            copy.player3SelectedCharacter = selections.player3SelectedCharacter;
            copy.player4SelectedCharacter = selections.player4SelectedCharacter;
            copy.player5SelectedCharacter = selections.player5SelectedCharacter;
            copy.player6SelectedCharacter = selections.player6SelectedCharacter;
            copy.player1SelectedSkin = selections.player1SelectedSkin;
            copy.player2SelectedSkin = selections.player2SelectedSkin;
            copy.player3SelectedSkin = selections.player3SelectedSkin;
            copy.player4SelectedSkin = selections.player4SelectedSkin;
            copy.player5SelectedSkin = selections.player5SelectedSkin;
            copy.player6SelectedSkin = selections.player6SelectedSkin;
        }
        return JsonUtility.ToJson(copy);
    }

    public static bool ApplyRoomProgress(string json, bool persistOwner)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 131072) return false;
        SaveData incoming;
        try { incoming = JsonUtility.FromJson<SaveData>(json); }
        catch (ArgumentException) { return false; }
        if (incoming == null || incoming.slots == null || incoming.slots.Count != 3) return false;
        BeginOnlineCoopSettings();
        incoming.controls = data.controls; incoming.touchControls = data.touchControls;
        incoming.videoSettings = data.videoSettings; incoming.language = data.language;
        NormalizeProfile(incoming, roomSelections: true);
        data = incoming;
        onlineBattleData = data;
        if (persistOwner)
        {
            var saved = GameplayCopy(incoming);
            saved.controls = coopOfflineData.controls; saved.touchControls = coopOfflineData.touchControls;
            saved.videoSettings = coopOfflineData.videoSettings; saved.language = coopOfflineData.language;
            saved.customStages = coopOfflineData.customStages; saved.battleCustomStage = coopOfflineData.battleCustomStage;
            saved.customAdventures = coopOfflineData.customAdventures;
            saved.communityPicks = coopOfflineData.communityPicks; saved.communityChosen = "";
            saved.stageEditorMusic = coopOfflineData.stageEditorMusic; saved.stageEditorTourSeen = coopOfflineData.stageEditorTourSeen;
            saved.stageEditorTouchButtons = coopOfflineData.stageEditorTouchButtons;
            saved.stageEditorDraft = coopOfflineData.stageEditorDraft;
            saved.rogue = coopOfflineData.rogue; // Every player keeps their own book of runs.
            coopOfflineData.CopyAchievementsTo(saved);
            saved.player1SelectedCharacter = coopOfflineData.player1SelectedCharacter;
            saved.player1SelectedSkin = coopOfflineData.player1SelectedSkin;
            coopOfflineData = saved;
            try
            {
                EnsureDirectoryExists();
                File.WriteAllText(SaveFilePath, JsonUtility.ToJson(saved, true), System.Text.Encoding.UTF8);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Debug.LogWarning("[SaveSystem] Online owner save failed: " + error.Message); }
        }
        return true;
    }

    public static void RememberPersonalSelection(BomberCharacter character, BomberSkin skin)
    {
        var profile = PersonalProfile;
        // The Roguelike mode opens characters that the other modes may still hide.
        if (!UnlockProgress.IsCharacterUnlocked(character, profile)) return;
        if (profile.player1SelectedCharacter == (int)character && profile.player1SelectedSkin == (int)skin)
            return;
        profile.player1SelectedCharacter = (int)character;
        profile.player1SelectedSkin = (int)skin;
        SavePersonalProfile();
    }

    public static void SavePersonalProfile()
    {
        if (coopOfflineData == null) { Save(); return; }
        EnsureDirectoryExists();
        File.WriteAllText(SaveFilePath, JsonUtility.ToJson(coopOfflineData, true), System.Text.Encoding.UTF8);
    }

    public static void EndOnlineCoopSettings()
    {
        if (coopOfflineData == null) return;
        data = coopOfflineData;
        coopOfflineData = null;
    }
}
