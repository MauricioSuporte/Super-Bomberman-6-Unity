using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Assets.Scripts.Netcode;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public sealed class CommunityList
{
    public int total, page, pageSize = 12, mine, limit = 20;
    public List<CommunityStage> stages = new();
    public int Pages => Mathf.Max(1, Mathf.CeilToInt(total / (float)Mathf.Max(1, pageSize)));
}

// What the player is looking for.
public sealed class CommunityQuery
{
    public static readonly string[] Kinds = { "", CommunityStage.Adventure, CommunityStage.Battle };
    public static readonly string[] Sorts = { "hot", "new", "likes", "plays", "easy", "hard", "random" };
    public const string Recent = "recent"; // Lives on this device and needs no connection.
    public static readonly string[] Shows = { "all", "unplayed", "uncleared", "liked", "mine", Recent };

    public int kind, sort, show, page, seed;
    public string text = "", author = "", authorName = "";

    public string Path => "stages?kind=" + Kinds[kind] + "&sort=" + Sorts[sort] + "&show=" + Shows[show] + "&page=" + page + "&seed=" + seed +
        "&q=" + Uri.EscapeDataString(text) + "&author=" + Uri.EscapeDataString(author);
}

// Talks to the service that also lists the rooms. No request carries a game version: the list belongs to all of them.
public sealed class CommunityApi : MonoBehaviour
{
    [Serializable]
    sealed class Body
    {
        public string name = "", author = "", kind = "", code = "", run = "", player = "";
        public int proof, best;
        public bool liked;
    }

    [Serializable]
    public sealed class Answer
    {
        public string error = "", run = "";
        public bool record;
        public CommunityStage stage;
    }

    static CommunityApi instance;
    static string url;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { instance = null; url = null; }

    static CommunityApi Instance
    {
        get
        {
            if (instance) return instance;
            instance = new GameObject("Community").AddComponent<CommunityApi>();
            DontDestroyOnLoad(instance.gameObject);
            return instance;
        }
    }

    static string Url
    {
        get
        {
            if (url != null) return url;
            var config = Resources.Load<TextAsset>("OnlineRoomDirectory");
            return url = OnlineRoomRules.DirectoryUrl(config ? JsonUtility.FromJson<OnlineDirectorySettings>(config.text).directoryUrl : "");
        }
    }

    // Every answer brings a reason when it fails: a word that has a text in the four languages.
    public static void List(CommunityQuery query, Action<CommunityList, string> done) => Send(query.Path, null, (text, error) =>
    {
        var list = error.Length > 0 ? null : Read<CommunityList>(text);
        if (list?.stages == null) { done(null, error.Length > 0 ? error : "offline"); return; }
        list.stages.RemoveAll(stage => stage == null || !stage.Normalize());
        done(list, "");
    });

    public static void Get(string stage, Action<Answer> done) => Send("stages/" + Uri.EscapeDataString(stage), null, Answered(done));

    public static void Publish(string name, string author, string kind, string code, int proof, Action<Answer> done) =>
        Send("publish", new Body { name = name, author = author, kind = kind, code = code, proof = proof }, Answered(done), 20);

    public static void Like(string stage, bool liked, Action<Answer> done) => Send($"stages/{stage}/like", new Body { liked = liked }, Answered(done));
    public static void Report(string stage, Action<Answer> done) => Send($"stages/{stage}/report", new Body(), Answered(done));
    public static void Remove(string stage, Action<Answer> done) => Send($"stages/{stage}/delete", new Body(), Answered(done));
    public static void Start(string stage, Action<Answer> done) => Send($"stages/{stage}/start", new Body(), Answered(done));
    public static void Clear(string stage, string run, int best, string player, Action<Answer> done) =>
        Send($"stages/{stage}/clear", new Body { run = run, best = best, player = player }, Answered(done));

    public static void After(float seconds, Action then)
    {
        Instance.StartCoroutine(Wait());
        IEnumerator Wait()
        {
            yield return new WaitForSecondsRealtime(seconds);
            then();
        }
    }

    static Action<string, string> Answered(Action<Answer> done) => (text, error) =>
    {
        var answer = Read<Answer>(text) ?? new Answer();
        answer.error = error;
        if (answer.stage != null && !answer.stage.Normalize()) answer.stage = null;
        done(answer);
    };

    static T Read<T>(string text) where T : class
    {
        if (string.IsNullOrEmpty(text)) return null;
        try { return JsonUtility.FromJson<T>(text); }
        catch (ArgumentException) { return null; }
    }

    static void Send(string path, Body body, Action<string, string> done, int timeout = 8)
    {
        if (Url.Length == 0) { done("", "offline"); return; }
        Instance.StartCoroutine(Run());

        IEnumerator Run()
        {
            using var request = new UnityWebRequest(Url + "/community/" + path, body == null ? "GET" : "POST");
            if (body != null) request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("X-Player-Key", CommunityBook.Key);
            request.timeout = timeout;
            yield return request.SendWebRequest();
            string text = request.downloadHandler.text;
            string error = request.result == UnityWebRequest.Result.Success ? ""
                : request.result == UnityWebRequest.Result.ProtocolError ? Read<Answer>(text)?.error : "offline";
            if (error == null || error.Length > 0 && !StageText.Has("Community_" + error)) error = "offline";
            done(text, error);
        }
    }
}
