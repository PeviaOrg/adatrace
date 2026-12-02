#!/usr/bin/env python3
"""Build the vendored tree-sitter-ada parser into native libraries for every supported OS.

The libraries are committed under ada-astgen/native/prebuilt/runtimes/<rid>/native/, so a fresh
clone builds and runs with only the .NET SDK installed (no Python, no C compiler). This script
exists to (re)produce them and to prove they match the vendored sources:

    python -m pip install -r ada-astgen/native/requirements.txt   # zig, pinned
    python ada-astgen/native/build_native.py --all                # rebuild every RID in place
    python ada-astgen/native/build_native.py --all --check        # CI: rebuild elsewhere, compare bytes

zig (`python -m ziglang cc`, from the pinned ziglang package) cross-compiles every target from any host,
and its output is deterministic for a fixed version and flags, which is what makes --check work.
Standard library only; fails loudly.
"""

from __future__ import annotations

import argparse
import hashlib
import platform
import shutil
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

NATIVE_DIR = Path(__file__).resolve().parent
GRAMMAR_DIR = NATIVE_DIR / "tree-sitter-ada"
PREBUILT_ROOT = NATIVE_DIR / "prebuilt" / "runtimes"

EXPECTED_SHA256 = {
    "parser.c": "711e60841eaa578c1df0f45d1c4c9cfaa28c78233138dfd8e6ddfb5f2fd08285",
    "tree_sitter/alloc.h": "b29c1c9fb7cc82f58c84b376df1297d6e2737a1d655fd356db0859e3c29c2fea",
    "tree_sitter/array.h": "5bdf6ed1a78e3409fd443e085ca967a64c188a5d082aaf7f819bccd53a471c94",
    "tree_sitter/parser.h": "180b893c8734778fd32f372dfbc27bd6ad1cd2221f26150b31256ff6716320d2",
}

# .NET runtime identifier -> (zig target triple, library file name)
TARGETS = {
    "win-x64": ("x86_64-windows-gnu", "tree-sitter-ada.dll"),
    "win-arm64": ("aarch64-windows-gnu", "tree-sitter-ada.dll"),
    "linux-x64": ("x86_64-linux-gnu.2.28", "libtree-sitter-ada.so"),
    "linux-arm64": ("aarch64-linux-gnu.2.28", "libtree-sitter-ada.so"),
    "osx-x64": ("x86_64-macos", "libtree-sitter-ada.dylib"),
    "osx-arm64": ("aarch64-macos", "libtree-sitter-ada.dylib"),
}


def host_rid() -> str:
    machine = platform.machine().lower()
    arch = {"amd64": "x64", "x86_64": "x64", "arm64": "arm64", "aarch64": "arm64"}.get(machine)
    os_name = {"Windows": "win", "Linux": "linux", "Darwin": "osx"}.get(platform.system())
    if arch is None or os_name is None:
        sys.exit(f"build_native: unsupported host platform {platform.system()}/{machine}")
    return f"{os_name}-{arch}"


def verify_sources() -> None:
    for relative, expected in EXPECTED_SHA256.items():
        actual = hashlib.sha256((GRAMMAR_DIR / relative).read_bytes()).hexdigest()
        if actual != expected:
            sys.exit(f"build_native: checksum mismatch for {relative}: {actual} != {expected}")


def compile_library(rid: str, output_root: Path) -> Path:
    target, library = TARGETS[rid]
    output_dir = output_root / rid / "native"
    output_dir.mkdir(parents=True, exist_ok=True)
    output = output_dir / library
    with tempfile.TemporaryDirectory(prefix="tsada-") as scratch:
        # Reproducibility: compile a copy of the sources from inside a scratch dir using only
        # relative paths, so no absolute or random path can end up in the binary (Mach-O install
        # name, PE/PDB path). zig also writes .pdb/.lib side files there; only the library is kept.
        for relative in EXPECTED_SHA256:
            (Path(scratch) / relative).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(GRAMMAR_DIR / relative, Path(scratch) / relative)
        command = [
            sys.executable, "-m", "ziglang", "cc",
            "-shared", "-fPIC", "-O2", "-std=c11", "-g0",
            "-target", target,
            "-I", ".",
            "-o", library,
            "parser.c",
        ]
        if target.endswith("-macos"):
            command[-1:-1] = [f"-Wl,-install_name,@rpath/{library}"]
        if "-windows-" in target:
            command[-1:-1] = ["-s"]  # no PDB reference / CodeView GUID
        print(f"build_native: {rid}: zig cc -target {target}", flush=True)
        subprocess.run(command, check=True, cwd=scratch)
        if "-windows-" in target:
            zero_pe_timestamps(Path(scratch) / library)
        shutil.copyfile(Path(scratch) / library, output)
    print(f"build_native: wrote {output} ({output.stat().st_size} bytes, sha256 {sha256(output)})")
    return output


