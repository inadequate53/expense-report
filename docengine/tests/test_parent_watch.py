import os
import subprocess
import sys
import threading

from docengine.parent_watch import is_process_alive, watch_parent


def test_current_process_is_alive() -> None:
    assert is_process_alive(os.getpid())


def test_invalid_pid_is_not_alive() -> None:
    assert not is_process_alive(0)


def test_on_exit_called_when_process_ends() -> None:
    child = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(0.3)"])
    exited = threading.Event()

    watch_parent(child.pid, exited.set, poll_interval=0.05)
    child.wait(timeout=10)

    assert exited.wait(timeout=5)
