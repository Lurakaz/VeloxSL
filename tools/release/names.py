"""names.py <in.proftext> <libraries of the other build> <its program> <program's crate> <out.proftext>

The names of functions hold a number for every crate they touch, and a build for another target has other numbers. This gives a profile
the names of such a build. The libraries of a build that optimises across crates hold bitcode, which only their own LLVM can read, so the
names are found in the bytes."""
import collections
import pathlib
import re
import sys

DIGITS = b"0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"
CRATE = re.compile(rb"Cs([0-9A-Za-z]{5,14})_(\d+)([a-z_][a-z_0-9]*)")
source, folder, program, own, target = sys.argv[1:6]


def crates(blob):
    """Every crate with its number, and what comes behind it: enough to tell versions of one crate apart."""
    for m in CRATE.finditer(blob):
        n = int(m[2])
        if len(name := m[3][:n]) == n:
            yield name, m[1], blob[m.start(3) + n:m.start(3) + n + 18]


def unit(number):
    """The name of a compilation unit has the same number in hexadecimal."""
    v = 0
    for c in number:
        v = v * 62 + DIGITS.index(c)
    return b"%016x" % (v + 2)


text = pathlib.Path(source).read_bytes()
here, there = (collections.defaultdict(lambda: collections.defaultdict(set)) for _ in range(2))
for line in set(text.split(b"\n")):
    if b"_R" in line and b" " not in line:
        for crate, number, rest in crates(line):
            here[crate][number].add(rest)
for path in [*pathlib.Path(folder).glob("*.rlib"), pathlib.Path(program)]:
    for crate, number, rest in crates(path.read_bytes()):
        # The program is only asked for itself: what is left in it of the others says less than their libraries.
        if (path.suffix == ".rlib") != (crate == own.encode()):
            there[crate][number].add(rest)
numbers, without = {}, []
for crate, mine in sorted(here.items()):
    theirs = dict(there.get(crate, {}))
    for number in sorted(mine, key=lambda n: -len(mine[n])):
        if not theirs:
            without.append(crate.decode())
            break
        numbers[number] = max(theirs, key=lambda n: len(mine[number] & theirs[n]))
        if len(mine) > 1:
            del theirs[numbers[number]]
units = {unit(a): unit(b) for a, b in numbers.items()}
text = re.sub(rb"(?<=Cs)[0-9A-Za-z]{5,14}(?=_\d)", lambda m: numbers.get(m[0], m[0]), text)
text = re.sub(rb"(?<=\.)[0-9a-f]{16}(?=-cgu\.)", lambda m: units.get(m[0], m[0]), text)
pathlib.Path(target).write_bytes(text)
print(len(numbers), "crates have other names there, not found:", ", ".join(without) or "none")
