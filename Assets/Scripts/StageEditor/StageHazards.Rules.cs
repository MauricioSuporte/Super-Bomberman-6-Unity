using System.Collections.Generic;
using Assets.Scripts.Netcode;
using StageAssets;
using UnityEngine;
using Random = UnityEngine.Random;

// Rules and weather with a job. They only use small pictures that are already loaded.
public sealed partial class StageHazards
{
    internal const float QuakeWarning = 2.5f;
    const float BoltWarning = 1.6f, GustWarning = 2f, GustSeconds = 1f, FarewellWarning = 1f;
    internal const int FarewellRadius = 2;
    const int Bits = 26, ItemLimit = 6;

    static readonly ItemType[] gifts =
    {
        ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.ExtraBomb, ItemType.BlastRadius, ItemType.SpeedIncrese,
        ItemType.SpeedIncrese, ItemType.BombKick, ItemType.BombPunch, ItemType.PowerGlove
    };

    sealed class Mark { public SpriteRenderer body; public float end; }

    readonly List<SpriteRenderer> torches = new();
    internal Transform[] Torches => torches.ConvertAll(item => item.transform).ToArray();
    readonly List<Mark> marks = new(), bolts = new();
    readonly List<(Vector3Int[] cells, float at)> storms = new();
    readonly List<(Vector3Int cell, float at)> farewells = new();
    readonly Dictionary<MovementController, bool> living = new();
    readonly List<Vector3Int> open = new();

    float nextBolt, nextGust, nextQuake, nextFire, nextItem;
    float gustAt = -10f, quakeAt = -10f, flashAt = -10f, glowAt = -10f;
    bool gustDone = true, quakeDone = true;
    Vector2Int gust;
    SpriteRenderer screen;
    SpriteRenderer[] bits;
    Sprite dot;
    // Around the middle, so that one is always close to where the players look.
    static readonly Vector2[] arrowPlaces = { Vector2.zero, new(-4f, 3f), new(4f, 3f), new(-4f, -3f), new(4f, -3f) };
    SpriteRenderer[] arrows;
    static Sprite windArrow;
    Transform shaken;
    Vector3 shift;

