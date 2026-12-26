using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

// The jukebox of the stage creator: relaxed songs written for it, the songs of the
// other menus, and any audio file the player drops into the CustomMusic folder.
public static class StageMusic
{
    public const string None = "none", UserPrefix = "@";
    public static readonly string[] Relaxed =
    {
        "Lofi 1 - Blueprint Morning", "Lofi 2 - Soft Block Cafe", "Lofi 3 - Midnight Fuse",
        "Lofi 4 - Pixel Sandbox", "Lofi 5 - Louie Nap", "Lofi 6 - Rainy Workshop"
    };
    // Named after the screen where each one normally plays.
    public static readonly string[] Menus = { "Title", "Normal", "World", "Battle", "Online", "Achievements", "Controls", "BossRush" };

    // What a stage of an adventure may play. The last ones belong to bosses.
    public const string CampaignPrefix = "Stage ";
    public static readonly string[] Campaign =
        { "1-1", "1-2", "1-3", "1-4", "1-5", "2-1", "2-5", "3-2", "3-3", "3-4", "3-5", "3-6", "1-6", "2-6", "1-7", "2-7", "3-8" };

    public static bool IsStageSong(string song) => song != null && song.StartsWith(CampaignPrefix, StringComparison.Ordinal) &&
        Array.IndexOf(Campaign, song.Substring(CampaignPrefix.Length)) >= 0;

    // A stage without a choice plays along with its place in the adventure, or with its boss.
    public static StageSong OfStage(CustomStage stage, int index)
    {
        string song = IsStageSong(stage.song) ? stage.song : CampaignPrefix + (StageBoss.Kind)stage.boss switch
        {
            StageBoss.Kind.Bomber => index % 2 == 0 ? "1-6" : "2-6",
            StageBoss.Kind.ClownMask => "1-7", StageBoss.Kind.SunMask => "2-7", StageBoss.Kind.FreezerVenus => "3-8",
            _ => Campaign[index % 12]
        };
        return Resources.Load<StageSong>("StageEditor/Songs/" + song);
    }

    static readonly string[] extensions = { ".ogg", ".mp3", ".wav" };
    static AudioClip ownClip;
    static string playing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        ownClip = null;
        playing = null;
    }

    public static string Folder => Path.Combine(Path.GetDirectoryName(StageUserTiles.Root) ?? "", "CustomMusic");

    public static string Chosen
    {
        get => string.IsNullOrEmpty(SaveSystem.StageEditorMusic) ? Relaxed[0] : SaveSystem.StageEditorMusic;
        set => SaveSystem.StageEditorMusic = value;
    }

    public static List<string> All()
    {
        var songs = new List<string>(Relaxed);
        songs.AddRange(Menus);
        try
        {
            if (Directory.Exists(Folder))
            {
                var files = Directory.GetFiles(Folder);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string file in files)
                    if (songs.Count < 60 && Array.IndexOf(extensions, Path.GetExtension(file).ToLowerInvariant()) >= 0) songs.Add(UserPrefix + Path.GetFileName(file));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        songs.Add(None);
        return songs;
    }

    public static string Name(string song)
    {
        if (song == None) return StageText.Get("MusicNone");
        if (song.StartsWith(UserPrefix)) return Path.GetFileNameWithoutExtension(song.Substring(1));
        if (IsStageSong(song)) return StageText.Get("Stage") + " " + song.Substring(CampaignPrefix.Length);
        int dash = song.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? song.Substring(dash + 3) : StageText.Get("Music" + song);
    }

    // Keeps going when the same song is already on, for example when a dialog closes.
    public static IEnumerator Play(string choice)
    {
        var music = GameMusicController.Instance;
        if (!music || playing == choice) yield break;
        playing = choice;
        string song = choice;
        if (song == None) { music.StopMusic(); yield break; }
        if (song.StartsWith(UserPrefix))
        {
            string file = Path.Combine(Folder, song.Substring(1));
            if (File.Exists(file))
            {
                var type = Path.GetExtension(file).ToLowerInvariant() switch { ".mp3" => AudioType.MPEG, ".wav" => AudioType.WAV, _ => AudioType.OGGVORBIS };
                using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, type);
                yield return request.SendWebRequest();
                if (playing != choice) yield break;
                if (request.result == UnityWebRequest.Result.Success && DownloadHandlerAudioClip.GetContent(request) is { length: > 0 } clip)
                {
                    clip.name = song;
                    music.PlayMusic(clip, 0.5f);
                    if (ownClip) UnityEngine.Object.Destroy(ownClip);
                    ownClip = clip;
                    yield break;
                }
            }
            song = Relaxed[0];
        }
        var load = Resources.LoadAsync<StageSong>("StageEditor/Songs/" + song);
        yield return load;
        if (load.asset is not StageSong item || playing != choice) yield break;
        if (item.intro) music.PlayMusicIntroThenLoop(item.intro, item.volume, item.loop, item.volume);
        else music.PlayMusic(item.loop, item.volume);
    }

    public static void Leave()
    {
        playing = null;
        if (GameMusicController.Instance) GameMusicController.Instance.StopMusic();
    }
}
