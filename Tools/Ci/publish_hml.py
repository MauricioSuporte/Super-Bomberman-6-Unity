"""Publish the matching private GitHub release and advance the VPS update channel."""
import json
import os
import re
from datetime import datetime, timezone
from xml.etree import ElementTree
from zipfile import ZipFile
from urllib.request import Request, urlopen

import release
from smoke_hml import smoke


REPOSITORY = "MauricioSuporte/Super-Bomberman-6-Online-HML"
HEALTH = "https://sb6.kyvora.dev/health"


def build_time():
    stamp = os.environ.get("SB6_ARTIFACT_TIMESTAMP")
    if stamp:
        return datetime.strptime(stamp, "%Y-%m-%d_%H-%M-%S"), " (UTC-4)"
    return datetime.now(timezone.utc).replace(tzinfo=None), " UTC"


def release_title():
    moment, zone = build_time()
    return f"{moment:%Y-%m-%d %H:%M:%S}{zone} - HML"


def release_tag(commit, existing_tags=()):
    """Every HML tag points at the same commit of the distribution repository, so GitHub lists
    releases by tag name, descending. Leading with the build time keeps the newest on top."""
    suffix = "-" + commit[:12]
    for tag in existing_tags:
        if tag.startswith("hml-") and tag.endswith(suffix):
            return tag
    return f"hml-{build_time()[0]:%Y%m%d-%H%M%S}{suffix}"


def fetch_json(url):
    request = Request(url, headers={"User-Agent": "SB6-HML-Publisher"})
    with urlopen(request, timeout=10) as response:
        return json.load(response)


def previous_build(channel):
    # The server may already be running a new build after an interrupted publish.
    # Compare against the manifest actually offered to clients.
    try:
        body = fetch_json(channel + "release.json")["body"]
        match = re.fullmatch(r"<!-- sb6-update:(.*) -->", body)
        if match:
            sha = json.loads(match[1])["sourceCommit"]
            if re.fullmatch(r"[0-9a-f]{40}", sha):
                return sha
    except (OSError, ValueError, KeyError, TypeError):
        pass
    print("::warning::Previous HML manifest unavailable. Using the current commit for release notes.")
    return ""


def announce_build(output, previous, commit):
    if output and previous != commit:
        with open(output, "a", encoding="utf-8") as stream:
            stream.write(f"previous_sha={previous}\nnew_build=true\n")


def publish_download_links(ssh, commit, names):
    """Fixed names for people to click. A link in an old message keeps working and gives the newest version.
    A failure here never undoes the release: the announcement leaves out links that do not answer."""
    if not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise ValueError("invalid release commit")
    steps = ["cd /srv/sb6-hml"]
    for name in names:
        match = re.fullmatch(r"(SB6-(?:Windows|Linux|Android|PortMaster))-[0-9a-f_-]+([.](?:zip|apk))", name)
        if not match:
            raise ValueError("invalid package name")
        alias = match[1] + match[2]
        steps.append(f"ln -sfn {commit}/{name} .{alias} && mv -Tf .{alias} {alias}")
    try:
        release.retry_ssh([*ssh, " && ".join(steps)], timeout=40)
        print("Download links point to the new HML packages")
    except (release.subprocess.SubprocessError, OSError, RuntimeError) as error:
        print(f"::warning::HML download links could not be updated: {type(error).__name__}")


def remove_old_packages(ssh, commit):
    """Only the version just published stays on the server; a failed cleanup never undoes the release."""
    if not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise ValueError("invalid release commit")
    # Runs after release.json points to this commit, and stops if it does not.
    cleanup = (f"cd /srv/sb6-hml && [ \"$(readlink release.json)\" = {commit}/release.json ] && "
               "find . -mindepth 1 -maxdepth 1 -type d -regextype posix-extended -regex '\\./[0-9a-f]{40}' "
               f"! -name {commit} -print -exec rm -rf -- {{}} +")
    try:
        release.retry_ssh([*ssh, cleanup], timeout=120)
        print("Old HML packages removed from the VPS")
    except (release.subprocess.SubprocessError, OSError, RuntimeError) as error:
        print(f"::warning::Old HML packages could not be removed: {error}")


