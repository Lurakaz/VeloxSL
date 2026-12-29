"""What the measurements share: the folders, the configuration of the server, and the time of every frame.

`SL_INSTALL` is a folder of the dedicated server. Only its ConfigTemplates are used. Everything written goes to `WORK`,
which is `work` next to this file unless set."""
import os
import pathlib
import re
import statistics
import subprocess
import sys

HERE = pathlib.Path(__file__).resolve().parent
WORK = pathlib.Path(os.environ.get("WORK", HERE / "work")).resolve()
if "SL_INSTALL" not in os.environ:
    sys.exit("SL_INSTALL has to be a folder of the SCP: Secret Laboratory Dedicated Server")
INSTALL = pathlib.Path(os.environ["SL_INSTALL"]).resolve()
# rust-sl's own benchmark: how a server is started and talked to, and the scenario of the dummies.
sys.path.insert(0, str(HERE.parent / "bench"))
os.environ["HOME"] = str(WORK / "home")
import bench as theirs                                # noqa: E402
from server import Server                             # noqa: E402,F401

SETTINGS = {
    "max_players": "220", "server_tickrate": "60", "map_seed": "1", "online_mode": "false",
    "idle_mode_enabled": "false", "afk_time": "0", "disable_decontamination": "true",
    "dms_enabled": "false", "spawn_protect_enabled": "false", "forward_ports": "false",
}
TRACING = "/sys/kernel/tracing"


def prepare(port=7777, **more):
    """The same configuration for every server, and a loopback device in this network namespace."""
    subprocess.run(["ip", "link", "set", "lo", "up"], check=True)
    text = (INSTALL / "ConfigTemplates/config_gameplay.template.txt").read_text("utf-8-sig")
    for key, value in {**SETTINGS, **more}.items():
        text, count = re.subn(rf"(?m)^{key}:.*$", f"{key}: {value}", text)
        assert count == 1, key
    folder = WORK / f"home/.config/SCP Secret Laboratory/config/{port}"
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "config_gameplay.txt").write_text(text, "utf-8")


def start(binary, log):
    return Server("rust", str(INSTALL), os.path.realpath(binary), log=str(log), port=7777)


def put(path, text):
    with open(f"{TRACING}/{path}", "w") as f:
        f.write(text)


class Frames:
    """Notes when each frame begins to send: a probe of the kernel on `Server::late_update`, which runs once in every frame."""

    def __init__(self, binary, symbol="Server11late_update"):
        binary = os.path.realpath(binary)
        names = subprocess.run(["nm", binary], capture_output=True, text=True).stdout.splitlines()
        places = sorted({int(l.split()[0], 16) for l in names if symbol in l and l.split()[1] in "tT" and ".cold" not in l})
        assert places, "the program has no such function"
        segments = []
        for line in subprocess.run(["readelf", "-lW", binary], capture_output=True, text=True).stdout.splitlines():
            p = line.split()
            if p and p[0] == "LOAD":
                segments.append([int(x, 16) for x in (p[1], p[2], p[4])])
        put("trace_clock", "mono")
        put("buffer_size_kb", "16384")
        put("events/enable", "0")
        put("uprobe_events", "")
        with open(f"{TRACING}/uprobe_events", "w") as f:
            for i, at in enumerate(places):
                offset = next(at - v + o for o, v, size in segments if v <= at < v + size)
                f.write(f"p:compare/frame{i} {binary}:{hex(offset)}\n")
        put("trace", "")
        put("events/compare/enable", "1")

    def stop(self):
        put("events/compare/enable", "0")
        with open(f"{TRACING}/trace") as f:
            times = [float(m[1]) for m in (re.search(r"\s(\d+\.\d+): frame\d", line) for line in f) if m]
        put("uprobe_events", "")
        put("trace", "")
        return times


def frame_stats(times, window):
    inside = [t for t in times if window[0] <= t <= window[1]]
    ms = sorted((b - a) * 1000 for a, b in zip(inside, inside[1:]))
    pick = lambda q: round(ms[min(len(ms) - 1, int(q * len(ms)))], 3)
    return {"fps": round(len(ms) / (inside[-1] - inside[0]), 2), "avg_ms": round(statistics.fmean(ms), 3), "p50_ms": pick(.5),
            "p95_ms": pick(.95), "p99_ms": pick(.99), "max_ms": round(ms[-1], 3), "longest_ms": [round(m, 1) for m in ms[:-21:-1]]}
