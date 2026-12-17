"""Read-only development storage accounting and preflight capacity warnings."""
import json
import os
from pathlib import Path
import shutil
import stat
import sys

GIB = 1024 ** 3
FREE_TARGET = 150
FREE_WARNING = 120
FREE_CRITICAL = 80
STEADY_TARGET = 75
FOOTPRINT_CEILING = 100


def capacity(path):
    usage = shutil.disk_usage(path)
    free = usage.free / GIB
    level = ('critical' if free < FREE_CRITICAL else 'warning' if free < FREE_WARNING
             else 'below-target' if free < FREE_TARGET else 'within-target')
    return dict(drive=Path(path).anchor, total_bytes=usage.total, free_bytes=usage.free,
                free_target_gib=FREE_TARGET, capacity=level)


def warn(path):
    try:
        result = capacity(path)
        if result['capacity'] != 'within-target':
            print(f"Storage preflight {result['capacity']}: {result['drive']} has "
                  f"{result['free_bytes'] / GIB:.1f} GiB free (target {FREE_TARGET} GiB).",
                  file=sys.stderr)
    except OSError as error:
        print(f'Storage preflight measurement unavailable: {error}', file=sys.stderr)


def redirected(info):
    return (stat.S_ISLNK(info.st_mode)
            or bool(getattr(info, 'st_file_attributes', 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT))


def scan(root):
    """Logical bytes only. Report inaccessible or redirected paths as omissions."""
    omissions = []
    logical = 0

    def failed(error):
        omissions.append(str(error))

    for folder, dirs, files in os.walk(root, onerror=failed):
        for name in list(dirs) + files:
            path = Path(folder) / name
            try:
                info = path.lstat()
                if redirected(info):
                    omissions.append(str(path))
                    if name in dirs:
                        dirs.remove(name)
                elif stat.S_ISREG(info.st_mode):
                    logical += info.st_size
                elif not stat.S_ISDIR(info.st_mode):
                    omissions.append(str(path))
            except OSError as error:
                failed(error)
                if name in dirs:
                    dirs.remove(name)
    return dict(path=str(root), logical_bytes=logical, omissions=omissions)


def inventory(roots):
    reports = [scan(root) if root.is_dir() else
               dict(path=str(root), logical_bytes=root.stat().st_size, omissions=[])
               for root in roots]
    total = sum(row['logical_bytes'] for row in reports)
    drives = sorted({Path(row['path']).anchor for row in reports})
    return dict(roots=reports, logical_bytes=total, steady_target_gib=STEADY_TARGET,
                ceiling_gib=FOOTPRINT_CEILING, exceeds_steady_target=total > STEADY_TARGET * GIB,
                exceeds_ceiling=total > FOOTPRINT_CEILING * GIB,
                complete=not any(row['omissions'] for row in reports),
                drives=[capacity(drive) for drive in drives])


if __name__ == '__main__':
    if len(sys.argv) == 2:
        print(json.dumps(capacity(Path(sys.argv[1]).resolve()), indent=2))
