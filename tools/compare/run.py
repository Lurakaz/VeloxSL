"""Everything, for two or more servers in turns: within every test one after the other, and all of it again and again, so that a
machine that gets slower or faster in the meantime does so for all of them.

    sudo SL_INSTALL=<server folder> python3 run.py <out folder> <server> <server> ... [--rounds 5] [--only players,respawns,dummies,start]
        [--labapi <name>=<folder with plugins> ...]

The plugins of `--labapi` only run on the last server."""
import argparse
import pathlib
import subprocess
import sys

HERE = pathlib.Path(__file__).resolve().parent
TESTS = [
    # test, players, script and arguments, in how many of the rounds
    *(("players", n, ["players.py", "{}", str(n), "{}"], 9) for n in (1, 20, 50, 100, 200)),
    ("respawns", 100, ["players.py", "{}", "100", "{}", "--respawns"], 9),
    *(("dummies", n, ["dummies.py", "{}", str(n), "{}"], 3) for n in (0, 10, 25, 50, 100)),
    *(("start", k, ["starts.py", "{}", "{}"], 9) for k in (1, 2)),
]
# With how many players the plugins run.
PLUGINS = (20, 50, 100)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("folder"); ap.add_argument("servers", nargs="+")
    ap.add_argument("--rounds", type=int, default=5); ap.add_argument("--only", default="players,respawns,dummies,start")
    ap.add_argument("--labapi", action="append", default=[])
    a = ap.parse_args()
    folder = pathlib.Path(a.folder)
    folder.mkdir(parents=True, exist_ok=True)

    def once(test, n, name, number, server, command, *more):
        out = folder / f"{test}-{n}-{name}-{number}.json"
        if out.exists():
            return
        script, *rest = command
        gaps = iter([server, str(out)])
        line = [sys.executable, str(HERE / script), *(next(gaps) if r == "{}" else r for r in rest), *more]
        for _ in range(2):
            if subprocess.run(["unshare", "-n", *line], timeout=300).returncode == 0:
                break
            print("failed, once more:", out.name, flush=True)

    for number in range(1, a.rounds + 1):
        for test, n, command, rounds in TESTS:
            if test not in a.only.split(",") or number > rounds:
                continue
            for server in a.servers if number % 2 else reversed(a.servers):
                once(test, n, pathlib.Path(server).name, number, server, command)
            if test == "players" and n in PLUGINS:
                for plugins in a.labapi if number % 2 else reversed(a.labapi):
                    once("plugins", n, plugins.split("=")[0], number, a.servers[-1], command, "--labapi", plugins)


if __name__ == "__main__":
    main()
