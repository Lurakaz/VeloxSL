"""chart.py <results.json> <out.png>: the picture in the README, from the runs that report.py put into one file. Needs matplotlib and the font Inter."""
import collections
import json
import statistics
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.patches import PathPatch
from matplotlib.path import Path

COLORS = {"rust-sl": "#f47230", "veloxsl": "#257de0"}
NAMES = {"rust-sl": "rust-sl 1.6.0", "veloxsl": "VeloxSL"}
INK, SOFT, GRID = "#191919", "#666666", "#e6e6e6"
plt.rcParams.update({"font.family": ["Inter"], "font.size": 10.5, "axes.edgecolor": GRID, "text.color": INK,
                     "xtick.color": SOFT, "ytick.color": SOFT})

runs = collections.defaultdict(list)
for r in json.load(open(sys.argv[1])):
    runs[r["test"], r.get("players", 0), r["server"]].append(r)
median = lambda test, n, server, value: statistics.median(value(r) for r in runs[test, n, server])
players = sorted({n for t, n, _ in runs if t == "players"})

figure, (work, delay, stop) = plt.subplots(1, 3, figsize=(8.6, 3.35), width_ratios=[1.25, 1.25, 1], dpi=220)


def title(axes, head, below):
    axes.text(0, 1.155, head, transform=axes.transAxes, fontsize=12, fontweight="semibold", va="bottom")
    axes.text(0, 1.06, below, transform=axes.transAxes, fontsize=9, color=SOFT, va="bottom")
    axes.spines[["top", "right", "left"]].set_visible(False)
    axes.tick_params(length=0)
    axes.set_axisbelow(True)


def lines(axes, x, value, form):
    top = 0
    for server, color in COLORS.items():
        y = [median("players", n, server, value) for n in x]
        top = max(top, *y)
        axes.plot(x, y, color=color, lw=2, marker="o", ms=5.5, mec="white", mew=1, clip_on=False, zorder=3)
        axes.annotate(form.format(y[-1]), (x[-1], y[-1]), xytext=(7, 0), textcoords="offset points", va="center", fontweight="semibold")
    axes.set_ylim(0, top * 1.08)
    axes.set_xlim(0, players[-1])
    axes.set_xticks([n for n in players if n != 1])
    axes.set_xlabel("players", color=SOFT, fontsize=9)
    axes.grid(axis="y", color=GRID, lw=0.8)
    axes.locator_params(axis="y", nbins=4)


title(work, "Work for the server", "% of one processor core")
lines(work, players, lambda r: r["cpu"], "{:.0f}%")
title(delay, "Until others see you move", "milliseconds in the worst 1 of 100 cases")
# Somebody alone has nobody to see him.
lines(delay, players[1:], lambda r: r["clients"]["latency_ms"]["p99"], "{:.0f} ms")
title(stop, "Longest stop", "milliseconds, while players respawn")


def bar(axes, x, height, color, width=0.5, round_x=0.05, round_y=1.6):
    """With round corners at the end that shows the value."""
    l, r, t = x - width / 2, x + width / 2, height
    points = [(l, 0), (l, t - round_y), (l, t), (l + round_x, t), (r - round_x, t), (r, t), (r, t - round_y), (r, 0), (l, 0)]
    codes = [Path.MOVETO, Path.LINETO, Path.CURVE3, Path.CURVE3, Path.LINETO, Path.CURVE3, Path.CURVE3, Path.LINETO, Path.CLOSEPOLY]
    axes.add_patch(PathPatch(Path(points, codes), color=color, lw=0, zorder=3))


for place, (server, color) in enumerate(COLORS.items()):
    v = median("respawns", 100, server, lambda r: r["frame"]["max_ms"])
    bar(stop, place, v, color)
    stop.annotate(f"{v:.0f} ms", (place, v), xytext=(0, 4), textcoords="offset points", ha="center", fontweight="semibold")
    stop.set_ylim(0, max(stop.get_ylim()[1] if place else 0, v * 1.08))
stop.spines["bottom"].set_color(GRID)
stop.set_xticks([0, 1], [NAMES[s].replace(" 1.6.0", "") for s in COLORS], color=INK)
stop.set_xlim(-0.6, 1.6)
stop.set_yticks([])
stop.axhline(1000 / 60, color=SOFT, lw=0.9, ls=(0, (3, 3)), zorder=4)
stop.text(1.65, 1000 / 60, "one\nframe", fontsize=8.5, color=SOFT, va="center", ha="left", clip_on=False, linespacing=1.05)
handles = [plt.Line2D([], [], color=c, marker="o", lw=2, ms=5.5, mec="white", label=NAMES[s]) for s, c in COLORS.items()]
figure.legend(handles=handles, loc="lower left", bbox_to_anchor=(0.045, -0.005), ncols=2, frameon=False, fontsize=9.5)
figure.subplots_adjust(left=0.05, right=0.95, top=0.80, bottom=0.215, wspace=0.42)
figure.savefig(sys.argv[2], facecolor="white")
