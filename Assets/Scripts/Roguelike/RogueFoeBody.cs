using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Netcode;
using UnityEngine;

// The life of an enemy in points, its armor, its bar, and the tricks of the elites and bosses.
public sealed class RogueFoeBody : MonoBehaviour
{
    public const int LayerPoints = 40;
    const float BarPixels = 14f, Pixel = 1f / 16f;

    // The last layer is the warmest. More life begins with colder colors.
    static readonly Color[] layers =
    {
        new Color32(232, 40, 40, 255), new Color32(255, 132, 24, 255), new Color32(168, 220, 48, 255), new Color32(40, 200, 144, 255),
        new Color32(48, 136, 248, 255), new Color32(88, 88, 232, 255), new Color32(168, 80, 224, 255)
    };
    static readonly Color armorColor = new Color32(255, 220, 48, 255);

    public static readonly List<RogueFoeBody> All = new();

    public CharacterHealth Health { get; private set; }
    public EnemyMovementController Movement { get; private set; }
    public bool Elite { get; private set; }
    public bool Boss { get; private set; }
    public int Armor { get; private set; }
    public int FullLife { get; private set; }
    public float Astray { get; set; } // Seconds outside the arena.
    public int LastBy { get; set; } // The player who hurt it last.
    public bool Stunned => TryGetComponent<StunReceiver>(out var stun) && stun.IsStunned;
    public bool Burning => burnLeft > 0f;
    int fullArmor;
    RogueStats tricks;
    float barHeight, baseSpeed, burnLeft, burnPerSecond, burnTick;
    bool small, raging, shielded, called, paid, cheated;
    int anger;
    int cost;
    float[] nextTrick;
    float shieldUntil;
    RogueSnapshot.Foe kept; // Set for one that comes back with a run that goes on.
    Transform bar;
    SpriteRenderer back, under, fill, plate, bubble;
    int shownLife = -1, shownArmor = -1;

    public static void Adopt(EnemyMovementController enemy)
    {
        if (!RogueRun.Active || !NetSync.ShouldSimulateLocally || enemy.TryGetComponent<RogueFoeBody>(out _)) return;
        // Louies and other things that move like enemies are not enemies.
        if (enemy.gameObject.layer != LayerMask.NameToLayer("Enemy")) return;
        enemy.gameObject.AddComponent<RogueFoeBody>().Movement = enemy;
    }

    public static RogueFoeBody AdoptBoss(GameObject bomber, RogueSnapshot.Foe kept = null)
    {
        var body = bomber.AddComponent<RogueFoeBody>();
        body.Boss = true;
        body.kept = kept;
        body.Prepare(RogueBalance.At(RogueContent.Balance.bossHp, RogueRun.World - 1) / RogueBalance.At(RogueContent.Balance.hpScale, RogueRun.State.room), 0);
        body.Health.hitInvulnerableDuration = 1f;
        return body;
    }

    // ----- A run that goes on later -----

    internal void Return(RogueSnapshot.Foe foe) => kept = foe;

    // Null for one that is already gone. Who still has to fall apart comes back for a last blow.
    internal RogueSnapshot.Foe Portray()
    {
        if (!Health) return null;
        bool gone = Health.IsDead || Health.life <= 0;
        if (gone && !(Movement && Movement.SplitsOnDeath)) return null;
        return new RogueSnapshot.Foe
        {
            kind = gameObject.name.Replace("(Clone)", ""), place = transform.position, life = Mathf.Max(1, Health.life), full = FullLife, armor = Armor, fullArmor = fullArmor,
            speed = Boss && TryGetComponent<MovementController>(out var walk) ? walk.SpeedInternal : 0, boss = Boss, elite = Elite, small = small, called = called || gone, raging = raging, cheated = cheated,
            safe = Health.SafeSeconds, shield = shielded ? Mathf.Max(0f, shieldUntil - Time.time) : 0f, tricks = nextTrick ?? System.Array.Empty<float>()
        };
    }

