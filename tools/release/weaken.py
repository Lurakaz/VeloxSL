"""weaken.py <version> <program>...: lets programs that were built on a new Linux start on one with this version of glibc, like 2.35.

Rust's standard library uses some functions only if the system has them. The linker still notes the version of glibc they came with, and an
older system then refuses the whole program. This takes out the versions that are newer, if no function of theirs has to be there."""
import pathlib
import struct
import sys

DYNSYM, VERSYM, VERNEED, WEAK, ANY = 11, 0x6fffffff, 0x6ffffffe, 2, 1
number = lambda version: [int(n) for n in version.split("_")[-1].split(".")]

for name in sys.argv[2:]:
    path = pathlib.Path(name)
    b = bytearray(path.read_bytes())
    assert b[:6] == b"\x7fELF\x02\x01", "not a program for 64-bit Linux"
    at, size, count = struct.unpack_from("<Q", b, 40)[0], *struct.unpack_from("<2H", b, 58)
    sections = [struct.unpack_from("<2I4Q2I2Q", b, at + i * size) for i in range(count)]
    find = lambda kind: next(s for s in sections if s[1] == kind)
    symbols, versions, needs = find(DYNSYM), find(VERSYM), find(VERNEED)
    strings = sections[symbols[6]][4]
    text = lambda offset: b[strings + offset:b.index(0, strings + offset)].decode()
    users = {}
    for i in range(symbols[5] // 24):
        where, kind = versions[4] + i * 2, b[symbols[4] + i * 24 + 4] >> 4
        users.setdefault(struct.unpack_from("<H", b, where)[0] & 0x7fff, []).append((where, kind))
    entry = needs[4]
    while True:
        _, left, file, first, following = struct.unpack_from("<2H3I", b, entry)
        # `link` is the place that says how far it is from `before` to the next one.
        before, link, aux = entry, entry + 8, entry + first
        for _ in range(left):
            _, _, index, version, further = struct.unpack_from("<I2H2I", b, aux)
            if text(version).startswith("GLIBC_") and number(text(version)) > number(sys.argv[1]):
                mine = users.get(index & 0x7fff, [])
                assert all(kind == WEAK for _, kind in mine), f"{path.name} needs {text(version)}"
                for where, _ in mine:
                    struct.pack_into("<H", b, where, ANY)
                struct.pack_into("<I", b, link, aux + further - before if further else 0)
                left -= 1
                struct.pack_into("<H", b, entry + 2, left)
                print(f"{path.name} does without {text(version)}")
            else:
                before, link = aux, aux + 12
            aux += further
        if not following:
            break
        entry += following
    path.write_bytes(b)
