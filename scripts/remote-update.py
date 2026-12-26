"""Run on the remote Airgetlam service host via authenticated SSH."""
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.request

WINDOWS = os.name == "nt"
ROOT = Path(r"C:\Program Files\Airgetlam" if WINDOWS else "/opt/airgetlam")
NAME = "airgetlam.exe" if WINDOWS else "airgetlam"
PORT = 8317
REPO = "Root50199/Airgetlam-Releases"


def state():
    local = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with local.open(f"http://127.0.0.1:{PORT}/api/v2/connection", timeout=3) as response:
        data = json.load(response)
    if not isinstance(data.get("running"), bool) or not data.get("revision"):
        raise ValueError("Invalid viewer response")
    return data


def service(action):
    if WINDOWS:
        sc = str(Path(os.environ["SystemRoot"]) / "System32" / "sc.exe")
        subprocess.run([sc, action, "airgetlam"], check=True, timeout=45)
        if action == "stop":
            for _ in range(45):
                info = subprocess.check_output([sc, "query", "airgetlam"], timeout=5)
                if re.search(rb":\s+1\s+STOPPED", info):
                    return
                time.sleep(1)
            raise RuntimeError("Service did not stop")
    else:
        subprocess.run(["/usr/bin/systemctl", action, "airgetlam.service"], check=True, timeout=60)


def verify(revision, running):
    for _ in range(45):
        try:
            data = state()
            if data["revision"].startswith(revision) and not data.get("failed") and data["running"] == running:
                return
        except (OSError, ValueError):
            pass
        time.sleep(1)
    raise RuntimeError("Build or capture state failed verification")


def download(revision, stage):
    with urllib.request.urlopen(f"https://api.github.com/repos/{REPO}/releases/latest", timeout=20) as r:
        release = json.load(r)
    tag = release["tag_name"]
    match = re.search(r"\bbuilt from\s+\x60?([a-f0-9]{7,40})\b", release["body"], re.I)
    if not re.fullmatch(r"v?\d+\.\d+\.\d+", tag) or not match or match[1].lower() != revision:
        raise ValueError("Release changed. Check for updates again.")
    asset = next((a for a in release["assets"] if a["name"] == NAME), None)
    if not asset or not 0 < asset["size"] <= 536870912:
        raise ValueError("Missing or oversized release asset")
    sha = hashlib.sha256()
    with urllib.request.urlopen(f"https://github.com/{REPO}/releases/download/{tag}/{NAME}", timeout=60) as r, stage.open("xb") as out:
        while block := r.read(262144):
            out.write(block)
            sha.update(block)
            if out.tell() > asset["size"]:
                raise ValueError("Oversized download")
    if stage.stat().st_size != asset["size"] or "sha256:" + sha.hexdigest() != asset.get("digest"):
        raise ValueError("GitHub digest mismatch")
    stage.chmod(0o755)


def install(revision, stage):
    binary = ROOT / NAME
    backup = ROOT / (NAME + ".previous")
    if binary.is_symlink() or not binary.is_file():
        raise ValueError("Expected a regular installed parser file")
    original = state()
    if original["revision"].startswith(revision):
        verify(revision, original["running"])
        return
    download(revision, stage)
    original = state()
    if original.get("failed"):
        raise RuntimeError("Check current capture health first")
    shutil.copy2(binary, stage.parent / "backup")
    os.replace(stage.parent / "backup", backup)
    service("stop")
    try:
        os.replace(stage, binary)
        service("start")
        verify(revision, original["running"])
    except Exception as problem:
        try:
            service("stop")
        except Exception:
            pass  # A failed start may already have stopped the service.
        os.replace(backup, binary)
        service("start")
        verify(original["revision"], original["running"])
        raise RuntimeError(f"Previous version restored after {problem}") from problem


def main():
    args = sys.argv[1:]
    if "SSH_ORIGINAL_COMMAND" in os.environ:
        cmd = os.environ["SSH_ORIGINAL_COMMAND"].split()
        if cmd[:1] != ["nuadha-update"]:
            raise ValueError("Unsupported command")
        args = cmd[1:]
    if len(args) != 2 or args[0] != str(PORT) or not re.fullmatch("[a-f0-9]{7,40}", args[1]):
        raise ValueError("Expected configured port and release revision")
    if platform.machine().lower() not in ("amd64", "x86_64") or sys.platform not in ("win32", "linux"):
        raise ValueError("Only Windows and Linux x64 are supported")
    lock = ROOT / ".nuadha-update.lock"
    lock.mkdir()
    try:
        with tempfile.TemporaryDirectory(dir=ROOT) as folder:
            install(args[1], Path(folder) / "new")
    finally:
        lock.rmdir()


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        sys.exit(str(error))