def zero_pe_timestamps(path: Path) -> None:
    """Zero the link timestamps zig's PE linker writes (it has no --no-insert-timestamp / /Brepro).

    Fields: COFF header TimeDateStamp, export directory TimeDateStamp, every debug directory
    TimeDateStamp, and the optional-header CheckSum. The Windows loader does not check any of them
    for DLLs. Everything else in a zig-built PE is already deterministic.
    """
    data = bytearray(path.read_bytes())
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe:pe + 4] != b"PE\0\0":
        sys.exit(f"build_native: {path} is not a PE file")
    section_count, optional_size = struct.unpack_from("<H", data, pe + 6)[0], struct.unpack_from("<H", data, pe + 20)[0]
    optional = pe + 24
    if struct.unpack_from("<H", data, optional)[0] != 0x20B:
        sys.exit(f"build_native: {path} is not PE32+")
    sections = [struct.unpack_from("<IIII", data, optional + optional_size + 40 * i + 8) for i in range(section_count)]

    def file_offset(rva: int) -> int:
        for virtual_size, virtual_address, raw_size, raw_pointer in sections:
            if virtual_address <= rva < virtual_address + max(virtual_size, raw_size):
                return raw_pointer + rva - virtual_address
        sys.exit(f"build_native: RVA {rva:#x} not in any section of {path}")

    struct.pack_into("<I", data, pe + 8, 0)          # COFF TimeDateStamp
    struct.pack_into("<I", data, optional + 64, 0)   # CheckSum
    data_directories = optional + 112
    export_rva, export_size = struct.unpack_from("<II", data, data_directories)
    if export_size:
        struct.pack_into("<I", data, file_offset(export_rva) + 4, 0)
    debug_rva, debug_size = struct.unpack_from("<II", data, data_directories + 6 * 8)
    for entry in range(debug_size // 28):
        struct.pack_into("<I", data, file_offset(debug_rva) + 28 * entry + 4, 0)
    path.write_bytes(bytes(data))


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def check(rids: list[str]) -> None:
    """Rebuild into a temp dir and require byte-identical output to the committed prebuilt libraries."""
    mismatches = []
    with tempfile.TemporaryDirectory(prefix="tsada-check-") as fresh_root:
        for rid in rids:
            fresh = compile_library(rid, Path(fresh_root))
            committed = PREBUILT_ROOT / rid / "native" / fresh.name
            if not committed.exists():
                mismatches.append(f"{rid}: {committed} is missing")
            elif sha256(committed) != sha256(fresh):
                mismatches.append(f"{rid}: committed {sha256(committed)} != rebuilt {sha256(fresh)}")
    if mismatches:
        sys.exit("build_native: prebuilt libraries do not match the vendored sources:\n  " + "\n  ".join(mismatches))
    print(f"build_native: {len(rids)} prebuilt libraries match a fresh build")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rid", action="append", choices=sorted(TARGETS), help="target runtime id (repeatable; default: host)")
    parser.add_argument("--all", action="store_true", help="all supported runtime ids")
    parser.add_argument("--check", action="store_true", help="verify committed libraries instead of overwriting them")
    args = parser.parse_args()

    verify_sources()
    rids = sorted(TARGETS) if args.all else (args.rid or [host_rid()])
    if args.check:
        check(rids)
    else:
        for rid in rids:
            compile_library(rid, PREBUILT_ROOT)


if __name__ == "__main__":
    main()
