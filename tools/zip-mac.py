"""Zips a folder for macOS, keeping Unix permissions so executables stay runnable.

Windows zip tools mark entries as made on Windows, and macOS's Archive Utility then drops
the execute bit. This writes Unix-style entries instead.

Usage: python -I zip-mac.py <source folder> <output.zip>
"""
import os
import stat
import sys
import zipfile

MACHO_MAGICS = {b"\xca\xfe\xba\xbe", b"\xcf\xfa\xed\xfe", b"\xce\xfa\xed\xfe", b"\xfe\xed\xfa\xcf", b"\xfe\xed\xfa\xce"}


def is_executable(path: str) -> bool:
    with open(path, "rb") as f:
        return f.read(4) in MACHO_MAGICS


def main(source: str, output: str) -> None:
    source = os.path.abspath(source)
    with zipfile.ZipFile(output, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for root, dirs, files in os.walk(source):
            dirs.sort()
            rel_root = os.path.relpath(root, source)
            if rel_root != ".":
                info = zipfile.ZipInfo(rel_root.replace(os.sep, "/") + "/")
                info.create_system = 3
                info.external_attr = (stat.S_IFDIR | 0o755) << 16
                z.writestr(info, b"")
            for name in sorted(files):
                path = os.path.join(root, name)
                arc = os.path.relpath(path, source).replace(os.sep, "/")
                info = zipfile.ZipInfo.from_file(path, arc)
                info.create_system = 3
                mode = 0o755 if is_executable(path) else 0o644
                info.external_attr = (stat.S_IFREG | mode) << 16
                info.compress_type = zipfile.ZIP_DEFLATED
                with open(path, "rb") as f:
                    z.writestr(info, f.read())


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
