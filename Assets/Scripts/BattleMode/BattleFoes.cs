using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Netcode;
using Mirror;
using UnityEngine;

namespace Assets.Scripts.Netcode
{
    // One picture of one enemy, as it stands on the screen of the server.
    public struct BattleFoePart
    {
        public byte foe, kind, part, look;
        public short sprite;
        public Vector2 place;
        public Color32 tint;
    }

    // Everything that shows at one moment. What is missing is gone.
    public struct BattleFoeView : NetworkMessage
    {
        public string scene;
        public double time;
        public BattleFoePart[] parts;
    }
}

// The enemies of a battle arena. They only exist where the match is decided, and against everybody.
// The other peers build no enemy: they draw the pictures that arrive.
public sealed class BattleFoes : MonoBehaviour
{
    const float SendSeconds = 0.05f;
    const byte Mirrored = 1, UpsideDown = 2;

    // The renderers and pictures of one kind, in an order that is the same on every peer.
    sealed class Kind
    {
        public string name;
        public SpriteRenderer[] renderers;
        public Sprite[] sprites;
        public Dictionary<Sprite, short> numbers;
    }

    sealed class Foe
    {
        public byte id, kind;
        public EnemyMovementController body;
        public SpriteRenderer[] renderers;
    }

    sealed class Drawing
    {
        public SpriteRenderer body;
        public Vector2 from, to;
        public float start, seconds;
        public bool seen;
    }

    GameManager game;
    readonly List<Kind> kinds = new();
    readonly List<Foe> foes = new();
    readonly Dictionary<int, Drawing> drawings = new();
    readonly List<BattleFoePart> parts = new();
    double lastTime = double.NegativeInfinity;
    float nextSend;
    byte nextId;
    bool awake, resting, showed;

    public static BattleFoes Current { get; private set; }

    // Where the living ones are, for the COMs.
    public IEnumerable<EnemyMovementController> Alive
    {
        get
        {
            foreach (var foe in foes) if (foe.body && foe.body.TryGetComponent<CharacterHealth>(out var health) && health.life > 0) yield return foe.body;
        }
    }

    // Where each one shows on this screen, for the checks between peers.
    internal IEnumerable<Vector2> Places() => NetSync.ShouldSimulateLocally
        ? Alive.Select(foe => (Vector2)foe.transform.position)
        : drawings.Where(item => item.Value.body.enabled).GroupBy(item => item.Key >> 8).Select(group => (Vector2)group.First().Value.body.transform.position);

    internal string Names() => string.Join("/", NetSync.ShouldSimulateLocally
        ? foes.Where(foe => foe.body).Select(foe => kinds[foe.kind].name).OrderBy(name => name, StringComparer.Ordinal)
        : drawings.Where(item => item.Value.body.enabled).GroupBy(item => item.Key >> 8).Select(group => group.First().Value.body.name.Split(' ')[0]).OrderBy(name => name, StringComparer.Ordinal));

    internal static void Create(GameManager game, IReadOnlyList<(Vector2Int cell, string kind)> places)
    {
        if (places.Count == 0) return;
        var stage = game.gameObject.AddComponent<BattleFoes>();
        stage.game = game;
        Current = stage;
        foreach (var (_, name) in places) stage.Learn(StageFoe.Load(name)?.prefab);
        if (!NetSync.ShouldSimulateLocally) return;
        // Under the stage, like the enemies that are placed by hand.
        var parent = game.groundTilemap.transform.parent.parent;
        foreach (var (cell, name) in places)
        {
            var prefab = StageFoe.Load(name)?.prefab;
            if (!prefab) continue;
            var enemy = AdventureStage.Spawn(prefab, BattleArenaLayout.CellCenter(cell.x, cell.y), parent).GetComponent<EnemyMovementController>();
            // It waits for the same signal as the players.
            enemy.enabled = false;
            stage.Follow(enemy);
        }
    }

    void OnDestroy()
    {
        if (Current == this) Current = null;
        foreach (var drawing in drawings.Values) if (drawing.body) Destroy(drawing.body.gameObject);
    }

    // ----- Kinds -----

    void Learn(GameObject prefab)
    {
        if (!prefab || kinds.Exists(kind => kind.name == prefab.name)) return;
        var kind = new Kind { name = prefab.name, renderers = prefab.GetComponentsInChildren<SpriteRenderer>(true), sprites = Pictures(prefab) };
        kind.numbers = new Dictionary<Sprite, short>();
        for (int i = 0; i < kind.sprites.Length; i++) kind.numbers[kind.sprites[i]] = (short)i;
        kinds.Add(kind);
        // A big one breaks into smaller ones.
        if (prefab.TryGetComponent<EnemyMovementController>(out var body) && body.SplitsOnDeath) Learn(body.Pieces);
    }