    void ComeBack()
    {
        FullLife = Mathf.Max(1, kept.full);
        Health.life = Mathf.Clamp(kept.life, 1, FullLife);
        fullArmor = Mathf.Max(0, kept.fullArmor);
        Armor = Mathf.Clamp(kept.armor, 0, fullArmor);
        if (Boss)
        {
            var saved = PlayerPersistentStats.Get(StageBoss.PlayerId);
            saved.Life = Health.life;
            if (kept.speed > 0 && TryGetComponent<MovementController>(out var walk)) { walk.ApplySpeedInternal(kept.speed); saved.SpeedInternal = walk.SpeedInternal; }
        }
        cheated = kept.cheated;
        if (kept.raging) Rage(false);
        if (kept.safe > 0f) Health.StartTemporaryInvulnerability(Mathf.Min(kept.safe, 3f));
    }

    public static bool Hunts(EnemyMovementController enemy) =>
        RogueRun.Active && enemy.TryGetComponent<RogueFoeBody>(out var body) && body.Elite && RogueDirector.Instance && RogueDirector.Instance.Fighting;

    // In a run and in the endless mode everybody but the rivals and the ones that split dies like the enemies of the first two worlds of the Normal Game: the same smoke, the same sound.
    public const float SmokeSeconds = 0.7f;
    static EnemyMovementController smokeModel;

    public static bool DiesInSmoke(EnemyMovementController enemy) =>
        !enemy.SplitsOnDeath && (EndlessRun.Active || RogueRun.Active && enemy.TryGetComponent<RogueFoeBody>(out var body) && !body.Boss);

    public static bool GoUpInSmoke(EnemyMovementController enemy, AudioSource speaker)
    {
        if (!DiesInSmoke(enemy)) return false;
        if (!smokeModel && StageFoe.Load("Springer") is { } foe && foe.prefab) smokeModel = foe.prefab.GetComponent<EnemyMovementController>();
        if (!smokeModel || !smokeModel.spriteDeath) return false;
        foreach (var pose in enemy.GetComponentsInChildren<AnimatedSpriteRenderer>(true)) pose.enabled = false;
        foreach (var picture in enemy.GetComponentsInChildren<SpriteRenderer>(true)) picture.enabled = false;
        // A piece of its own, so nothing of the enemy can hide it or cut it short.
        var smoke = Instantiate(smokeModel.spriteDeath, enemy.transform.position + smokeModel.spriteDeath.transform.localPosition, Quaternion.identity, enemy.transform.parent);
        smoke.name = "Smoke";
        smoke.loop = false;
        smoke.idle = false;
        smoke.animationTime = 0.1f;
        smoke.enabled = true;
        if (smoke.TryGetComponent<SpriteRenderer>(out var renderer)) renderer.enabled = true;
        Destroy(smoke.gameObject, SmokeSeconds);
        if (smokeModel.deathSfx) GameAudioSettings.PlaySfx(speaker, smokeModel.deathSfx);
        return true;
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        if (Boss || Health) return;
        if (kept != null) (small, called, Elite) = (kept.small, kept.called, kept.elite);
        var kind = RogueDirector.KindOf(gameObject.name);
        // The one that waits on the place of the elite is the elite.
        cost = kind?.cost ?? 0;
        if (kept == null) Elite = RogueRun.IsElite && RogueDirector.Instance && RogueDirector.Instance.ClaimElite(transform.position, out var elite) && (kind = elite) != null;
        else if (Elite) kind = RogueRun.Plan?.eliteFoe ?? kind;
        if (Elite && kind != null) Prepare(RogueBalance.At(RogueContent.Balance.eliteHp, RogueRun.World - 1) / RogueBalance.At(RogueContent.Balance.hpScale, RogueRun.State.room) * kind.hp / 100f, kind.armor);
        else Prepare(kind?.hp ?? 10, (kind?.armor ?? 0) + (RogueRun.Plan?.extraArmor ?? 0));
    }

    public void BeSmall() => small = true;
    public void ComeForFree() => called = true; // A helper that somebody called has nothing to leave.

