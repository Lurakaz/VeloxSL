"""raw2text.py <out.proftext> <in.profraw>...: raw IR profiles of LLVM 19 to 22 (format 10) as text, which llvm-profdata of any version
turns into an indexed profile that newer compilers read. Written from the layout in LLVM's InstrProfData.inc."""
import collections, struct, sys, zlib, hashlib

def uleb(b, at):
    value = shift = 0
    while True:
        c = b[at]; at += 1
        value |= (c & 127) << shift; shift += 7
        if c < 128:
            return value, at

def names_of(b):
    at, out = 0, []
    while at < len(b):
        if b[at] == 0:              # padding between the parts
            at += 1; continue
        size, at = uleb(b, at); packed, at = uleb(b, at)
        part = b[at:at + (packed or size)]; at += packed or size
        if packed:
            part = zlib.decompress(part)
        assert len(part) == size
        out += part.split(b"\x01")
    return out

def read(path, functions):
    b = open(path, "rb").read()
    H = struct.unpack_from("<16Q", b)
    magic, version, ids, records, before, counters, after, bits, after_bits, names, counters_delta, bits_delta, names_delta, vtables, vnames, last = H
    assert magic == 0xff6c70726f667281 and version & 0xffffffff == 10, "not a raw profile of format 10"
    assert version >> 56 & 1, "not an IR profile"
    assert vtables == 0 and last == 2
    at = 16 * 8 + ids
    data = at; at += records * 64 + before
    first = at; at += counters * 8 + after + bits + after_bits
    name = {int.from_bytes(hashlib.md5(n).digest()[:8], "little"): n for n in names_of(b[at:at + names])}
    at += names; at += -at % 8
    rows, pointers = [], {}
    for i in range(records):
        ref, hash_, relative, _, function, _, count = struct.unpack_from("<6QI", b, data + i * 64)
        sites = struct.unpack_from("<3H", b, data + i * 64 + 52)
        # The pointer is relative to its own record.
        start = (relative - (counters_delta - i * 64)) & (1 << 64) - 1
        assert start % 8 == 0 and start // 8 + count <= counters, (path, i)
        rows.append((ref, hash_, struct.unpack_from(f"<{count}Q", b, first + start), sites))
        if function:
            pointers[function] = ref
    for ref, hash_, values, sites in rows:
        kinds = {}
        if any(sites):
            total, number = struct.unpack_from("<2I", b, at)
            p = at + 8
            for _ in range(number):
                kind, n = struct.unpack_from("<2I", b, p)
                per = b[p + 8:p + 8 + n]; p += 8 + n; p += -p % 8
                kinds[kind] = []
                for k in per:
                    kinds[kind].append(collections.Counter(dict(struct.unpack_from("<2Q", b, p + j * 16) for j in range(k)))); p += k * 16
            assert p <= at + total
            at += total
        if ref not in name:
            continue
        entry = functions.setdefault((name[ref], hash_), [[0] * len(values), {}])
        assert len(entry[0]) == len(values)
        entry[0] = [x + y for x, y in zip(entry[0], values)]
        for kind, all_ in kinds.items():
            if kind == 0:
                all_ = [collections.Counter({name[pointers[v]]: c for v, c in s.items() if v in pointers and pointers[v] in name}) for s in all_]
            old = entry[1].setdefault(kind, [collections.Counter() for _ in all_])
            for o, s in zip(old, all_):
                o.update(s)
    assert at <= len(b), (at, len(b))

functions = {}
for path in sys.argv[2:]:
    read(path, functions)
with open(sys.argv[1], "wb") as f:
    f.write(b":ir\n")
    for (n, h), (counts, kinds) in functions.items():
        if not any(counts):
            # A function that never ran: its zeros say so.
            pass
        f.write(n + b"\n" + str(h).encode() + b"\n" + str(len(counts)).encode() + b"\n")
        f.write(b"".join(str(c).encode() + b"\n" for c in counts))
        kinds = {k: v for k, v in kinds.items() if k in (0, 1)}
        if kinds:
            f.write(str(len(kinds)).encode() + b"\n")
            for kind, sites in sorted(kinds.items()):
                f.write(str(kind).encode() + b"\n" + str(len(sites)).encode() + b"\n")
                for s in sites:
                    best = s.most_common(24)
                    f.write(str(len(best)).encode() + b"\n")
                    for v, c in best:
                        f.write((v if kind == 0 else str(v).encode()) + b":" + str(c).encode() + b"\n")
        f.write(b"\n")
print(len(functions), "functions,", sum(any(c) for c, _ in functions.values()), "of them ran")
