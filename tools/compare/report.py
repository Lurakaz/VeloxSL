"""The medians of all runs of `run.py` as tables, with the smallest and the largest value where they matter.

    python3 report.py <folder> [<all runs in one file.json>]"""
import collections
import json
import pathlib
import statistics
import sys

runs = collections.defaultdict(list)
for path in sorted(pathlib.Path(sys.argv[1]).glob("*-*-*-*.json")):
    run = json.loads(path.read_text())
    runs[run["test"], run.get("players", 0), run["server"]].append(run)
servers = list(dict.fromkeys(s for _, _, s in sorted(runs, key=lambda k: k[2])))


def show(test, players, columns):
    for server in servers:
        found = runs.get((test, players, server))
        if not found:
            continue
        cells = []
        for value, form in columns:
            v = [value(r) for r in found]
            cells.append(f"{form.format(statistics.median(v))} ({form.format(min(v))} to {form.format(max(v))})")
        print(f"| {players} | {server} | {' | '.join(cells)} | {len(found)} |")


def table(title, test, heads, columns):
    numbers = sorted({n for t, n, _ in runs if t == test})
    if numbers:
        print(f"\n### {title}\n\n| Players | Server | {' | '.join(heads)} | Runs |\n|--:|---|{'--:|' * (len(heads) + 1)}")
        for n in numbers:
            show(test, n, columns)


table("Players over the network", "players",
      ["CPU, % of a core", "Frame p99, ms", "Longest frame, ms", "Position p50, ms old", "p99", "Datagrams/s each", "kB/s each", "Memory, MB"],
      [(lambda r: r["cpu"], "{:.1f}"), (lambda r: r["frame"]["p99_ms"], "{:.1f}"), (lambda r: r["frame"]["max_ms"], "{:.1f}"),
       (lambda r: r["clients"]["latency_ms"]["p50"], "{:.1f}"), (lambda r: r["clients"]["latency_ms"]["p99"], "{:.1f}"),
       (lambda r: r["clients"]["datagrams_s"], "{:.0f}"), (lambda r: r["clients"]["kB_s"], "{:.1f}"), (lambda r: r["rss_mb"], "{:.0f}")])
table("The same with plugins for LabAPI", "plugins", ["CPU, % of a core", "Frame p99, ms", "Longest frame, ms", "Position p99, ms old", "Memory, MB"],
      [(lambda r: r["cpu"], "{:.1f}"), (lambda r: r["frame"]["p99_ms"], "{:.1f}"), (lambda r: r["frame"]["max_ms"], "{:.1f}"),
       (lambda r: r["clients"]["latency_ms"]["p99"], "{:.1f}"), (lambda r: r["rss_mb"], "{:.0f}")])
table("New roles for ten walking players at a time, ping 50 ms", "respawns", ["CPU, % of a core", "Longest frame, ms", "Frames over 25 ms"],
      [(lambda r: r["cpu"], "{:.1f}"), (lambda r: r["frame"]["max_ms"], "{:.1f}"),
       (lambda r: sum(ms > 25 for ms in r["frame"]["longest_ms"]), "{:.0f}")])
for phase in ("standing", "active"):
    has = [k for k in runs if k[0] == "dummies" and phase in runs[k][0]]
    if has:
        print(f"\n### rust-sl's dummies, {phase}\n\n| Players | Server | CPU, % of a core | Frames/s | Frame p95, ms | p99 | Memory, MB | Runs |\n|--:|---|--:|--:|--:|--:|--:|--:|")
        for n in sorted({k[1] for k in has}):
            show("dummies", n, [(lambda r: r[phase]["cpu"]["avg"], "{:.1f}"), (lambda r: r[phase]["frame"]["fps"], "{:.1f}"),
                                (lambda r: r[phase]["frame"]["p95_ms"], "{:.1f}"), (lambda r: r[phase]["frame"]["p99_ms"], "{:.1f}"),
                                (lambda r: r[phase]["rss_mb"]["avg"], "{:.0f}")])
if any(t == "start" for t, _, _ in runs):
    print("\n### Start\n\n| | Server | Until it waits for players, s | Memory then, MB | Runs |\n|---|---|--:|--:|--:|")
    show("start", 0, [(lambda r: r["seconds"], "{:.2f}"), (lambda r: r["rss_mb"], "{:.0f}")])
if len(sys.argv) > 2:
    everything = [r for k in sorted(runs) for r in runs[k]]
    pathlib.Path(sys.argv[2]).write_text("[\n" + ",\n".join(json.dumps(r) for r in everything) + "\n]\n")