    // A bomber counts its speed in steps.
    void Hurry(float percent)
    {
        if (percent > 0f) percent *= 0.5f; // Half as much as an elite gains. Faster ones could not be read any more.
        if (percent != 0f && TryGetComponent<MovementController>(out var walk)) PlayerPersistentStats.Get(StageBoss.PlayerId).SpeedInternal = Hurried(walk, percent);
    }

    void Prepare(float life, int armor)
    {
        Health = GetComponent<CharacterHealth>();
        if (!Health) return;
        Health.hitInvulnerableDuration = Mathf.Min(Health.hitInvulnerableDuration, 1f); // Some wait three seconds. Fights here are faster.
        var sum = RogueRun.WorldStats;
        float scale = RogueRun.HpScale;
        tricks = new RogueStats();
        if (Elite || Boss)
            foreach (string id in RogueRun.State.modifiers) tricks.Add(RogueContent.Find(RogueContent.Modifiers, id)?.effects);
        life *= scale * (1f + tricks[RogueStat.hp] / 100f) * (small ? 0.5f : 1f);
        // In fives: one point left after a hit is a hit wasted.
        FullLife = Health.life = Mathf.Max(5, Mathf.FloorToInt(life / 5f + 0.01f) * 5);
        if (Boss) PlayerPersistentStats.Get(StageBoss.PlayerId).Life = FullLife; // A bomber reads its life from there again as it settles in.
        Armor = fullArmor = small ? 0 : Mathf.RoundToInt((armor + sum[RogueStat.enemyArmor] + tricks[RogueStat.armor]) * Mathf.Sqrt(scale));
        if (Movement)
        {
            Movement.speed *= (1f + sum[RogueStat.enemySpeed] / 100f) * (1f + tricks[RogueStat.speed] / 100f);
            baseSpeed = Movement.speed;
        }
        else if (Boss) Hurry(tricks[RogueStat.speed]);
        if (Elite) Health.SetPersistentTint(new Color(1f, 0.72f, 0.3f), 0.28f);
        if (kept != null) ComeBack();
        BuildBar();
        if (Elite || Boss) StartCoroutine(Tricks());
    }

    static int Hurried(MovementController walk, float percent)
    {
        walk.ApplySpeedInternal(Mathf.RoundToInt(walk.SpeedInternal * (1f + percent / 100f)));
        return walk.SpeedInternal;
    }

    // ----- Damage -----

    // Takes points from the armor first. Returns what is left for the life.
    public int Absorb(float points, float armorBreak)
    {
        if (Armor <= 0) return Mathf.Max(1, Mathf.RoundToInt(points));
        float hard = points * (1f + armorBreak / 100f);
        if (hard < Armor)
        {
            Armor -= Mathf.Max(1, Mathf.RoundToInt(hard));
            return 0;
        }
        float left = (hard - Armor) / (1f + armorBreak / 100f);
        Armor = 0;
        RogueRun.State.tally.armorBreaks++;
        RogueRun.Changed(); // Everybody hears it break.
        if (Boss || Elite) TryStun(0.8f); // The moment to press the attack.
        return Mathf.RoundToInt(left);
    }

    public void Burn(float perSecond)
    {
        burnPerSecond = Mathf.Max(burnPerSecond, perSecond * RogueRun.HpScale); // As strong in the ice as in the forest.
        burnLeft = 3f;
    }

    // Fire that jumps over from a neighbour burns as it did there.
    public void CatchFire(RogueFoeBody from)
    {
        burnPerSecond = Mathf.Max(burnPerSecond, from.burnPerSecond);
        burnLeft = 3f;
        LastBy = from.LastBy;
    }

    // Every friend that falls makes the rest hurry, up to a point where they can still be read.
    public const int MostAnger = 4;
    public void Anger(float percent)
    {
        if (Boss || !Movement || percent <= 0f || anger >= MostAnger) return;
        anger++;
        Movement.speed += baseSpeed * percent / 100f;
        baseSpeed *= 1f + percent / 100f;
    }

