"""Write ra_commands.json from commands.json: what the Remote Admin window gets of each command."""
import json

from dump import OUTPUT


def entry(c):
    text = c["description"]
    # QueryProcessor.CommandDescriptionSyncMaxLength. The window has a help command of its own.
    return dict(command=c["command"], usage=c["usage"], description=text[:80] + "..." if text and len(text) > 80 else text,
                aliases=c["aliases"], hidden=c["hidden"] or c["command"] == "help")


if __name__ == "__main__":
    commands = json.loads((OUTPUT / "commands.json").read_text(encoding="utf8"))["ra"]
    rows = (json.dumps(entry(c), ensure_ascii=False) for c in sorted(commands, key=lambda c: c["command"]))
    (OUTPUT / "ra_commands.json").write_text("[\n  " + ",\n  ".join(rows) + "\n]\n", encoding="utf8", newline="\n")
