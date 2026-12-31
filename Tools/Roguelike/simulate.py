#!/usr/bin/env python3
"""Monte Carlo of a player's sequence of roguelike runs (Python 3.12, stdlib only).

  python Tools/Roguelike/simulate.py                  report for the three skill profiles
  python Tools/Roguelike/simulate.py --check          only validate content.json / balance.json
  python Tools/Roguelike/simulate.py --write-balance  dump BALANCE below to balance.json
  python Tools/Roguelike/simulate.py --ablate         same player without unlocks or workshop

The PLAYER side (THREAT, PROFILES, accuracy) is a guess fitted to the target curve, not measured data.
Replace it with telemetry from real runs before trusting any small difference.
"""
import argparse
import json
import math
import random
import statistics as st
import sys
from pathlib import Path

# ---------------------------------------------------------------- enemy side (ported to balance.json)
BALANCE = {
    # Points buy the enemies of enemies.json. Elite rooms: helpers. Boss rooms: 0 = no helpers.
    "roomBudget": [3, 4, 3, 5, 6, 0, 7, 8, 4, 9, 10, 0, 11, 12, 6, 13, 14, 0],
    "hpScale": [1.0, 1.0, 1.05, 1.2, 1.35, 1.5, 1.9, 2.2, 2.4, 2.8, 3.1, 3.4, 4.2, 4.7, 5.2, 5.8, 6.4, 7.0],
    "eliteHp": [65, 175, 340],
    "bossHp": [85, 190, 320],
    "bossLevel": [0, 0, 2],
    "duelPause": [0.2, 0.36],
    "damageStep": 15,
    "sparkRoom": 5,
    "sparkElite": 10,
    "sparkBoss": 25,
    "coopHp": 45,
    "coopBudget": 35,
    # Coins: per point of cost, for the strong ones, in a purse, in a tile; and what the shop asks (priceWorld in percent).
    "goldEnemy": [1, 1, 1],
    "goldElite": [8, 12, 16],
    "goldBoss": [12, 18, 0],
    "goldPurse": [16, 24, 32],
    "goldTile": [1, 2, 2],
    "goldChance": 8,
    "priceBomb": 22,
    "priceDamage": 14,
    "priceHeart": 18,
    "priceSkill": 16,
    "priceEgg": 12,
    "priceBasic": 12,
    "priceRelic": [16, 24, 34],
    "priceWorld": [100, 150, 200],
}

# ---------------------------------------------------------------- player side (assumptions)
THREAT = [0.005, 0.016, 0.028]       # hits taken per second by a skill 1.0 player, per world
ELITE_THREAT, BOSS_THREAT = 1.15, 1.25
DODGE = {"elite": [0.8, 0.75, 0.7], "boss": [0.6, 0.5, 0.42]}   # share of good bombs that still catch them
NOVELTY = 0.30                       # extra danger of a room never seen, halved at each visit
BASE_CYCLE = 3.4                     # seconds between bombs of a one-bomb player
WALK = 5.0                           # seconds per room without fighting
BLOCKS = 32                          # soft blocks of a room, and the share a player breaks and picks up
BROKEN = 0.45
REFUSE = 0.10                        # chance to refuse a prize (goals on screen ask for it)
# (start skill, ceiling, rooms of practice to close 63% of the gap)
PROFILES = {"weak": (0.60, 1.9, 75), "average": (1.00, 3.2, 60), "expert": (1.80, 5.0, 45)}

PLAYER_KEYS = set("""damage fire bombs speed hearts fuse armorBreak eliteDamage bossDamage chain crit opener lastStand
close far burn chill moved solo mounted shield revive healRooms luck rerolls choices sparks thorns startBomb startRelic
startEgg gold startGold interest discount kick punch glove line blockPass bombPass fullFire
pop wealth rush streak feast coinPull cull lumber shatter wail trophy bulwark payback harvest poise plague spill swift critDamage""".split())
WORLD_KEYS = set("enemyHp enemySpeed enemyCount enemyArmor hiddenDoors noHearts dark grudge skyfall vendetta undying".split())
FOE_KEYS = set("hp armor speed regen split bombTrail summon shieldPhase rage blink meteor frost".split())
COUNTERS = set("""runs deaths wins rooms best kills elites bosses armorBreaks fusions maxLevel chain flawless curses
relics hearts refused sparks movedKills critKills coopRooms""".split())
PLAIN = set("damage fire bombs speed hearts armorBreak eliteDamage bossDamage crit luck sparks choices revive gold interest discount".split())
ROOT = Path(__file__).resolve().parents[2] / "Assets/Resources/Roguelike"