    // Some of them get up again, once, with half of their life. Asked at the moment of the last blow.
    public bool Cheats()
    {
        if (cheated || Boss || Elite || small || called || Movement && Movement.SplitsOnDeath) return false;
        cheated = true;
        float chance = RogueRun.WorldStats[RogueStat.undying];
        if (chance <= 0f || Random.value * 100f >= chance) return false;
        Health.life = Mathf.Max(1, FullLife / 2);
        burnLeft = 0f;
        Health.StopInvulnerability();
        Health.StartTemporaryInvulnerability(1.2f);
        Health.SetPersistentTint(new Color(0.55f, 1f, 0.45f), 0.4f);
        if (RogueDirector.Instance) RogueDirector.Instance.Play(RogueArt.Effect.Undead, transform.position, RogueSounds.All ? RogueSounds.All.revive : null);
        return true;
    }

    public void TryStun(float seconds)
    {
        if (TryGetComponent<StunReceiver>(out var stun)) stun.Stun(seconds);
    }

    // A rubber bomb that comes down on it. The next bounce counts only a moment later.
    // A rival gets the time to step aside before the next one.
    const float BounceGap = 0.4f, BossBounceGap = 1.2f;
    float bouncedAt = -1f, staggeredAt = -9f;

    // A bouncing bomb stuns a rival and takes an item from it as often as it hurts it.
    public bool Staggers()
    {
        if (Time.time < staggeredAt + BossBounceGap) return false;
        staggeredAt = Time.time;
        return true;
    }

    public void Bounced(RoguePlayer build, RogueStats stats, RogueBlast blast, float share)
    {
        if (!Health || Health.IsDead || shielded || Health.IsInvulnerable || Time.time < bouncedAt + (Boss ? BossBounceGap : BounceGap)) return;
        bouncedAt = Time.time;
        LastBy = blast.player;
        RogueCombat.Flash(blast, this);
        int points = Absorb(RogueCombat.Points(build, stats, blast, this) * share, stats[RogueStat.armorBreak]);
        if (points >= Health.life && points > 0) { if (Cheats()) return; RogueRun.State.tally.movedKills++; RogueCombat.Kill(Health); return; }
        Health.life -= points;
        // Only a blink. A longer one would swallow the explosion that follows.
        Health.StartTemporaryInvulnerability(0.2f);
    }

    // Harm that does not come from an explosion: fire that keeps burning, thorns.
    public void Hurt(int points, int by = 0)
    {
        if (!Health || Health.IsDead || shielded || points <= 0) return;
        if (by > 0) LastBy = by;
        points = Absorb(points, 0f);
        if (points <= 0) return;
        if (Health.life > points) { Health.life -= points; return; }
        if (Cheats()) return;
        Health.StopInvulnerability();
        RogueCombat.Kill(Health);
    }

    void Update()
    {
        if (!Health || Health.IsDead || GamePauseController.IsPaused) return;
        if (burnLeft > 0f)
        {
            burnLeft -= Time.deltaTime;
            burnTick += Time.deltaTime;
            if (burnTick >= 0.5f)
            {
                burnTick -= 0.5f;
                Hurt(Mathf.Max(1, Mathf.RoundToInt(burnPerSecond * 0.5f)));
            }
        }
        if (tricks == null) return;
        if (!raging && tricks.Has(RogueStat.rage) && Health.life * 2 < FullLife) Rage(true);
    }

    void Rage(bool hurry)
    {
        raging = true;
        if (Movement) Movement.speed = baseSpeed * (1f + tricks[RogueStat.rage] / 100f);
        else if (Boss && hurry) Hurry(tricks[RogueStat.rage]);
        Health.SetPersistentTint(new Color(1f, 0.25f, 0.2f), 0.45f);
    }

    // ----- Tricks -----

