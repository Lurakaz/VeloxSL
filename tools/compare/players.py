"""Real network players on a server: every one of them is a client of its own that connects, loads, gets a role, walks through the
map and tells the server its position in every frame.

    unshare -n python3 players.py <server> <players> <out.json> [--seconds 12] [--respawns] [--link 50mbit] [--dummies 0] [--labapi name=folder]

It gives the processor time of the server, the length of its frames, and what arrives at the clients: how much, how evenly, and
how old a position is by then. `--respawns` gives ten walking players at a time a new role, every two seconds, with a ping of 50 ms.
`--dummies` adds those of rust-sl's benchmark, which shoot and use items and abilities. `--labapi` gives the server the plugins in a
folder like `LabAPI`. `SL_INSTALL` has to be a whole dedicated server then."""
import argparse
import json
import os
import pathlib
import shutil
import subprocess
import threading
import time

from common import HERE, WORK, Frames, frame_stats, prepare, start, theirs

# The roles of rust-sl's own test with a hundred clients (crates/sl-game/src/load.rs), and those of the new roles.
ROLES = [1, 6, 15, 1, 11, 18, 5, 1, 16, 6]
AGAIN = [1, 13, 18, 6, 15]


class Swarm:
    def __init__(self, players, fps=60):
        command = [str(HERE / "swarm/target/release/swarm"), "7777", str(players), str(fps), str(WORK / "paths.bin")]
        self.proc = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, bufsize=1)
        self.lines, self.cond = [], threading.Condition()
        threading.Thread(target=self.read, daemon=True).start()

    def read(self):
        for line in self.proc.stdout:
            with self.cond:
                self.lines.append(line.strip())
                self.cond.notify_all()

    def wait(self, word, timeout):
        end = time.monotonic() + timeout
        with self.cond:
            while True:
                for i, line in enumerate(self.lines):
                    if line.startswith(word):
                        return self.lines.pop(i)
                left = end - time.monotonic()
                if left <= 0 or self.proc.poll() is not None:
                    return None
                self.cond.wait(left)

    def send(self, text):
        self.proc.stdin.write(text + "\n")
        self.proc.stdin.flush()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("server"); ap.add_argument("players", type=int); ap.add_argument("output")
    ap.add_argument("--seconds", type=float, default=12)
    ap.add_argument("--respawns", action="store_true")
    ap.add_argument("--link")
    ap.add_argument("--dummies", type=int, default=0)
    ap.add_argument("--labapi")
    a = ap.parse_args()
    out = pathlib.Path(a.output).resolve()
    # The clients do not know the answer to the question a server asks somebody new.
    prepare(preauth_challenge="false")
    if a.labapi:
        name, folder = a.labapi.split("=", 1)
        plugins = WORK / "home/.config/SCP Secret Laboratory/LabAPI"
        shutil.rmtree(plugins, ignore_errors=True)
        shutil.copytree(folder, plugins)
    frames = Frames(a.server)
    server = start(a.server, out.with_suffix(".log"))
    result = {"test": "respawns" if a.respawns else "players", "server": os.path.basename(a.server), "players": a.players, "dummies": a.dummies,
              "link": a.link}
    if a.labapi:
        result.update(test="plugins", server=name)
    swarm = None

    def ask(command, reply):
        assert server.ask(command, reply, 20)[0], command
    try:
        assert server.ready.wait(90), "the server did not start"
        time.sleep(1)
        swarm = Swarm(a.players)
        assert swarm.wait("JOINED", 60 + a.players * 0.3), "not everyone joined"
        time.sleep(1)
        ask("forcestart", "Forced round start")
        ask("/roundlock enable", "Round lock enabled")
        time.sleep(1.5)
        for i in range(a.dummies):
            ask(f"/dummy spawn Bot{i}", "DUMMY#A dummy has been spawned")
        # Number 1 is the host, and the dummies come after the players.
        roles = {}
        for i in range(a.players):
            roles.setdefault(ROLES[i % 10], []).append(i + 2)
        scenario = theirs.Scenario(a.dummies)
        scenario.roles = {k + a.players: v for k, v in scenario.roles.items()}
        scenario.all = list(scenario.roles)
        for role in dict.fromkeys(scenario.roles.values()):
            roles.setdefault(role, []).extend(scenario.of(role))
        for role, group in roles.items():
            ask(f"/forceclass {theirs.ids(group)} {role}", f"Changed role of {len(group)} player")
        for command in scenario.equip():
            server.send(command)
        ask(f"/god {theirs.ids(range(2, a.players + a.dummies + 2))} enable", f"affected {a.players + a.dummies} player")
        assert swarm.wait("SPAWNED", 20), "not everyone spawned"
        everyone = theirs.ids(range(2, a.players + 2))
        # Every door open, so that they can walk through the whole facility like the ones who recorded the paths.
        ask("/open **", "Affected the following door")
        time.sleep(1)
        # Noclip brings each of them to the start of its path.
        ask(f"/noclip {everyone} enable", "affected")
        swarm.send("noclip"); time.sleep(0.5)
        swarm.send("place"); time.sleep(1.5)
        swarm.send("noclip"); time.sleep(0.5)
        ask(f"/noclip {everyone} disable", "affected")
        time.sleep(3)
        swarm.send("go")
        done = threading.Event()

        def fight():
            began = time.monotonic()
            for n in range(10 ** 9):
                if done.wait(max(began + n * theirs.TICK - time.monotonic(), 0)):
                    return
                for command in scenario.step(n):
                    server.send(command)
        if a.dummies:
            threading.Thread(target=fight, daemon=True).start()
        time.sleep(6)
        if a.link:
            subprocess.run([str(HERE / "slow.sh"), a.link], check=True, stderr=subprocess.DEVNULL)
            time.sleep(3)
        server.drain()
        pid = server.proc.pid
        swarm.send("begin")
        began, before = time.monotonic(), theirs.cpu_seconds(pid)
        if a.respawns:
            for n in range(max(10, a.players // 10)):
                group = [2 + (n * 10 + k) % a.players for k in range(10)]
                server.send(f"/forceclass {theirs.ids(group)} {AGAIN[n % 5]}")
                time.sleep(2)
        else:
            time.sleep(a.seconds)
        ended, after = time.monotonic(), theirs.cpu_seconds(pid)
        swarm.send("end")
        done.set()
        clients = json.loads(swarm.wait("RESULT", 10)[7:])
        assert clients["playing"] == a.players and not clients["problems"], clients
        result.update(cpu=round(100 * (after - before) / (ended - began), 2), rss_mb=round(theirs.rss_mb(pid), 1),
                      frame=frame_stats(frames.stop(), (began, ended)), clients=clients)
        out.write_text(json.dumps(result))
        f = result["frame"]
        print(f"{result['server']:>16} {a.players:>4} players: cpu {result['cpu']:6.2f}%  {f['fps']:.2f} frames/s, p99 {f['p99_ms']:.1f} ms, "
              f"longest {f['longest_ms'][:3]} ms | position p50 {clients['latency_ms']['p50']:.1f} p99 {clients['latency_ms']['p99']:.1f} ms old | "
              f"{clients['datagrams_s']:.0f} datagrams/s, {clients['kB_s']:.1f} kB/s", flush=True)
    finally:
        if swarm:
            swarm.proc.kill()
        server.stop()
        if a.labapi:
            shutil.rmtree(plugins, ignore_errors=True)


if __name__ == "__main__":
    main()