    // Never before the first blocks are gone.
    void ConfigureRules()
    {
        float now = Time.time;
        nextBolt = now + Random.Range(6f, 9f);
        nextGust = now + Random.Range(9f, 13f);
        nextQuake = now + Random.Range(14f, 20f);
        nextFire = now + 20f;
        nextItem = now + Random.Range(8f, 12f);
        var stage = map.Stage;
        if (!stage.Has(CustomStage.Effect.Thunder) && !stage.Has(CustomStage.Effect.Wind) && !stage.Has(CustomStage.Rule.FireGrows)) return;
        dot = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1f);
        screen = Draw("Flash", Center(Cell(CustomStage.Width / 2, CustomStage.Height / 2)), dot, 90);
        screen.transform.localScale = new Vector3(CustomStage.Width + 4, CustomStage.Height + 4, 1f);
        screen.enabled = false;
        if (!stage.Has(CustomStage.Effect.Wind)) return;
        bits = new SpriteRenderer[Bits];
        for (int i = 0; i < Bits; i++)
        {
            bits[i] = Draw("Wind", default, dot, 40);
            bits[i].color = new Color(1f, 1f, 1f, 0.55f);
            bits[i].enabled = false;
        }
        // Over the blocks and under the bombs and everybody who walks.
        arrows = System.Array.ConvertAll(arrowPlaces, _ => Draw("Wind arrow", default, WindArrow(), 2));
        foreach (var arrow in arrows) arrow.enabled = false;
    }

    // A little longer than a tile, yellow inside a dark line: it stands out on every floor. Points to the right.
    static Sprite WindArrow()
    {
        if (windArrow) return windArrow;
        const int Size = 20, Line = 1;
        static bool Inside(int x, int y)
        {
            float up = Mathf.Abs(y - 9.5f);
            return x is >= 1 and < 10 && up < 3f || x is >= 10 and < 19 && up < 19 - x;
        }
        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            bool near = false;
            for (int dy = -Line; dy <= Line; dy++) for (int dx = -Line; dx <= Line; dx++) near |= Inside(x + dx, y + dy);
            texture.SetPixel(x, y, Inside(x, y) ? y < 9 ? new Color32(255, 176, 32, 255) : new Color32(255, 224, 64, 255) : near ? new Color32(20, 24, 56, 255) : new Color32(0, 0, 0, 0));
        }
        texture.Apply();
        return windArrow = Sprite.Create(texture, new Rect(0f, 0f, Size, Size), Vector2.one * 0.5f, 16f);
    }

    // ----- Decisions of the server -----

    void TickRules(float now)
    {
        var stage = map.Stage;
        if (stage.Has(CustomStage.Effect.Thunder)) TickThunder(now);
        if (stage.Has(CustomStage.Effect.Wind)) TickWind(now);
        if (stage.Has(CustomStage.Rule.Quake)) TickQuake(now);
        if (stage.Has(CustomStage.Rule.FireGrows) && now >= nextFire)
        {
            nextFire = now + 20f;
            foreach (var player in World3RoomProgressionController.GetPlayers())
                if (OnFoot(player) && player.TryGetComponent<BombController>(out var bomber) && bomber.explosionRadius < PlayerPersistentStats.MaxExplosionRadius)
                {
                    bomber.explosionRadius++;
                    // The panel on top reads the kept numbers.
                    if (player.TryGetComponent<PlayerIdentity>(out var identity)) PlayerPersistentStats.StageApplyPickup(identity.playerId, ItemType.BlastRadius);
                }
            Raise(Act.Fire);
        }
        if (stage.Has(CustomStage.Rule.Farewell)) TickFarewell(now);
        if (stage.Has(CustomStage.Rule.ItemRain) && now >= nextItem) { nextItem = now + Random.Range(8f, 12f); DropItem(); }
    }

    void TickThunder(float now)
    {
        if (now >= nextBolt)
        {
            nextBolt = now + Random.Range(6f, 9f);
            OpenCells();
            var cells = new Vector3Int[Mathf.Min(3, open.Count)];
            for (int i = 0; i < cells.Length; i++)
            {
                int pick = Random.Range(0, open.Count);
                cells[i] = open[pick];
                open.RemoveAt(pick);
                game.ArenaWarnings?.Announce(Tile(cells[i]), now, BoltWarning, 0.35f);
            }
            if (cells.Length > 0) { storms.Add((cells, now + BoltWarning)); Raise(Act.Bolt, path: cells); }
        }
        for (int i = storms.Count - 1; i >= 0; i--)
        {
            if (now < storms[i].at) continue;
            var cells = storms[i].cells;
            storms.RemoveAt(i);
            foreach (var cell in cells)
                if (!walls.HasTile(cell) && AnySource() is { } source && source) source.StrikeTileForEffect(Center(cell), 0.25f);
        }
    }

    void OpenCells()
    {
        open.Clear();
        for (int y = 0; y < CustomStage.Height; y++)
        for (int x = 0; x < CustomStage.Width; x++)
            if (!walls.HasTile(Cell(x, y))) open.Add(Cell(x, y));
    }

    Vector2Int Tile(Vector3Int cell) => Vector2Int.RoundToInt((Vector2)Center(cell));

    void TickWind(float now)
    {
        if (now >= nextGust)
        {
            nextGust = now + Random.Range(9f, 13f);
            Raise(Act.Gust, direction: (Vector2)(Random.Range(0, 4) switch { 0 => Vector2Int.up, 1 => Vector2Int.right, 2 => Vector2Int.down, _ => Vector2Int.left }));
        }
        if (gustDone || now < gustAt) return;
        gustDone = true;
        bombs.Clear();
        foreach (var bomb in Bomb.ActiveBombs) if (bomb && bomb.isActiveAndEnabled && !bomb.HasExploded) bombs.Add(bomb);
        // The one in front leaves first and does not hold the others back.
        bombs.Sort((a, b) => Vector2.Dot(b.GetLogicalPosition(), gust).CompareTo(Vector2.Dot(a.GetLogicalPosition(), gust)));
        foreach (var bomb in bombs)
        {
            if (!bomb.Owner || !bomb.Owner.TryGetComponent<MovementController>(out var owner)) continue;
            bomb.StartKick(gust, owner.tileSize, owner.obstacleMask, blocks);
        }
        bombs.Clear();
    }

    // Seconds until the wind takes every bomb, and which way. Infinity when the air is calm.
    internal float GustSecondsLeft(out Vector2Int direction)
    {
        direction = gust;
        return !gustDone && Time.time < gustAt ? gustAt - Time.time : float.PositiveInfinity;
    }

    void TickQuake(float now)
    {
        if (now >= nextQuake)
        {
            nextQuake = now + Random.Range(14f, 20f);
            Raise(Act.Quake);
        }
        if (quakeDone || now < quakeAt) return;
        quakeDone = true;
        BlowBombs(_ => true);
    }

    // The quake sets off every bomb on the floor at the same moment.
    internal float QuakeSecondsLeft => !quakeDone && Time.time < quakeAt ? quakeAt - Time.time : float.PositiveInfinity;

    void TickFarewell(float now)
    {
        foreach (var player in World3RoomProgressionController.GetPlayers())
        {
            if (!player || !player.CompareTag("Player")) continue;
            living.TryGetValue(player, out bool was);
            living[player] = !player.isDead;
            if (!was || !player.isDead) continue;
            var cell = floor.WorldToCell(Position(player));
            if (!InBounds(cell) || walls.HasTile(cell)) continue;
            farewells.Add((cell, now + FarewellWarning));
            Announce(cell, FarewellRadius, now, FarewellWarning);
            Raise(Act.Farewell, cell);
        }
        for (int i = farewells.Count - 1; i >= 0; i--)
        {
            if (now < farewells[i].at) continue;
            var cell = farewells[i].cell;
            farewells.RemoveAt(i);
            if (walls.HasTile(cell) || AnySource() is not { } source || !source) continue;
            source.PlayExplosionSfxExclusive(speaker, FarewellRadius);
            source.SpawnExplosionCrossForEffect(Center(cell), FarewellRadius, pierce: false);
        }
    }

    void Announce(Vector3Int cell, int radius, float now, float delay)
    {
        if (game.ArenaWarnings == null) return;
        game.ArenaWarnings.Announce(Tile(cell), now, delay, 0.5f);
        foreach (var step in new[] { Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left })
            for (int i = 1; i <= radius && !walls.HasTile(cell + step * i); i++)
                game.ArenaWarnings.Announce(Tile(cell + step * i), now, delay, 0.5f);
    }

    void DropItem()
    {
        if (FindObjectsByType<ItemPickup>().Length >= ItemLimit) return;
        OpenCells();
        AutoItemDatabase.BuildIfNeeded();
        var prefab = AutoItemDatabase.Get(gifts[Random.Range(0, gifts.Length)]);
        for (int tries = 0; prefab && tries < 12 && open.Count > 0; tries++)
        {
            var cell = open[Random.Range(0, open.Count)];
            if (blocks.HasTile(cell) || Gimmick(cell) != CustomStage.Empty || !game.TryReserveItemSpawnCell(cell)) continue;
            var item = Instantiate(prefab, Center(cell), Quaternion.identity);
            NetSpawn.Server(item.gameObject);
            return;
        }
    }

    // ----- Drawing on every peer -----

    void PresentRule(Act act, Vector3Int cell, Vector2 direction, float value, Vector3Int[] path)
    {
        float now = Time.time;
        switch (act)
        {
            case Act.Bolt:
                if (path == null) return;
                foreach (var target in path)
                {
                    marks.Add(new Mark { body = Draw("Target", Center(target), rocketTarget[0], MarkOrder(target)), end = now + BoltWarning });
                    // A column of sparks, from the sky to the floor.
                    for (int i = 0; i < 4; i++)
                    {
                        var bolt = Draw("Bolt", Center(target) + Vector3.up * i, lightning[i & 1], 14);
                        bolt.transform.rotation = Quaternion.Euler(0, 0, 90);
                        bolt.enabled = false;
                        bolts.Add(new Mark { body = bolt, end = now + BoltWarning + 0.3f });
                    }
                }
                flashAt = now + BoltWarning;
                break;
            case Act.Gust:
                gust = Vector2Int.RoundToInt(direction);
                gustAt = now + GustWarning;
                gustDone = false;
                break;
            case Act.Quake:
                quakeAt = now + QuakeWarning;
                quakeDone = false;
                Play(quakeSfx);
                QuakeAlarm.Ring(QuakeWarning);
                break;
            case Act.Fire:
                glowAt = now;
                Play(crackSfx);
                break;
            case Act.Farewell:
                marks.Add(new Mark { body = Draw("Farewell", Center(cell), rocketTarget[0], MarkOrder(cell)), end = now + FarewellWarning });
                break;
        }
    }

    void DrawRules(float now)
    {
        for (int i = marks.Count - 1; i >= 0; i--)
        {
            if (now < marks[i].end) { marks[i].body.sprite = Frame(rocketTarget, marks[i].end - now); continue; }
            Destroy(marks[i].body.gameObject);
            marks.RemoveAt(i);
        }
        for (int i = bolts.Count - 1; i >= 0; i--)
        {
            var bolt = bolts[i];
            if (now >= bolt.end) { Destroy(bolt.body.gameObject); bolts.RemoveAt(i); continue; }
            bool on = now >= bolt.end - 0.3f;
            if (on && !bolt.body.enabled && i == bolts.Count - 1) Play(thunderSfx);
            bolt.body.enabled = on;
            if (on) bolt.body.sprite = lightning[((int)(now * 20f) + i) & 1];
        }
        if (screen)
        {
            // A soft glow. Strong flashes are unpleasant and can be unsafe.
            float flash = now - flashAt, glow = now - glowAt;
            float alpha = flash is >= 0f and < 0.4f ? 0.3f * (1f - flash / 0.4f) : glow < 0.8f ? 0.22f * (1f - glow / 0.8f) : 0f;
            screen.enabled = alpha > 0f;
            screen.color = flash is >= 0f and < 0.4f ? new Color(0.85f, 0.92f, 1f, alpha) : new Color(1f, 0.45f, 0.1f, alpha);
        }
        if (bits != null) DrawWind(now);
        Shake(now < quakeAt && !quakeDone, now);
    }

    void DrawWind(float now)
    {
        bool on = now > gustAt - GustWarning && now < gustAt + GustSeconds;
        float speed = now < gustAt ? 9f : 18f;
        // They blink and walk towards the side where the bombs will go, and stay while the wind blows.
        bool points = on && (now >= gustAt || Mathf.Repeat(now, 0.4f) < 0.28f);
        var middle = Center(Cell(CustomStage.Width / 2, CustomStage.Height / 2));
        for (int i = 0; i < arrows.Length; i++)
        {
            if (arrows[i].enabled != points) arrows[i].enabled = points;
            if (!points) continue;
            arrows[i].transform.rotation = Quaternion.Euler(0, 0, gust.x > 0 ? 0 : gust.y > 0 ? 90 : gust.x < 0 ? 180 : 270);
            arrows[i].transform.position = middle + (Vector3)(arrowPlaces[i] + (Vector2)gust * ((Mathf.Floor(now / 0.4f) % 3f - 1f) * 0.5f));
        }
        var corner = Center(Cell(0, CustomStage.Height - 1)) - new Vector3(0.5f, 0.5f);
        for (int i = 0; i < Bits; i++)
        {
            var bit = bits[i];
            if (bit.enabled != on) bit.enabled = on;
            if (!on) continue;
            float along = Mathf.Repeat(i * 3.71f + now * speed * (0.8f + i % 4 * 0.1f), 1000f), across = i * 5.37f;
            bool sideways = gust.x != 0;
            if ((sideways ? gust.x : gust.y) < 0) along = -along;
            bit.transform.localScale = sideways ? new Vector3(0.75f, 0.0625f, 1f) : new Vector3(0.0625f, 0.75f, 1f);
            bit.transform.position = corner + new Vector3(Mathf.Repeat(sideways ? along : across, CustomStage.Width),
                Mathf.Repeat(sideways ? across : along, CustomStage.Height));
        }
    }

    // One pixel to each side. The view goes back to its place afterwards.
    void Shake(bool on, float now)
    {
        if (!on) { CalmCamera(); return; }
        if (!shaken)
        {
            if (!Camera.main || Application.isBatchMode) return;
            shaken = Camera.main.transform;
        }
        var next = new Vector3(((int)(now * 20f) & 1) == 0 ? 0.0625f : -0.0625f, 0f, 0f);
        shaken.position += next - shift;
        shift = next;
    }

    void CalmCamera()
    {
        if (shaken) shaken.position -= shift;
        shaken = null;
        shift = default;
    }
}