    IEnumerator Tricks()
    {
        float summon = tricks[RogueStat.summon], shield = tricks[RogueStat.shieldPhase], blink = tricks[RogueStat.blink], meteor = tricks[RogueStat.meteor];
        float trail = tricks.Has(RogueStat.bombTrail) ? 3.6f : 0f, frost = tricks.Has(RogueStat.frost) ? 6f : 0f, regen = 0f, hurtAt = -9f;
        int healed = 0;
        // Each one begins a little later than the other, so they can be read one at a time.
        nextTrick = new[] { summon * 0.6f, shield, blink + 1f, meteor + 0.5f, trail + 1.5f, frost + 2f };
        if (kept != null && kept.tricks.Length == nextTrick.Length) kept.tricks.CopyTo(nextTrick, 0);
        ref float Next(int trick) => ref nextTrick[trick];
        while (kept is { shield: > 0f } && !(RogueDirector.Instance && RogueDirector.Instance.Fighting)) yield return null;
        if (kept is { shield: > 0f }) yield return Shield(Mathf.Min(kept.shield, 2f));
        while (Health && !Health.IsDead)
        {
            yield return null;
            var director = RogueDirector.Instance;
            // In the air it is safe already. Its tricks wait until it is back.
            if (!director || !director.Fighting || Movement && Movement.Airborne) continue;
            float step = Time.deltaTime;
            // It heals only while it is left alone.
            if (Health.life < healed) hurtAt = Time.time;
            healed = Health.life;
            if (Time.time - hurtAt > 3f) regen += tricks[RogueStat.regen] * step;
            if (regen >= 1f)
            {
                healed = Health.life = Mathf.Min(FullLife, Health.life + (int)regen);
                regen -= (int)regen;
            }
            if (summon > 0f && (Next(0) -= step) <= 0f) { Next(0) = summon; director.Summon(transform.position, 1, false); }
            if (blink > 0f && (Next(2) -= step) <= 0f) { Next(2) = blink; director.Blink(this); }
            if (meteor > 0f && (Next(3) -= step) <= 0f) { Next(3) = meteor; director.Meteor(); }
            if (trail > 0f && (Next(4) -= step) <= 0f) { Next(4) = trail; director.LayBomb(transform.position, Boss ? 3 : 2); }
            if (frost > 0f && (Next(5) -= step) <= 0f) { Next(5) = frost; director.Frost(transform.position); }
            if (shield > 0f && (Next(1) -= step) <= 0f)
            {
                Next(1) = shield;
                yield return Shield(2f);
            }
        }
    }

    IEnumerator Shield(float seconds)
    {
        while (!Health.IsDead && (Health.IsInvulnerable || Movement && Movement.Airborne)) yield return null;
        if (Health.IsDead) yield break;
        shielded = true;
        shieldUntil = Time.time + seconds;
        Health.SetExternalInvulnerability(true);
        bubble.enabled = true;
        yield return new WaitForSeconds(seconds);
        bubble.enabled = false;
        shielded = false;
        if (Health && !Health.IsDead) Health.SetExternalInvulnerability(false);
    }

    // ----- Bar -----

    void BuildBar()
    {
        int order = Boss || Elite ? 122 : 118; // Over the darkness of a night room, so the bars always show.
        barHeight = Top() + 3.5f * Pixel;
        bar = new GameObject("RogueBar").transform;
        bar.SetParent(transform.parent, false);
        back = RogueArt.Draw("Back", bar, Vector3.zero, RogueArt.Get(RogueArt.Mark.Fill), order);
        back.color = new Color32(16, 12, 28, 255);
        under = RogueArt.Draw("Under", bar, Vector3.zero, RogueArt.Get(RogueArt.Mark.Fill), order + 1);
        fill = RogueArt.Draw("Fill", bar, Vector3.zero, RogueArt.Get(RogueArt.Mark.Fill), order + 2);
        plate = RogueArt.Draw("Armor", bar, Vector3.zero, RogueArt.Get(RogueArt.Mark.Fill), order + 2);
        plate.color = armorColor;
        bubble = RogueArt.Draw("Bubble", bar, Vector3.zero, RogueArt.Frame(RogueArt.Effect.Shield, 0), order - 1);
        bubble.enabled = false;
        LateUpdate();
    }

    // The highest point of all its walking pictures. One height for all of them, or the bar would hop with the steps.
    float Top()
    {
        if (!Movement) return Boss ? 1.35f : 0.6f;
        float top = 0.5f;
        foreach (var pose in new[] { Movement.spriteUp, Movement.spriteDown, Movement.spriteLeft, Movement.spriteRight })
        {
            if (!pose) continue;
            float foot = pose.transform.position.y - transform.position.y, size = Mathf.Abs(pose.transform.lossyScale.y);
            void Measure(Sprite sprite)
            {
                if (!sprite) return;
                foreach (var corner in sprite.vertices) top = Mathf.Max(top, foot + corner.y * size);
            }
            Measure(pose.idleSprite);
            foreach (var sprite in pose.animationSprite ?? System.Array.Empty<Sprite>()) Measure(sprite);
        }
        return Mathf.Min(top, 2.5f);
    }

