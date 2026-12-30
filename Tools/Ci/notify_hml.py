"""Post English build notes with direct downloads. The update address goes to Discord, never to the log."""
import http.client
import json
import os
from pathlib import Path
import re
import subprocess
import sys
from urllib.request import Request, urlopen

import release


# Paths identify scope only. Never infer a fix or performance gain from a filename.
AREAS = (
    ("Battle Mode AI", "/battlemode/com/"),
    ("Battle Mode", "/battlemode", "/battlerevenge/", "/suddendeath/"),
    ("Android updater", "/gameupdate", "/plugins/android/"),
    ("Mobile controls", "/mobile/"),
    ("Chat", "/onlinechat"),
    ("Room browser", "/onlinelobby", "/onlineroombrowser"),
    ("Online multiplayer", "/netcode/", "/roomdirectory/"),
    ("Movement", "/playermovimentation/", "/movementcontroller"),
    ("Bombs and explosions", "/bomb/", "/explosions/"),
    ("Items and abilities", "/itens/", "/abilities/"),
    ("Enemies and bosses", "/enemies/", "/bosses/", "/bossrush/"),
    ("Mounts", "/mounts/"),
    ("Stages", "/stage", "/ground/", "/worldmap/", "/destructible/"),
    ("Controls", "/controls/"),
    ("Menus and HUD", "/hud/", "/titlescreen/", "/pause/", "/savefilemenu/"),
    ("Characters and skins", "/skin/", "/sprites/"),
    ("Audio", "/sound"),
    ("Camera and graphics", "/camera/", "/shaders/", "/settings/"),
    ("Saves and unlocks", "/savesystem/", "/unlock/", "/achievements/"),
    ("Translations", "/localization/"),
    ("PortMaster", "tools/portmaster/"),
    ("Build pipeline", ".github/workflows/", "tools/ci/", "assets/editor/"),
    ("Gameplay", "assets/scripts/"),
    ("Game assets", "assets/"),
    ("Project settings", "projectsettings/", "packages/"),
)


def summary(paths):
    areas = set()
    for path in paths:
        path = path.lower()
        if path.endswith(".meta") or path.startswith(("assets/tests/", "docs/")):
            continue
        for label, *patterns in AREAS:
            if any(pattern in path for pattern in patterns):
                areas.add(label)
                break
    if "Battle Mode AI" in areas:
        areas.discard("Battle Mode")
    if len(areas) > 1:
        areas.discard("Gameplay")
    if len(areas) > 1:
        areas.discard("Game assets")
    labels = [label for label, *_ in AREAS if label in areas]
    # Describe known responsibilities without claiming a specific improvement.
    descriptions = {
        "Battle Mode AI": "Updated how CPU players make decisions in Battle Mode.",
        "Movement": "Updated how the game handles player movement.",
        "Items and abilities": "Updated how players use items and abilities.",
        "Mounts": "Updated how the game handles mounts and riders.",
        "Mobile controls": "Updated touch controls on mobile devices.",
        "Online multiplayer": "Updated online multiplayer functionality.",
        "Build pipeline": "Updated how game builds are prepared and verified.",
        "Chat": "Updated the in-game chat interface.",
    }
    return "\n".join("- " + descriptions.get(label, f"Updated {label}.") for label in labels[:8])


def reviewed_notes(commit):
    # Allow reviewed notes for an already committed change without rewriting history.
    sha = commit.get("sha", "")
    if not re.fullmatch(r"[0-9a-f]{40}", sha):
        return []
    path = Path(__file__).with_name("hml_notes") / (sha + ".txt")
    if not path.is_file():
        return []
    return path.read_text(encoding="utf-8-sig").splitlines()


def english_notes(commits):
    for commit in reversed(commits):
        lines = commit.get("commit", {}).get("message", "").splitlines()
        # Only opt-in English notes are public. Subjects and legacy HML: lines
        # may be in any language and must never be forwarded to Discord.
        for line in reviewed_notes(commit) or lines[1:]:
            if line.startswith("HML-EN: "):
                yield line.removeprefix("HML-EN: ")


