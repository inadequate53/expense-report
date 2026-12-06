"""Завершение DocEngine, когда родительский процесс (приложение на C#) исчез."""

from __future__ import annotations

import os
import sys
import threading
import time
from collections.abc import Callable

_SYNCHRONIZE = 0x00100000
_INFINITE = 0xFFFFFFFF


def is_process_alive(pid: int) -> bool:
    """Проверяет, существует ли процесс с указанным PID."""
    if pid <= 0:
        return False
    if sys.platform == "win32":
        return _windows_is_alive(pid)
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    return True


def watch_parent(
    pid: int,
    on_exit: Callable[[], None],
    poll_interval: float = 1.0,
) -> threading.Thread:
    """Запускает фоновый поток, который вызовет on_exit после завершения процесса pid."""

    def run() -> None:
        if sys.platform == "win32":
            _windows_wait(pid)
        else:
            while is_process_alive(pid):
                time.sleep(poll_interval)
        on_exit()

    thread = threading.Thread(target=run, name="parent-watch", daemon=True)
    thread.start()
    return thread


def _windows_kernel32():  # type: ignore[no-untyped-def]
    import ctypes
    from ctypes import wintypes

    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)  # type: ignore[attr-defined]
    kernel32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
    kernel32.OpenProcess.restype = wintypes.HANDLE
    kernel32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    kernel32.WaitForSingleObject.restype = wintypes.DWORD
    kernel32.CloseHandle.argtypes = [wintypes.HANDLE]
    kernel32.CloseHandle.restype = wintypes.BOOL
    return kernel32


def _windows_is_alive(pid: int) -> bool:
    kernel32 = _windows_kernel32()
    handle = kernel32.OpenProcess(_SYNCHRONIZE, False, pid)
    if not handle:
        return False
    try:
        return kernel32.WaitForSingleObject(handle, 0) != 0  # 0 = WAIT_OBJECT_0: процесс завершён
    finally:
        kernel32.CloseHandle(handle)


def _windows_wait(pid: int) -> None:
    kernel32 = _windows_kernel32()
    handle = kernel32.OpenProcess(_SYNCHRONIZE, False, pid)
    if not handle:
        return  # Процесса уже нет.
    try:
        kernel32.WaitForSingleObject(handle, _INFINITE)
    finally:
        kernel32.CloseHandle(handle)