    // Every picture that the enemy may show, whichever of its parts holds it.
    internal static Sprite[] Pictures(GameObject prefab)
    {
        var found = new HashSet<Sprite>();
        foreach (var renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true)) if (renderer.sprite) found.Add(renderer.sprite);
        foreach (var part in prefab.GetComponentsInChildren<MonoBehaviour>(true))
            for (var type = part ? part.GetType() : null; type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType == typeof(Sprite)) { if (field.GetValue(part) is Sprite one && one) found.Add(one); }
                    else if (field.FieldType == typeof(Sprite[]) && field.GetValue(part) is Sprite[] many)
                        foreach (var sprite in many) if (sprite) found.Add(sprite);
                }
        return found.OrderBy(sprite => sprite.texture ? sprite.texture.name : "", StringComparer.Ordinal).ThenBy(sprite => sprite.name, StringComparer.Ordinal)
            .ThenBy(sprite => sprite.rect.x).ThenBy(sprite => sprite.rect.y).ToArray();
    }

    void Follow(EnemyMovementController enemy)
    {
        int kind = kinds.FindIndex(item => item.name == enemy.name.Replace("(Clone)", ""));
        if (kind < 0) return;
        foes.Add(new Foe { id = nextId++, kind = (byte)kind, body = enemy, renderers = enemy.GetComponentsInChildren<SpriteRenderer>(true).Take(kinds[kind].renderers.Length).ToArray() });
    }

    // ----- Where the match is decided -----

    void Update()
    {
        if (!NetSync.ShouldSimulateLocally) { Draw(); return; }
        if (!awake && !game.IntroIsRunning)
        {
            awake = true;
            foreach (var foe in foes) if (foe.body) foe.body.enabled = true;
        }
        if (awake && !resting && game.IsBattleRoundResolutionTriggered)
        {
            resting = true;
            foreach (var foe in foes) if (foe.body) foe.body.Rest();
        }
        foreach (var enemy in FrameObjectCache<EnemyMovementController>.Active())
            if (enemy && !foes.Exists(foe => foe.body == enemy)) Follow(enemy);
        foreach (var foe in foes) if (foe.body) Crush(foe.body);
        foes.RemoveAll(foe => !foe.body);
    }

    // The blocks of Sudden Death fall on them too.
    void Crush(EnemyMovementController enemy)
    {
        var walls = game.indestructibleTilemap;
        if (!walls.HasTile(walls.WorldToCell(enemy.transform.position))) return;
        if (enemy.TryGetComponent<CharacterHealth>(out var health) && health.life > 0) { health.life = 0; enemy.Kill(); }
    }

    void LateUpdate()
    {
        if (!NetSync.IsServer || !NetworkServer.active || NetworkServer.isLoadingScene || Time.unscaledTime < nextSend) return;
        nextSend = Time.unscaledTime + SendSeconds;
        parts.Clear();
        foreach (var foe in foes)
        {
            if (!foe.body) continue;
            for (int i = 0; i < foe.renderers.Length; i++)
            {
                var renderer = foe.renderers[i];
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy || !renderer.sprite) continue;
                if (!kinds[foe.kind].numbers.TryGetValue(renderer.sprite, out short number)) continue;
                parts.Add(new BattleFoePart { foe = foe.id, kind = foe.kind, part = (byte)i, sprite = number, place = renderer.transform.position,
                    look = (byte)((renderer.flipX ? Mirrored : 0) | (renderer.flipY ? UpsideDown : 0)), tint = renderer.color });
            }
        }
        if (parts.Count == 0 && !showed) return;
        showed = parts.Count > 0;
        BombermanNetworkManager.SendBattleFoes(new BattleFoeView { scene = gameObject.scene.name, time = NetworkTime.localTime, parts = parts.ToArray() });
    }

    // ----- Where it is only seen -----

    internal void Receive(BattleFoeView view)
    {
        if (view.time <= lastTime) return;
        float gap = double.IsNegativeInfinity(lastTime) ? SendSeconds : Mathf.Clamp((float)(view.time - lastTime), 0.02f, 0.25f);
        lastTime = view.time;
        foreach (var drawing in drawings.Values) drawing.seen = false;
        foreach (var part in view.parts ?? Array.Empty<BattleFoePart>())
        {
            if (part.kind >= kinds.Count) continue;
            var kind = kinds[part.kind];
            if (part.part >= kind.renderers.Length || part.sprite < 0 || part.sprite >= kind.sprites.Length) continue;
            int key = part.foe << 8 | part.part;
            bool fresh = !drawings.TryGetValue(key, out var drawing);
            if (fresh)
            {
                var source = kind.renderers[part.part];
                var body = new GameObject(kind.name + " " + part.foe).AddComponent<SpriteRenderer>();
                body.transform.SetParent(transform.parent, false);
                body.transform.localScale = source.transform.lossyScale;
                body.sharedMaterial = source.sharedMaterial;
                body.sortingLayerID = source.sortingLayerID;
                body.sortingOrder = source.sortingOrder;
                drawings[key] = drawing = new Drawing { body = body };
            }
            // A part that comes back appears where it is now.
            drawing.from = fresh || !drawing.body.enabled || (part.place - drawing.to).sqrMagnitude > 2.25f ? part.place : Place(drawing);
            drawing.to = part.place;
            drawing.start = Time.time;
            drawing.seconds = gap;
            drawing.seen = true;
            drawing.body.enabled = true;
            drawing.body.sprite = kind.sprites[part.sprite];
            drawing.body.flipX = (part.look & Mirrored) != 0;
            drawing.body.flipY = (part.look & UpsideDown) != 0;
            drawing.body.color = part.tint;
        }
        foreach (var drawing in drawings.Values) if (!drawing.seen) drawing.body.enabled = false;
        Draw();
    }

    static Vector2 Place(Drawing drawing) => Vector2.Lerp(drawing.from, drawing.to, (Time.time - drawing.start) / drawing.seconds);

    void Draw()
    {
        foreach (var drawing in drawings.Values) if (drawing.body.enabled) drawing.body.transform.position = Place(drawing);
    }
}