def parse(text):
    return {k: float(v) for k, v in (p.split(":") for p in text.split(";") if p)}


ENEMIES = json.loads((ROOT / "enemies.json").read_text(encoding="utf-8"))


def load():
    content = json.loads((ROOT / "content.json").read_text(encoding="utf-8"))
    for group in content.values():
        for item in group:
            item["fx"], item["need"] = parse(item["effects"]), parse(item["unlock"])
    return content


def check(content):
    errors = []
    for group, items in content.items():
        ids = [i["id"] for i in items]
        errors += [f"{group}: duplicated id {i}" for i in set(ids) if ids.count(i) > 1]
        for item in items:
            where = f"{group}/{item['id']}"
            allowed = FOE_KEYS if group == "modifiers" else PLAYER_KEYS
            if group == "curses" and item["kind"] == "bane":
                allowed = WORLD_KEYS | PLAYER_KEYS
            errors += [f"{where}: effect {k}" for k in item["fx"] if k not in allowed]
            errors += [f"{where}: counter {k}" for k in item["need"] if k not in COUNTERS]
            for field, limits in (("name", (18, 18, 18, 18)), ("desc", (80, 80, 80, 40))):
                if len(item[field]) != 4:
                    errors.append(f"{where}: {field} needs 4 texts")
                errors += [f"{where}: {field} {len(t)}>{m}: {t}" for t, m in zip(item[field], limits) if len(t) > m]
            for key, value in item["fx"].items():  # numbers of the texts must match the effects
                if value in (0, 1) or key in ("startEgg", "startBomb", "startRelic", "fullFire"):
                    continue
                shown = abs(value) / 100 if key == "critDamage" else abs(value)  # The texts say 0.5x, not 50%.
                errors += [f"{where}: {shown:g} ({key}) missing in {t}" for t in item["desc"]
                           if f"{shown:g}" not in t.replace(",", ".")]
    if [b["id"] for b in content["bombs"] if not b["need"]] != ["Power", "Rubber"]:
        errors.append("a new player needs exactly the Power Bomb and the Rubber Bomb, so there is always a pair to fuse")
    for upgrade in content["upgrades"]:
        costs, short = upgrade["costs"], {"fire", "bombs", "speed"} & set(upgrade["fx"])
        if costs != sorted(costs) or len(costs) < 2 or short and len(costs) != 2:
            errors.append(f"upgrades/{upgrade['id']}: levels {costs}")
    relics = content["relics"]
    plain = [r["id"] for r in relics if set(r["fx"]) <= PLAIN]
    if len(plain) * 3 > len(relics):
        errors.append(f"too many plain relics: {plain}")
    boons = {k for c in content["curses"] if c["kind"] == "boon" for k in c["fx"]}
    banes = {k for c in content["curses"] if c["kind"] == "bane" for k in c["fx"]}
    if boons & banes:
        errors.append(f"boon and bane cancel each other: {boons & banes}")
    path = ROOT / "balance.json"
    if not path.exists() or json.loads(path.read_text(encoding="utf-8")) != BALANCE:
        errors.append("balance.json differs from BALANCE (run --write-balance)")
    for key in ("roomBudget", "hpScale"):
        if len(BALANCE[key]) != 18:
            errors.append(f"{key} needs 18 values")
    print(f"check: {', '.join(f'{len(v)} {k}' for k, v in content.items())}; "
          f"plain relics {len(plain)}/{len(relics)}; {len(errors)} errors")
    for e in errors:
        print("  ERROR", e)
    return not errors


