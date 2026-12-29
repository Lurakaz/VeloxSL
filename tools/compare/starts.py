"""How long a server takes until it waits for players, and how much memory it has ten seconds later.

    unshare -n python3 starts.py <server> <out.json>"""
import json
import os
import pathlib
import sys
import time

from common import prepare, start, theirs

out = pathlib.Path(sys.argv[2]).resolve()
prepare()
server = start(sys.argv[1], out.with_suffix(".log"))
try:
    assert server.ready.wait(90), "the server did not start"
    time.sleep(10)
    result = {"test": "start", "server": os.path.basename(sys.argv[1]), "seconds": round(server.ready_at, 3),
              "rss_mb": round(theirs.rss_mb(server.proc.pid), 1)}
    out.write_text(json.dumps(result))
    print(f"{result['server']:>16} started in {result['seconds']} s, {result['rss_mb']} MB", flush=True)
finally:
    server.stop()
