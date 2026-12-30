"""placeless.py <program.exe>...: rustc names the import libraries it makes after the folder it works in, and the linker keeps these
names in the table of symbols. This overwrites the folder in them."""
import pathlib
import re
import sys

FOLDER = re.compile(rb"(?<=\0)[A-Za-z0-9_]+_deps_(?=rustc[A-Za-z0-9]{6}_[a-z0-9_]+_dll_imports_lib)")

for path in map(pathlib.Path, sys.argv[1:]):
    program, count = FOLDER.subn(lambda m: b"_" * len(m[0]), path.read_bytes())
    path.write_bytes(program)
    print(f"{path.name}: {count} names")
