using System;
using UnityEngine;

// The list of enemies for the editor: names and one picture of each, without their prefabs.
public sealed class StageFoes : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        public string id, title;
        public int world; // Where the campaign meets it first.
        public Sprite icon;
    }

    public Entry[] entries = Array.Empty<Entry>();
    public Sprite[] giants = Array.Empty<Sprite>(); // In the order of StageBoss.Kind, after the bomber.

    static StageFoes loaded;
    public static StageFoes All => loaded ? loaded : loaded = Resources.Load<StageFoes>("StageEditor/Enemies");

    public static Entry Find(string id) => id == null || !All ? null : Array.Find(All.entries, item => item.id == id);
    public static Sprite Icon(string id) => Find(id)?.icon;
    public static string Title(string id) => Find(id)?.title ?? id;
}
