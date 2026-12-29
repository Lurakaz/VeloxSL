"""train.py <server> <network|few|dummies|plugins>: lets a server that records its profile play what servers do. It is ended like with
Ctrl+C, for only then it writes the profile. `plugins` is `few` with the plugins in `SL_LABAPI`, a folder like `LabAPI`."""
import os
import pathlib
import signal
import sys

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent / "compare"))
import dummies                                        # noqa: E402
import players                                        # noqa: E402
from common import WORK, Server                       # noqa: E402


def stop(self):
    if self.proc.poll() is None:
        self.proc.send_signal(signal.SIGINT)
        assert self.proc.wait(60) == 0


Server.stop = stop
binary, what = sys.argv[1:3]
out = str(WORK / f"train-{what}.json")
if what == "dummies":
    sys.argv = ["", binary, "50", out, "--standing", "8", "--active", "25"]
    dummies.main()
else:
    many = what == "network"
    sys.argv = ["", binary, "60" if many else "12", out, "--dummies", "30" if many else "6", "--seconds", "25" if many else "15"]
    if what == "plugins":
        sys.argv += ["--labapi", "plugins=" + os.environ["SL_LABAPI"]]
    players.main()
