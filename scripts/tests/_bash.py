"""Locate a bash that actually runs (shared by the tests that execute shell scripts).

Windows ships a WSL stub ``bash.exe`` in System32 that fails when WSL is not installed, and
``shutil.which("bash")`` finds it first. Git for Windows' bash is preferred on Windows; every
candidate must answer ``bash -c 'echo ok'`` before it is used, so a broken stub never counts as
"bash is installed".
"""
import os
import shutil
import subprocess
from pathlib import Path


def working_bash():
    """Path of a bash that runs, or None when no working bash is available.

    On Windows Git for Windows' real ``usr\\bin\\bash.exe`` is preferred over the ``bin\\bash.exe``
    launcher, which prepends ``/ucrt64/bin:/usr/bin`` to PATH and would shadow tools a test puts
    first (for example a fake ``curl``).
    """
    candidates = []
    if os.name == "nt":
        for variable in ("ProgramFiles", "ProgramFiles(x86)", "ProgramW6432"):
            root = os.environ.get(variable)
            if root:
                for relative in ("Git/usr/bin/bash.exe", "Git/bin/bash.exe"):
                    candidates.append(str(Path(root) / relative))
        local = os.environ.get("LOCALAPPDATA")
        if local:
            for relative in ("Programs/Git/usr/bin/bash.exe", "Programs/Git/bin/bash.exe"):
                candidates.append(str(Path(local) / relative))
    found = shutil.which("bash")
    if found:
        candidates.append(found)
    for candidate in candidates:
        if not Path(candidate).is_file():
            continue
        try:
            probe = subprocess.run([candidate, "-c", "echo ok"], capture_output=True, text=True, timeout=60)
        except (OSError, subprocess.TimeoutExpired):
            continue
        if probe.returncode == 0 and probe.stdout.strip() == "ok":
            return candidate
    return None
