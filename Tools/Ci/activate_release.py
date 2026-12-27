"""VM side of CI deployment: safe archive extraction and immediate activation."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import tarfile
import time


RUN = r"[0-9a-f]{12}-[0-9]+-[0-9]+"  # What release.py puts in every name of a deployment.
DIAGNOSTIC_DAYS = 14


def remove(path):
    if path.is_symlink():
        return
    if path.is_dir():
        shutil.rmtree(path)
    elif path.exists():
        path.unlink()
    print("Removed", path.name, flush=True)


def clean(base, keep=()):
    """Leftovers of older deployments. The server, its rollbacks, the room logs and community/ are never listed here."""
    try:
        for path in base.iterdir():
            if path.name in keep:
                continue
            if re.fullmatch(rf"ci-{RUN}\.tar\.gz|server-ci-{RUN}", path.name):
                remove(path)
            rollback = re.fullmatch(rf"(backup-ci-{RUN})-supervisor\.py", path.name)
            if rollback and not (base / rollback[1]).is_dir():
                remove(path)
        smokes = [p for p in base.iterdir() if re.fullmatch(rf"server-ci-{RUN}-smoke", p.name)]
        for path in sorted(smokes, key=lambda p: p.stat().st_mtime, reverse=True)[3:]:
            remove(path)
        diagnostics = Path.home() / ".config/unity3d/MauricioSuporte/Super Bomberman 6/Diagnostics/Movement"
        for path in diagnostics.glob("motion-*.jsonl"):
            if path.stat().st_mtime < time.time() - DIAGNOSTIC_DAYS * 86400:
                remove(path)
    except OSError as error:  # Never a reason to stop or undo a release.
        print("Cleanup incomplete:", error, flush=True)


def activate(name, stage_name, backup_name):
    if any(not re.fullmatch(r"[a-z0-9][a-z0-9-]{3,70}", x) for x in (name, stage_name, backup_name)):
        raise ValueError("invalid release names")
    base = Path.home() / "sb6"
    clean(base, keep=(name + ".tar.gz",))
    try:
        install(base, name, stage_name, backup_name)
    finally:  # Every attempt uploads its own copy again, so a failed one leaves nothing behind but its log.
        clean(base)
        for path in (base / (name + ".tar.gz"), base / stage_name):
            if path.exists():
                remove(path)


def install(base, name, stage_name, backup_name):
    if shutil.disk_usage(base).free < 2 * 1024**3:
        raise RuntimeError("less than 2 GiB free; release left unchanged")
    print("Validating archive and preparing stage", stage_name, flush=True)
    stage = base / stage_name
    stage.mkdir(mode=0o700)
    print("Extracting server archive", flush=True)
    with tarfile.open(base / (name + ".tar.gz"), "r:gz") as package:
        for item in package.getmembers():
            if not (item.isfile() or item.isdir()) or not (stage / item.name).resolve().is_relative_to(stage.resolve()):
                raise ValueError("unsafe archive member")
        if hasattr(tarfile, "data_filter"):
            package.extractall(stage, filter="data")
        else:
            # Older Debian 12 Python: the explicit regular-file/path checks above
            # provide the same required boundary without the newer filter API.
            package.extractall(stage)
    (stage / "SB6.x86_64").chmod(0o700)
    print("Running boot/KCP preflight and activation", flush=True)
    subprocess.run(["python3", "-u", str(base / "ci-tools/deploy_staged.py"), stage_name, backup_name], check=True, timeout=360)
    # Retain three CI rollbacks only. Manually named backups are never touched.
    backups = sorted((p for p in base.glob("backup-ci-*")
                      if p.is_dir() and not p.is_symlink() and (p / "deployment.json").is_file()),
                     key=lambda p: p.stat().st_mtime, reverse=True)
    for obsolete in backups[3:]:
        if obsolete.resolve().parent != base.resolve():
            raise RuntimeError("rollback path escaped deployment directory")
        shutil.rmtree(obsolete)
        supervisor = base / (obsolete.name + "-supervisor.py")
        if supervisor.is_file() and not supervisor.is_symlink():
            supervisor.unlink()
    print("Published", stage_name, "rollback", backup_name, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("name")
    parser.add_argument("stage")
    parser.add_argument("backup")
    args = parser.parse_args()
    activate(args.name, args.stage, args.backup)
