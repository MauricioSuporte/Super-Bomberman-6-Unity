"""Post one short English build note without exposing private update URLs."""
import http.client
import json
import os
import re
import subprocess
import sys


# Use English labels rather than posting untrusted, potentially multilingual commit text.
AREAS = (
    ("Battle Mode AI", "/battlemode/com/"),
    ("Battle Mode", "/battlemode", "/battlerevenge/", "/suddendeath/"),
    ("Android updater", "/gameupdate", "/plugins/android/"),
    ("Mobile controls", "/mobile/"),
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
    labels = [label for label, *_ in AREAS if label in areas]
    if not labels:
        return ""
    return "Changes in " + ", ".join(labels[:3]) + (" + more" if len(labels) > 3 else "")


def message(repo, sha, previous):
    revision = f"compare/{previous}...{sha}" if previous else f"commits/{sha}"
    link = revision if previous else f"commit/{sha}"
    try:
        paths = subprocess.check_output(
            ["gh", "api", f"repos/{repo}/{revision}", "--jq", ".files[].filename"],
            encoding="utf-8", timeout=15, stderr=subprocess.DEVNULL)
        changes = summary(paths.splitlines())
    except (OSError, subprocess.SubprocessError, UnicodeError):
        print("::warning::Could not retrieve the HML comparison.")
        changes = ""
    title = f"**HML {sha[:7]}** is live"
    details = f"[Details](<https://github.com/{repo}/{link}>)"
    return f"{title} · {details}" + (f"\n{changes}" if changes else "")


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
    try:
        webhook = os.environ.pop("HML_DISCORD_WEBHOOK", "")
        send(webhook, message(os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_SHA"],
                              os.environ.get("PREVIOUS_HML_SHA", "")))
    except Exception as exc:
        # Never print request URLs, response bodies or exception details containing credentials.
        print(f"::warning::HML published but the Discord notification failed ({type(exc).__name__}).")
        sys.exit(1)
