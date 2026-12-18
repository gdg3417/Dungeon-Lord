"""Windows storage maintenance guards shared with qualification."""
from contextlib import contextmanager
import ctypes as C
from ctypes import wintypes as W
import hashlib
import json
import msvcrt
import os
import subprocess

import qualification_windows as win

create_mutex = win.api('CreateMutexW', [W.LPVOID, W.BOOL, W.LPCWSTR], W.HANDLE)
release_mutex = win.api('ReleaseMutex', [W.HANDLE])
query_drive = win.api('QueryDosDeviceW', [W.LPCWSTR, W.LPWSTR, W.DWORD], W.DWORD)
drive_type = win.api('GetDriveTypeW', [W.LPCWSTR], W.UINT)
find_stream = win.api('FindFirstStreamW', [W.LPCWSTR, C.c_int, W.LPVOID, W.DWORD], W.HANDLE)
next_stream = win.api('FindNextStreamW', [W.HANDLE, W.LPVOID])
find_close = win.api('FindClose', [W.HANDLE])


class Stream(C.Structure):
    _fields_ = [('size', C.c_longlong), ('name', W.WCHAR * 296)]


def assert_no_named_streams(path):
    info = Stream()
    handle = find_stream(str(path), 0, C.byref(info), 0)
    if handle == W.HANDLE(-1).value:
        raise C.WinError(C.get_last_error())
    try:
        if info.name != '::$DATA' or next_stream(handle, C.byref(info)):
            raise ValueError(f'named-data-stream: {path}')
        if C.get_last_error() != 38:
            raise C.WinError(C.get_last_error())
    finally:
        find_close(handle)


def local_drive(path):
    buffer = C.create_unicode_buffer(32768)
    win.checked(query_drive(path.drive, buffer, len(buffer)))
    return drive_type(path.anchor) == 3 and buffer.value.startswith('\\Device\\HarddiskVolume')


@contextmanager
def project_lock(project):
    key = hashlib.sha256(os.path.normcase(str(project.resolve())).encode()).hexdigest()
    handle = win.checked(create_mutex(None, False, 'Global\\DL-storage-' + key))
    try:
        result = win.wait_many(1, (W.HANDLE * 1)(handle), False, 0)
        if result not in (0, 128):
            raise ValueError(f'project-busy: {project}')
        try:
            yield
        finally:
            win.checked(release_mutex(handle))
    finally:
        win.close(handle)


@contextmanager
def existing_lock(path, *, required=False, read_only=False):
    if not path.exists():
        if required:
            raise ValueError(f'missing-execution-lock: {path}')
        yield
        return
    with path.open('rb' if read_only else 'r+b') as stream:
        msvcrt.locking(stream.fileno(), msvcrt.LK_NBLCK, 1)
        try:
            yield stream
        finally:
            stream.seek(0)
            msvcrt.locking(stream.fileno(), msvcrt.LK_UNLCK, 1)


def process_snapshot():
    script = """$ErrorActionPreference='Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
Get-CimInstance Win32_Process |
Select-Object ProcessId,Name,ExecutablePath,CommandLine |
ConvertTo-Json -Compress"""
    result = subprocess.run(['powershell', '-NoProfile', '-NonInteractive', '-Command', script],
                            capture_output=True, check=True)
    rows = json.loads(result.stdout.decode('utf-8'))
    if result.stderr or not isinstance(rows, list) or not rows:
        raise ValueError('process-enumeration-uncertain')
    return rows


def assert_quiet(project, target, rows):
    # Project-scoped command/executable checks supplement the conservative
    # Unity/player guard and the reviewed application/session release.
    locations = [str(p).replace('/', '\\').casefold() for p in (project, target)]
    for row in rows:
        if row['ProcessId'] == os.getpid():
            continue
        name = row['Name'].casefold()
        command = (row['CommandLine'] or '').replace('/', '\\').casefold()
        executable = (row['ExecutablePath'] or '').casefold()
        broker = name == 'unity.exe' and (
            command.endswith('\\unity.exe" --internal-auth-broker-serve')
            or command.endswith('\\unity hub\\resources\\unity.exe" serve'))
        if broker:
            continue
        if name == 'unity.exe' or name.startswith(('dungeon lord', 'unitycrashhandler', 'unity.ilpp')):
            raise ValueError(f'active-unity-or-player: {row["ProcessId"]}')
        for location in locations:
            if executable.startswith(location + '\\') or location + '\\' in command or (
                    location + '"' in command or command.endswith(location)):
                raise ValueError(f'active-project-process: {row["ProcessId"]}')
        if name in {'git.exe', 'claude.exe', 'codex.exe', 'python.exe', 'pythonw.exe'} and not (
                command and executable):
            raise ValueError(f'process-identity-unknown: {row["ProcessId"]}')
