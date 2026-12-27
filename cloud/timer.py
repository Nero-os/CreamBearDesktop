"""Included by both setup scripts. Only the paired Linux user's timer is managed."""
import os
from pathlib import Path
import subprocess

UNITS={
    "creambear-life.service":"""[Unit]
Description=CreamBear daily activities

[Service]
Type=oneshot
ExecStart=/usr/bin/python3 -I /home/ubuntu/.hermes/creambear/bridge.py tick
UMask=0077
TimeoutStartSec=60
NoNewPrivileges=true
""",
    "creambear-life.timer":"""[Unit]
Description=CreamBear daily activity clock

[Timer]
OnCalendar=*-*-* *:00/5:00
AccuracySec=10s
Persistent=true
Unit=creambear-life.service

[Install]
WantedBy=timers.target
"""
}

def start_clock(backup):
    folder=Path.home()/".config/systemd/user"
    if folder.resolve()!=folder:
        raise RuntimeError("Check user unit directory")
    folder.mkdir(parents=True,exist_ok=True)
    created=[]
    service=["systemctl","--user"]
    timer="creambear-life.timer"
    for name,code in UNITS.items():
        path=folder/name
        if path.is_symlink() or (path.exists() and path.read_text()!=code):
            raise RuntimeError("Existing custom unit")
        if path.exists():
            (backup/name).write_bytes(path.read_bytes())
    def active(op):
        return subprocess.call(service+[op,"--quiet",timer],timeout=15)==0
    enabled=active("is-enabled")
    running=active("is-active")
    def run(*args):
        subprocess.run(service+list(args),check=True,timeout=65)
    def restore():
        if not running:
            subprocess.run(service+["stop",timer],timeout=30)
        if not enabled:
            subprocess.run(service+["disable",timer],timeout=30)
        for path in created:
            if path.read_text()==UNITS[path.name]:
                path.unlink()
        run("daemon-reload")
    try:
        for name,code in UNITS.items():
            path=folder/name
            if not path.exists():
                with path.open("x") as out:
                    out.write(code)
                created.append(path)
        run("daemon-reload")
        run("enable","--now",timer)
        run("start","creambear-life.service")
        if not active("is-active") or not active("is-enabled"):
            raise RuntimeError("Timer unavailable")
    except BaseException:
        restore()
        raise
    return restore
