"""rust-sl's own benchmark (tools/bench) with any server: dummies that walk, shoot, use items and use abilities, without a network.

    unshare -n python3 dummies.py <server> <players> <out.json> [--standing 10] [--active 30]"""
import argparse
import json
import os
import pathlib
import time

from common import Frames, frame_stats, prepare, start, theirs


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("server"); ap.add_argument("players", type=int); ap.add_argument("output")
    ap.add_argument("--standing", type=float, default=10); ap.add_argument("--active", type=float, default=30)
    a = ap.parse_args()
    out = pathlib.Path(a.output).resolve()
    prepare()
    frames = Frames(a.server)
    server = start(a.server, out.with_suffix(".log"))
    result = {"test": "dummies", "server": os.path.basename(a.server), "players": a.players}
    try:
        assert server.ready.wait(90), "the server did not start"
        time.sleep(3)
        scenario, run = theirs.Scenario(a.players), theirs.Run(server)
        scenario.spawn(server)
        server.drain()
        raw = {"standing": run.phase(a.standing, None, warmup=3)}
        if a.players:
            raw["active"] = run.phase(a.active, scenario.step, warmup=8)
        times = frames.stop()
        for name, phase in raw.items():
            s = theirs.summary(phase)
            result[name] = {"cpu": s["cpu"], "rss_mb": s["rss_mb"], "actions": phase["actions"], "frame": frame_stats(times, phase["window"])}
        out.write_text(json.dumps(result))
        for name in raw:
            r = result[name]
            print(f"{result['server']:>16} {a.players:>4} dummies {name:>8}: cpu {r['cpu']['avg']:6.2f}%  {r['frame']['fps']:.2f} frames/s, "
                  f"p95 {r['frame']['p95_ms']:.1f} p99 {r['frame']['p99_ms']:.1f} ms, {r['rss_mb']['avg']:.0f} MB", flush=True)
    finally:
        server.stop()


if __name__ == "__main__":
    main()