class Player:
    def __init__(self, rng, content, profile, meta=True):
        self.rng, self.content, self.meta = rng, content, meta
        self.hero = None    # Always this character, for --characters
        self.low, self.high, self.tau = PROFILES[profile]
        self.count = dict.fromkeys(COUNTERS, 0)
        self.visits = [0] * 19
        self.purse, self.levels = 0.0, {}
        self.open = {(g, i["id"]) for g in content for i in content[g] if not i["need"]}
        self.when = {}      # the run in which each thing opened
        self.fresh = 0      # characters and relics unlocked in the current run

    def skill(self):
        practice = self.count["rooms"] + 2 * self.count["deaths"]
        return self.low + (self.high - self.low) * (1 - math.exp(-practice / self.tau))

    def unlock(self):
        for group in ("characters", "bombs", "relics", "curses", "upgrades", "modifiers"):
            for item in self.content[group]:
                if (group, item["id"]) not in self.open and all(self.count[k] >= v for k, v in item["need"].items()):
                    self.open.add((group, item["id"]))
                    self.fresh += group in ("characters", "relics")
                    self.when.setdefault(item["id"], self.count["runs"])

    def bombs(self):
        """The special bombs that may appear: the open ones."""
        return [b["id"] for b in self.content["bombs"] if ("bombs", b["id"]) in self.open]

    def near(self):
        """Locked characters and relics that show 60% or more of their bar."""
        return sum(1 for g in ("characters", "relics") for i in self.content[g] if (g, i["id"]) not in self.open
                   and all(self.count[k] >= 0.6 * v for k, v in i["need"].items()))

    def shop(self):
        while self.meta:
            offers = [(u["costs"][self.levels.get(u["id"], 0)], u["id"]) for u in self.content["upgrades"]
                      if ("upgrades", u["id"]) in self.open and self.levels.get(u["id"], 0) < len(u["costs"])]
            if not offers or min(offers)[0] > self.purse:
                return
            cost, uid = min(offers)
            self.purse -= cost
            self.levels[uid] = self.levels.get(uid, 0) + 1

    # ------------------------------------------------------------ one run
    def run(self):
        rng, c = self.rng, self.count
        self.fresh, self.fx, self.owned = 0, {}, set()
        self.special, self.fused, self.egg, self.revived = {}, False, False, 0
        self.guards = self.fallen = self.clean = self.feed = 0
        c["runs"] += 1
        if self.meta:
            chosen = rng.choice([i for i in self.content["characters"] if ("characters", i["id"]) in self.open])
            self.add((self.hero or chosen)["fx"])
            for u in self.content["upgrades"]:
                for _ in range(self.levels.get(u["id"], 0)):
                    self.add(u["fx"])
        self.egg = self.get("startEgg") > 0
        self.coins, self.spent = self.get("startGold"), 0.0
        self.hearts = int(self.get("hearts"))
        if self.get("startBomb"):
            self.special[rng.choice(self.bombs())] = 1
        if self.get("startRelic"):
            self.relic()
        earned, room = 0.0, 1
        while room <= 18:
            c["best"] = max(c["best"], room)
            alive = self.fight(room)
            self.visits[room] += 1
            if not alive:
                c["deaths"] += 1
                break
            gain = BALANCE["sparkRoom"]
            if room % 6 == 3:
                gain += BALANCE["sparkElite"]
                c["elites"] += 1
            if room % 6 == 0:
                gain += BALANCE["sparkBoss"]
                c["bosses"] += 1
            earned += gain * max(0.0, 1 + self.get("sparks") / 100)
            c["rooms"] += 1
            if room % 3 == 0 and not self.fused and sum(v == 3 for v in self.special.values()) == 2:
                self.fused = True
                c["fusions"] += 1
            self.coins += self.get("interest")
            if self.get("healRooms") and room % int(self.get("healRooms")) == 0:
                self.hearts += 1
            if self.meta:
                self.unlock()       # content opened now already enters this run's pool
            if room < 18:
                if room % 6 == 0:
                    self.gift(room)     # what the door of the rival promised, and then the deals
                    self.curse()
                else:
                    self.prize(room)
                if room % 6 == 5:       # the quiet room: the shop, or one free item
                    if self.coins >= self.price("relic", 2) and rng.random() < 0.85:
                        self.buy(room)
                    else:
                        self.gift(room)
            room += 1
        won = room > 18
        c["wins"] += won
        c["sparks"] += earned
        self.purse += earned
        if self.meta:
            self.unlock()
        self.shop()
        self.wallet = self.coins + self.spent
        return min(room, 18), won, self.fresh, earned

    def get(self, key):
        return self.fx.get(key, 0.0)

    def add(self, fx):
        for k, v in fx.items():
            # The game keeps the best of two things that heal every so often.
            self.fx[k] = min(self.fx[k], v) if k in ("healRooms", "feast") and self.fx.get(k) else self.fx.get(k, 0.0) + v

    def stats(self, foe):
        """Expected damage of one hit, plus its first-hit value, and hits per second."""
        bombs = max(1, min(8, 1 + int(self.get("bombs"))))
        fire = 9 if self.get("fullFire") else max(1, min(9, 1 + int(self.get("fire"))))
        chained = min(bombs, 4) - 1
        percent = self.get("damage") + self.get("chain") * chained * 0.35 + self.get("close") * 0.45
        percent += self.get("far") * min(fire, 6) * 0.4 + self.get("solo") * (1.0 if bombs == 1 else 0.35)
        if self.get("kick") or self.get("punch") or self.get("glove"):
            percent += self.get("moved") * 0.4
        if self.hearts <= 0:
            percent += self.get("lastStand")
        if self.egg:
            percent += self.get("mounted")
        percent += self.get(foe + "Damage") if foe else 0
        # What grows with the run, and the share of the time in which the rest counts.
        percent += self.get("wealth") * min(50, self.coins) + self.get("trophy") * (self.guards) + self.get("harvest") * (self.fallen // 5) + self.get("poise") * self.clean
        percent += self.get("swift") * max(0, min(8, self.get("speed")))
        percent += self.get("rush") * (0.25 if foe else 0.5) + self.get("streak") * (0.3 if foe else 1.0) + self.get("lumber") * 7 + self.get("payback") * 0.12
        percent += self.get("shatter") * min(1, self.get("chill") / 100 * 1.5 + 0.1 * (self.get("wail") > 0))
        hit = 10 * max(0.3, 1 + percent / 100) * (1 + min(100, self.get("crit")) / 100 * max(0, 1 + self.get("critDamage") / 100)) + 3 * self.get("burn")
        levels = sum(self.special.values()) + (3 if self.fused else 0)
        accuracy = min(0.9, 0.30 + 0.05 * fire + 0.015 * self.get("speed") + 0.02 * levels) * min(1.25, 0.85 + self.skill() / 10)
        cycle = BASE_CYCLE * max(0.4, 1 + 0.6 * self.get("fuse") / 100)
        rate = accuracy * bombs ** 0.6 / cycle * (1 + 0.05 * levels) * (1.1 if self.get("line") else 1)
        return bombs, hit, hit * (1 + self.get("opener") / 100), rate

    def fight(self, room):
        rng, c = self.rng, self.count
        world = (room - 1) // 6
        scale = BALANCE["hpScale"][room - 1] * (1 + self.get("enemyHp") / 100)
        kind = {3: "elite", 0: "boss"}.get(room % 6, "")
        bombs, hit, first, rate = self.stats("")
        budget, foes = BALANCE["roomBudget"][room - 1], []
        place = (room - 1) % 6 + 1
        pool = [e for e in ENEMIES["enemies"] if world + 1 in e["worlds"] and e["min"] <= place]
        while budget > 0:
            foes.append(rng.choice([e for e in pool if e["cost"] <= max(budget, 1)]))
            budget -= foes[-1]["cost"]
        foes += [rng.choice(pool) for _ in range(int(self.get("enemyCount")))]
        paying = foes
        foes = [(e["hp"] * scale, e["armor"]) for e in foes]
        breaker = 1 + self.get("armorBreak") / 100
        armored = 0
        hits = 0.0
        for hp, plate in foes:
            plate = (plate + self.get("enemyArmor")) * math.sqrt(scale)
            armored += plate > 0
            hp *= 1 + 0.5 * self.get("undying") / 100
            hp -= min(hp * 0.6, (self.get("pop") * scale * 0.4 if len(foes) > 2 else 0) + hp * self.get("cull") / 100 * 0.6)
            hits += 1 + max(0, math.ceil((hp + plate / breaker - first) / hit))
        # several enemies share explosions
        seconds = WALK + hits / rate * (0.75 if len(foes) > 2 else 1)
        if kind:
            _, big, _, rate = self.stats(kind)
            hp = BALANCE["eliteHp" if kind == "elite" else "bossHp"][world] * (1 + self.get("enemyHp") / 100)
            plate = self.get("enemyArmor") * math.sqrt(scale)
            if kind == "elite":
                elite = rng.choice([e for e in ENEMIES["elites"] if e["world"] == world + 1])
                hp, plate = hp * elite["hp"] / 100, plate + elite["armor"] * math.sqrt(scale)
            if rng.random() < 0.6 or world:            # one modifier, roughly 25% more fight
                hp *= 1.25 + 0.25 * min(2, self.count['wins'] // 2)   # winners meet more modifiers
                if rng.random() < 0.3:
                    plate += 40
                    armored += 1
            seconds += (hp + plate / breaker) / big / (rate * DODGE[kind][world])
        danger = THREAT[world] * {"elite": ELITE_THREAT, "boss": BOSS_THREAT}.get(kind, 1.0)
        danger *= 1 + NOVELTY * 0.5 ** self.visits[room]
        danger *= 1 + self.get("enemySpeed") / 100 + 0.15 * self.get("dark")
        danger *= 1 + 0.4 * self.get("vendetta") / 25 + 0.25 * self.get("grudge") / 100 + (0.15 * self.get("skyfall") if seconds > 40 else 0) - 0.04 * (self.get("wail") > 0)
        danger *= 1 - min(0.5, self.get("chill") / 100 * 0.6) - min(0.1, self.get("thorns") / 200)
        danger /= self.skill() * max(0.7, 1 + 0.05 * min(6, self.get("speed")))
        if self.get("bombPass") or self.get("blockPass"):
            danger *= 0.93
        expected, taken, roll = danger * seconds, 0, rng.random()
        chance = math.exp(-expected)
        while roll > chance and taken < 12:             # Poisson draw
            roll -= chance
            taken += 1
            chance *= expected / taken
        c["flawless"] += taken == 0
        self.clean += taken == 0
        self.guards += kind != ""
        self.coins -= min(self.coins, 0.4 * self.get("spill") * taken)
        taken -= min(taken, int(self.get("shield") + (self.get("bulwark") and armored > 0)))
        while taken:
            taken -= 1
            if self.egg:
                self.egg = False                        # the mount takes the hit
            elif self.hearts > 0:
                self.hearts -= 1
            elif self.revived < self.get("revive"):
                self.revived += 1
            else:
                return False
        found = sum(e["cost"] for e in paying) * BALANCE["goldEnemy"][world] + BLOCKS * BROKEN * BALANCE["goldChance"] / 100 * BALANCE["goldTile"][world]
        found += BALANCE["goldElite" if kind == "elite" else "goldBoss"][world] if kind else 0
        self.earn(found)
        kills = len(foes) + (kind != "")
        c["kills"] += kills
        self.fallen += kills
        if self.get("feast"):
            self.feed += kills
            self.hearts += self.feed // int(self.get("feast"))
            self.feed %= int(self.get("feast"))
        c["armorBreaks"] += armored
        c["critKills"] += sum(rng.random() * 100 < self.get("crit") for _ in range(kills))
        if self.get("kick") or self.get("punch") or self.get("glove") or "Rubber" in self.special:
            c["movedKills"] += sum(rng.random() < 0.45 for _ in range(kills))
        if bombs > 1:
            c["chain"] = max(c["chain"], min(bombs, 2 + int(rng.expovariate(0.9))))
        return True

    def relic(self):
        pool = [r for r in self.content["relics"] if ("relics", r["id"]) in self.open and r["id"] not in self.owned]
        if not pool:
            return False
        lucky = 1 + self.get("luck") / 100
        weight = [{1: 6, 2: 3 * lucky, 3: 1 * lucky}[r["rarity"]] for r in pool]
        options = self.rng.choices(pool, weight, k=3 + int(self.get("choices")) + int(self.get("rerolls") > 0))
        pick = self.rng.choice(options[:2]) if self.rng.random() < 0.4 else max(options, key=lambda r: r["rarity"])
        self.owned.add(pick["id"])
        self.add(pick["fx"])
        self.hearts += int(pick["fx"].get("hearts", 0))
        self.count["relics"] += 1
        return True

    def earn(self, coins):
        self.coins += coins * max(0.0, 1 + self.get("gold") / 100)

    def price(self, what, rarity=1, world=0):
        base = BALANCE["priceRelic"][rarity - 1] if what == "relic" else BALANCE["price" + {"special": "Bomb", "damage": "Damage", "hearts": "Heart", "egg": "Egg"}.get(what, "Basic")]
        return max(1, round(base * BALANCE["priceWorld"][world] / 100 * (1 - self.get("discount") / 100)))

    def buy(self, room):
        """The stock of the shop: two relics, a bomb, gunpowder, a heart and something small. Need first, then value."""
        world, rng = (room - 1) // 6, self.rng
        stock = [("relic", rng.choices([1, 2, 3], (6, 3, 1))[0]), ("relic", rng.choices([1, 2, 3], (6, 3, 1))[0]), ("special", 1), ("damage", 1),
                 (rng.choice(["bombs", "fire", "speed", "egg"]), 1)]
        if not self.get("noHearts"):
            stock.append(("hearts", 1))
        taste = {"hearts": 9 if self.hearts < 1 else 5, "relic": 6, "special": 5.5, "damage": 5, "bombs": 4, "egg": 0 if self.egg else 4, "fire": 3, "speed": 2}
        for what, rarity in sorted(stock, key=lambda s: -taste[s[0]] - rng.uniform(0, 2)):
            cost = self.price(what, rarity, world)
            if cost <= self.coins and self.receive(what):
                self.coins -= cost
                self.spent += cost

    def gift(self, room):
        self.prize(room, free=True)

    def prize(self, room, free=False):
        rng = self.rng
        if not free and rng.random() < REFUSE:
            self.count["refused"] += 1
            return
        if room == 1:
            self.receive("special")                     # first a special bomb, then one of the simple things or a skill
            self.add({rng.choice(["bombs", "bombs", "fire", "speed", *rng.sample(["kick", "punch", "glove", "line", "blockPass", "bombPass"], 2)]): 1})
            return
        weights = {"bombs": 3, "fire": 3, "speed": 2, "damage": 3, "relic": 4, "special": 3, "hearts": 1.6, "egg": 1.2}
        if not free and room % 6 not in (0, 2, 5):    # no purse on the doors to the elite and the rival, nor in the free room
            weights["purse"] = 1.5
        if self.get("noHearts"):
            weights["hearts"] = 0
        doors = rng.choices(list(weights), list(weights.values()), k=3)
        taste = {"hearts": 7 if self.hearts < 1 else 4, "relic": 6, "special": 5, "damage": 5, "bombs": 4,
                 "egg": 5 if not self.egg else 0, "fire": 3, "speed": 2, "purse": 4}
        pick = doors[0] if self.get("hiddenDoors") else max(doors, key=lambda d: taste[d] + rng.uniform(0, 4))
        if room % 6 == 3 and not free:                  # an elite always pays a relic when one is unlocked
            pick = "relic"
        if not self.receive(pick, room):
            self.receive("damage")

    def receive(self, pick, room=1):
        rng = self.rng
        if pick == "relic":
            return self.relic()
        if pick == "purse":
            self.earn(BALANCE["goldPurse"][(room - 1) // 6])
            return True
        if pick == "special":
            options = [s for s in self.special if self.special[s] < 3]
            if len(self.special) < 2:
                options = options + [rng.choice([s for s in self.bombs() if s not in self.special])]
            if not options:
                return False
            chosen = rng.choice(options)
            self.special[chosen] = self.special.get(chosen, 0) + 1
            self.count["maxLevel"] += self.special[chosen] == 3
            return True
        if pick == "hearts":
            self.hearts += 1
            self.count["hearts"] += 1
        elif pick == "egg":
            self.egg = True
        else:
            self.add({pick: BALANCE["damageStep"] if pick == "damage" else 1})
        return True

    def curse(self):
        for kind in ("boon", "bane"):
            fx = self.rng.choice([k for k in self.content["curses"] if k["kind"] == kind and ("curses", k["id"]) in self.open])["fx"]
            self.add(fx)
            self.hearts += int(fx.get("hearts", 0))
        self.count["curses"] += 1


def report(content, profile, players, runs, seed, meta=True):
    table, first, dry, bombs = [], [], 0, {}
    for p in range(players):
        player = Player(random.Random(f"{seed}/{profile}/{p}"), content, profile, meta)
        rows = []
        for _ in range(runs):
            rows.append((*player.run(), player.near(), len([1 for g, _ in player.open if g in ("characters", "relics")])))
        table.append(rows)
        for bomb in content["bombs"]:
            bombs.setdefault(bomb["id"], []).append(0 if not bomb["need"] else player.when.get(bomb["id"], runs + 1))
        first.append(next((i + 1 for i, r in enumerate(rows) if r[1]), runs + 1))
        dry += any(rows[i][2] == 0 and rows[i + 1][2] == 0 for i in range(9))
    print(f"\n== {profile}{'' if meta else ' (no unlocks, no workshop)'}: {players} players, {runs} runs")
    print("run   p10  p25  MED  p75  p90 | win% | new(med) any% | sparks | goals>=60% | open")
    medians, news = [], []
    for i in range(runs):
        col = [rows[i] for rows in table]
        q = st.quantiles([r[0] for r in col], n=20, method="inclusive")
        medians.append(st.median([r[0] for r in col]))
        news.append(st.median([r[2] for r in col]))
        print(f"{i + 1:>3} {q[1]:>5.0f}{q[4]:>5.0f}{medians[-1]:>5.0f}{q[14]:>5.0f}{q[17]:>5.0f} |"
              f"{100 * st.mean(r[1] for r in col):>4.0f}% |{news[-1]:>5.0f} {100 * st.mean(r[2] > 0 for r in col):>8.0f}% |"
              f"{st.median(r[3] for r in col):>6.0f} |{st.mean(r[4] for r in col):>8.1f}    |{st.median(r[5] for r in col):>4.0f}")
    q = st.quantiles(first, n=20, method="inclusive")
    show = lambda x: f"{x:.0f}" if x <= runs else f">{runs}"
    print(f"first win: p10 {show(q[1])}  p25 {show(q[4])}  MED {show(st.median(first))}  p75 {show(q[14])}  p90 {show(q[17])}")
    if meta:
        print("bombs open in run: " + "  ".join(f"{name} {show(st.median(when))}" for name, when in bombs.items()))
    ok = not any(news[i] == 0 and news[i + 1] == 0 for i in range(9))
    if meta:
        print(f"unlock check, runs 1-10: median player {'PASS' if ok else 'FAIL'}; "
              f"{100 * dry / players:.1f}% of players had two dry runs in a row")
    return ok


def characters(content, players, seed, runs=8):
    """The same average player with every character, everything open: nobody should be far from the middle."""
    rows = []
    for hero in content["characters"]:
        far, wins, coins = [], 0, []
        for p in range(players):
            player = Player(random.Random(f"{seed}/hero/{p}"), content, "average")
            player.open = {(g, i["id"]) for g in content for i in content[g]}
            player.hero, player.count["rooms"] = hero, 40
            for _ in range(runs):
                room, won, _, _ = player.run()
                far.append(room)
                wins += won
                coins.append(player.coins + player.spent)
        rows.append((st.mean(far), 100 * wins / len(far), hero["id"], hero["effects"], st.mean(coins)))
    middle = st.mean(r[0] for r in rows)
    print(f"\n== characters: mean room {middle:.1f}")
    for far, wins, name, effects, coins in sorted(rows, reverse=True):
        print(f"{name:20}{far:>5.1f} {far - middle:>+5.1f} {wins:>4.0f}% {coins:>5.0f} coins  {effects}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--players", type=int, default=2000)
    parser.add_argument("--runs", type=int, default=15)
    parser.add_argument("--seed", type=int, default=6)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--write-balance", action="store_true")
    parser.add_argument("--ablate", action="store_true")
    parser.add_argument("--characters", action="store_true", help="compare the characters")
    parser.add_argument("--profile", choices=list(PROFILES), help="only this player, to run the three of them side by side")
    args = parser.parse_args()
    if args.runs < 10:
        parser.error("--runs must be 10 or more")
    if args.write_balance:
        (ROOT / "balance.json").write_text(json.dumps(BALANCE, indent=1) + "\n", encoding="utf-8", newline="\n")
    content = load()
    ok = check(content)
    if args.characters:
        characters(content, args.players, args.seed)
    elif not args.check:
        for profile in [args.profile] if args.profile else PROFILES:
            passed = report(content, profile, args.players, args.runs, args.seed)
            ok &= passed or profile != "average"
        if args.ablate:
            report(content, "average", args.players, args.runs, args.seed, meta=False)
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