    // Every point is as wide on every enemy, so a weak one has a short bar. From one layer on the width stays and the colors count.
    public static float Width(int full) => Mathf.Clamp(Mathf.Round(BarPixels * full / LayerPoints / 2f) * 2f, 4f, BarPixels);

    // The color says how many bars are left under this one.
    public static (Color front, Color behind, float part) Layer(int life, int full)
    {
        if (life <= 0) return (layers[0], Color.clear, 0f);
        int layer = (life - 1) / LayerPoints;
        // A small enemy fills its only bar, however few points that is.
        float size = full <= LayerPoints ? full : LayerPoints;
        float part = (life - layer * LayerPoints) / size;
        var front = layers[Mathf.Min(layer, layers.Length - 1)];
        return (front, layer > 0 ? layers[Mathf.Min(layer - 1, layers.Length - 2)] : new Color32(60, 24, 40, 255), Mathf.Clamp01(part));
    }

    void LateUpdate()
    {
        if (!bar) return;
        if (!Health || Health.IsDead) { Destroy(bar.gameObject); return; }
        // It moves exactly like its owner. Rounding it to whole pixels on its own made it tremble.
        bar.position = new Vector3(transform.position.x, Mathf.Min(transform.position.y + barHeight, RogueDirector.TopEdge - (Armor > 0 ? 2f * Pixel : 0f)), 0f);
        if (bubble.enabled)
        {
            bubble.transform.position = transform.position;
            bubble.sprite = RogueArt.Frame(RogueArt.Effect.Shield, (int)(Time.time * 10f) % RogueArt.EffectFrames);
        }
        if (shownLife == Health.life && shownArmor == Armor) return;
        shownLife = Health.life;
        shownArmor = Armor;
        var (front, behind, part) = Layer(Health.life, FullLife);
        bool armored = Armor > 0;
        float width = Width(FullLife);
        Stretch(back, width + 2f, armored ? 6f : 4f, 0f, armored ? 1f : 0f);
        Stretch(under, width, 2f, 0f, 0f);
        under.color = behind;
        Stretch(fill, Mathf.Max(1f, Mathf.Round(width * part)), 2f, width, 0f);
        fill.color = front;
        plate.enabled = armored;
        if (armored) Stretch(plate, Mathf.Max(1f, Mathf.Round(width * Armor / Mathf.Max(1, fullArmor))), 1f, width, 2.5f);
    }

    // In pixels. Inside a frame of a given width it keeps to the left end.
    static void Stretch(SpriteRenderer piece, float width, float height, float frame, float up)
    {
        piece.transform.localScale = new Vector3(width * Pixel, height * Pixel, 1f);
        piece.transform.localPosition = new Vector3(frame > 0f ? (width - frame) * 0.5f * Pixel : 0f, up * Pixel, 0f);
    }

    void OnDestroy()
    {
        if (bar) Destroy(bar.gameObject);
    }

    // The elite leaves small ones behind at the moment it falls.
    public void Fell()
    {
        if (!paid && !called && !small && RogueDirector.Instance)
        {
            paid = true;
            var balance = RogueContent.Balance;
            RogueDirector.Instance.DropCoin(transform.position, RogueRun.GoldOf(Boss ? balance.goldBoss : Elite ? balance.goldElite : balance.goldEnemy) * (Boss || Elite ? 1 : cost));
        }
        int pieces = tricks != null && Elite ? tricks.Whole(RogueStat.split) : 0;
        if (pieces > 0 && RogueDirector.Instance) RogueDirector.Instance.Summon(transform.position, pieces, true);
        if (RogueDirector.Instance) RogueDirector.Instance.Fallen(this, small || called);
    }
}