def topics(data, previous):
    commits = data.get("commits", []) if previous else [data]
    bullets = []
    for note in english_notes(commits):
        title = note.strip()
        if not title or title.startswith("Merge ") or re.search(
                r"(?i)://|www\.|@|[\\/]|(?:token|secret|password|webhook|api.key)\b|[a-z0-9_-]{40,}", title):
            continue
        title = re.sub(r"[^\w ,.!?():+'-]", "", title).strip()
        if not title:
            continue
        bullet = "- " + (title[:157] + "…" if len(title) > 160 else title)
        if bullet not in bullets:
            bullets.append(bullet)
        if len(bullets) == 8:
            break
    return "\n".join(bullets) or summary(f["filename"] for f in data.get("files", []))


def downloads(channel):
    """Direct links from the game server. The release repository is private, so its links give 404 to everybody else."""
    links = []
    for label, name in (("Windows", "SB6-Windows.zip"), ("Android", "SB6-Android.apk"),
                        ("PortMaster (Linux handhelds)", "SB6-PortMaster.zip")):
        request = Request(channel + name, headers={"User-Agent": "SB6-HML-Publisher"}, method="HEAD")
        try:
            with urlopen(request, timeout=10) as response:
                size = int(response.headers.get("Content-Length") or 0)
        except (OSError, ValueError):
            size = 0
        if size:
            links.append(f"[{label}](<{channel}{name}>) ({size / 1024**2:.0f} MB)")
        else:
            print(f"::warning::The {label} download link did not answer and was left out.")
    return "**Download:** " + " · ".join(links) if links else ""


def message(repo, sha, previous, channel=""):
    revision = f"compare/{previous}...{sha}" if previous else f"commits/{sha}"
    link = revision if previous else f"commit/{sha}"
    try:
        raw = subprocess.check_output(
            ["gh", "api", f"repos/{repo}/{revision}"],
            encoding="utf-8", timeout=15, stderr=subprocess.DEVNULL)
        changes = topics(json.loads(raw), previous)
    except (OSError, subprocess.SubprocessError, ValueError):
        print("::warning::Could not retrieve the HML comparison.")
        changes = ""
    if changes:
        print(changes, flush=True)
    title = f"**HML {sha[:7]}** is live"
    details = f"[Details](<https://github.com/{repo}/{link}>)"
    head = f"{title} · {details}"
    # The channel address is never printed: the log of this repository is public.
    links = downloads(channel) if channel else ""
    if links:
        head += "\n" + links
    lines = changes.splitlines()
    while len("\n".join([head, *lines])) > 2000:  # Limit of a Discord message.
        lines.pop()
    return "\n".join([head, *lines])


def send(webhook, content):
    endpoint = re.fullmatch(r"https://discord\.com(/api/webhooks/[0-9]+/[\w.-]+)", webhook.strip())
    if not endpoint:
        raise ValueError("Missing or invalid Discord webhook")
    payload = {"username": "SB6 Builds", "content": content, "allowed_mentions": {"parse": []}}
    connection = http.client.HTTPSConnection("discord.com", timeout=12)
    try:
        connection.request("POST", endpoint[1] + "?wait=true", json.dumps(payload),
                           {"Content-Type": "application/json", "User-Agent": "SB6-HML-Publisher"})
        status = connection.getresponse().status
        if not 200 <= status < 300:
            raise RuntimeError(f"Discord HTTP {status}")
        print(f"Discord confirmed HML delivery (HTTP {status}).")
    finally:
        connection.close()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        webhook = os.environ.pop("HML_DISCORD_WEBHOOK", "")
        send(webhook, message(os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_SHA"],
                              os.environ.get("PREVIOUS_HML_SHA", ""), release.hml_channel()))
    except Exception as exc:
        # Never print request URLs, response bodies or exception details containing credentials.
        print(f"::warning::HML published but the Discord notification failed ({type(exc).__name__}).")
        sys.exit(1)