def main():
    channel = release.hml_channel()
    if not channel:
        raise RuntimeError("SB6_HML_CHANNEL_FILE is required")
    update = json.loads((release.REPORTS / "client-update.json").read_text(encoding="utf-8"))
    update.pop("privateHml", None)
    deploy = json.loads((release.REPORTS / "deployment.json").read_text(encoding="utf-8"))
    if deploy.get("workingTreeDirtyBeforeBuild") is not False:
        raise RuntimeError("HML publication requires a clean source checkout before the build")
    profile = deploy.get("profile")
    if profile not in ("quick", "full"):
        raise RuntimeError("invalid HML build validation profile")
    if profile == "full":
        report = release.REPORTS / "online-tests.xml"
        if not report.is_file():
            raise RuntimeError("full HML build is missing its Unity EditMode report")
        tests = ElementTree.parse(report).getroot()
        if tests.get("result") != "Passed" or int(tests.get("passed", "0")) < 1 or int(tests.get("failed", "1")) != 0:
            raise RuntimeError("HML publication requires a passing full Unity EditMode run")
    commit = update["sourceCommit"]
    if not re.fullmatch(r"[0-9a-f]{40}", commit) or deploy["sourceCommit"] != commit:
        raise RuntimeError("client and server build identities differ")
    artifacts = []
    for key, url_key, digest_key, pattern in (
        ("package", "url", "sha256", r"SB6-Windows-[0-9_-]+[.]zip"),
        ("linuxPackage", "linuxUrl", "linuxSha256", r"SB6-Linux-[0-9a-f]{40}[.]zip"),
        ("androidPackage", "androidUrl", "androidSha256", r"SB6-Android-[0-9a-f]{40}[.]apk"),
        ("portMasterPackage", "portMasterUrl", "portMasterSha256", rf"SB6-PortMaster-{commit}[.]zip"),
    ):
        if key == "linuxPackage" and key not in update:
            continue  # The private pipeline no longer builds the Linux client.
        name = update.pop(key)
        if not re.fullmatch(pattern, name):
            raise RuntimeError("invalid updater artifact filename")
        package = release.REPORTS / name
        if release.sha(package) != update[digest_key]:
            raise RuntimeError("updater artifact checksum mismatch")
        if key == "portMasterPackage":
            with ZipFile(package) as archive:
                info = json.loads(archive.read("superbomberman6/game/build-info.json"))
                if info != dict(sourceCommit=commit, protocol=deploy["protocol"], format=1):
                    raise RuntimeError("PortMaster build does not match server")
        elif package.suffix == ".zip":
            channel_path = update["folder"] + "/update-channel.txt" if key == "package" else "update-channel.txt"
            with ZipFile(package) as archive:
                if archive.read(channel_path).decode("utf-8").strip() != channel:
                    raise RuntimeError("client package is not configured for this private HML channel")
                info_path = channel_path.removesuffix("update-channel.txt") + "build-info.json"
                info = json.loads(archive.read(info_path))
                if info.get("sourceCommit") != commit or info.get("protocol") != deploy["protocol"]:
                    raise RuntimeError("packaged client identity does not match the server")
        artifacts.append(package)
        update[url_key] = channel + commit + "/" + name

    ssh = ["ssh", "-n", "-T", *release.ssh_options(), release.SSH]
    curl_repo = ["gh", "api", f"repos/{REPOSITORY}", "--jq", ".private"]
    if release.command(curl_repo, capture_output=True, text=True).stdout.strip() != "true":
        raise RuntimeError("refusing to publish outside a private repository")
    remote_stage = "/srv/sb6-hml/" + commit
    def mirror():
        release.retry_ssh([*ssh, f"mkdir -p {remote_stage}"], timeout=40)
        verify = [*ssh, f"cd {remote_stage} && sha256sum " + " ".join(file.name for file in artifacts)]
        expected = {file.name: release.sha(file) for file in artifacts}

        def matches(result):
            if result.returncode:
                return False
            actual = {name: digest for digest, name in (line.split() for line in result.stdout.splitlines())}
            return actual == expected

        cached = release.subprocess.run(verify, capture_output=True, text=True, timeout=60)
        if matches(cached):
            print("Verified existing HML packages on the VPS")
            return
        release.retry_ssh(["scp", *release.ssh_options(), *artifacts, f"{release.SSH}:{remote_stage}/"], timeout=1800)
        if not matches(release.retry_ssh(verify, capture_output=True, text=True)):
            raise RuntimeError("VPS package checksum mismatch")

    space = release.retry_ssh([*ssh, "df -B1 --output=avail /srv/sb6-hml"], capture_output=True, text=True)
    free = int(space.stdout.splitlines()[-1].strip())
    client_bytes = sum(artifact.stat().st_size for artifact in artifacts)
    server_archive = release.REPORTS / "linux-release.tar.gz"
    if free < client_bytes + 512 * 1024**2:
        raise RuntimeError("insufficient VPS space for the HML packages and server")
    mirror_before_deploy = free >= client_bytes + server_archive.stat().st_size + 2 * 1024**3
    if mirror_before_deploy:
        mirror()

    gh = ["gh", "release"]
    listed = release.command([*gh, "list", "-R", REPOSITORY, "--limit", "100", "--json", "tagName"],
                             capture_output=True, text=True)
    tag = release_tag(commit, [entry["tagName"] for entry in json.loads(listed.stdout or "[]")])
    existing = release.subprocess.run([*gh, "view", tag, "-R", REPOSITORY, "--json", "isDraft"],
                                     capture_output=True, text=True, timeout=45)
    if existing.returncode:
        release.command([*gh, "create", tag, "-R", REPOSITORY, "--draft", "--prerelease",
                         "--title", release_title(), "--notes", "Build " + commit])
    status = release.command([*gh, "view", tag, "-R", REPOSITORY, "--json", "isDraft,assets"],
                             capture_output=True, text=True)
    info = json.loads(status.stdout)
    uploaded_names = {asset["name"] for asset in info["assets"]}
    missing = [file for file in artifacts if file.name not in uploaded_names]
    if missing:
        release.command([*gh, "upload", tag, "-R", REPOSITORY, *missing], timeout=1800)

    active = fetch_json(HEALTH)
    if active.get("buildIdentity") != commit:
        release.deploy()
        active = fetch_json(HEALTH)
    if not active.get("ok") or active.get("buildIdentity") != commit or active.get("protocol") != deploy["protocol"]:
        raise RuntimeError("active VPS server does not match the release")
    if not mirror_before_deploy:
        mirror()
    smoke(release.ROOT / "Build/Distribution" / update["folder"] / "Super Bomberman 6.exe",
          release.REPORTS / f"hml-two-clients-{commit[:12]}-{release.time.time_ns()}")
    if info["isDraft"]:
        release.command([*gh, "edit", tag, "-R", REPOSITORY, "--draft=false", "--latest=false"])

    output = os.environ.get("GITHUB_OUTPUT")
    previous = previous_build(channel) if output else ""
    manifest = release.REPORTS / "hml-release.json"
    manifest.write_text(json.dumps({"body": "<!-- sb6-update:" + json.dumps(update, separators=(",", ":")) + " -->"}), encoding="utf-8")
    release.retry_ssh(["scp", *release.ssh_options(), manifest, f"{release.SSH}:{remote_stage}/release.json"], timeout=40)
    release.retry_ssh([*ssh, f"ln -sfn {commit}/release.json /srv/sb6-hml/.release-{commit} && mv -Tf /srv/sb6-hml/.release-{commit} /srv/sb6-hml/release.json"], timeout=40)
    if fetch_json(channel + "release.json") != json.loads(manifest.read_text(encoding="utf-8")):
        raise RuntimeError("HTTPS update manifest does not match the published release")
    publish_download_links(ssh, commit, [file.name for file in artifacts])
    remove_old_packages(ssh, commit)
    announce_build(output, previous, commit)
    print(f"Private HML release published for {commit} (protocol {deploy['protocol']})")


if __name__ == "__main__":
    main()
