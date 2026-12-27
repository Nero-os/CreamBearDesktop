"""Run from the logged-in Hermes account. The local packer supplies the bridge and public key."""
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import tempfile
import time

HOME = Path.home()
H = HOME / ".hermes"
D = H / "creambear"
CONFIG = H / "config.yaml"
ENV = H / ".env"
AUTH = HOME / ".ssh" / "authorized_keys"
SERVICE = ["systemctl","--user"]
TAG = "creambear-desktop"
ENTRY = '  creambear:\n    command: /usr/bin/python3\n    args: ["-I", "/home/ubuntu/.hermes/creambear/bridge.py", "mcp"]\n'

def patch_yaml(s):
    if re.search(r'(?m)^\s*creambear\s*:',s):
        if ENTRY in s:
            return s
        raise SystemExit("STOP: existing creambear MCP entry")
    rows = list(re.finditer(r"(?m)^mcp_servers:([^\n]*)$",s))
    if not rows:
        if re.search(r'''(?m)^\s*["']?mcp_servers''', s) or s.strip().startswith("{"):
            raise SystemExit("STOP: check MCP config format")
        if s.strip() == "{}":
            return "mcp_servers:\n"+ENTRY
        return s.rstrip()+"\n\nmcp_servers:\n"+ENTRY
    r = rows[0]
    current = r.group(1).split("#",1)[0].strip()
    if len(rows)>1 or current not in ("","{}","null","~"):
        raise SystemExit("STOP: nonstandard mcp_servers")
    if not current:
        first = next((x for x in s[r.end():].splitlines() if x.strip() and not x.lstrip().startswith("#")),"")
        if first.startswith(" ") and not re.match(r"^  \S",first):
            raise SystemExit("STOP: check YAML indentation")
    return s[:r.start()]+"mcp_servers:\n"+ENTRY+s[r.end():]

def patch_env(s):
    vals = {"API_SERVER_ENABLED":"true","API_SERVER_HOST":"127.0.0.1","API_SERVER_PORT":"8642"}
    for name,value in vals.items():
        found = re.findall(r"(?m)^\s*(?:export\s+)?"+name+r"\s*=(.*)$",s)
        if found and (len(found)>1 or found[0].strip().strip("'\"").lower()!=value):
            raise SystemExit("STOP: existing "+name+" needs review")
        if not found:
            s += "\n"+name+"="+value
    keys = re.findall(r"(?m)^\s*(?:export\s+)?API_SERVER_KEY\s*=(.*)$",s)
    if keys:
        key = keys[0].strip().strip("'\"")
        if len(keys)!=1 or not re.fullmatch(r"[A-Za-z0-9_.-]{24,256}",key):
            raise SystemExit("STOP: existing API key format needs review")
    else:
        key = secrets.token_urlsafe(40)
        s += "\nAPI_SERVER_KEY="+key
    return s.rstrip()+"\n",key

def replace(path,data):
    fd,tmp=tempfile.mkstemp(dir=path.parent)
    with os.fdopen(fd,"wb") as out:
        out.write(data)
    os.replace(tmp,path)

def install(public,source):
    os.umask(0o077)
    if str(HOME)!="/home/ubuntu" or not ENV.is_file() or not CONFIG.is_file():
        raise SystemExit("STOP: expected ubuntu Hermes profile")
    if subprocess.call(SERVICE+["is-active","--quiet","hermes-gateway"]):
        raise SystemExit("STOP: Hermes user service is inactive")
    if any(p.is_symlink() for p in [D,CONFIG,ENV,HOME/".ssh",AUTH,D/"bridge.py",D/"api.key"]):
        raise SystemExit("STOP: symbolic link requires review")
    if not re.fullmatch(r"ssh-ed25519 [A-Za-z0-9+/=]{68} creambear-desktop",public):
        raise SystemExit("STOP: invalid public key")
    cfg=patch_yaml(CONFIG.read_text())
    env,key=patch_env(ENV.read_text())
    old=AUTH.read_text() if AUTH.exists() else ""
    auth='restrict,command="/usr/bin/python3 -I /home/ubuntu/.hermes/creambear/bridge.py" '+public
    if auth not in old.splitlines() and (TAG in old or public.split()[1] in old):
        raise SystemExit("STOP: existing desktop authorization requires review")
    if auth not in old.splitlines():
        old=old.rstrip()+"\n"+auth+"\n"
    D.mkdir(exist_ok=True,mode=0o700)
    AUTH.parent.mkdir(exist_ok=True,mode=0o700)
    backup=Path(tempfile.mkdtemp(prefix="backup-",dir=D))
    files={D/"bridge.py":source, D/"api.key":key,CONFIG:cfg, ENV:env, AUTH:old}
    before={p:p.read_bytes() if p.exists() else None for p in files}
    for p,data in before.items():
        if data is not None:
            (backup/p.name).write_bytes(data)
    print("Backup:",backup,flush=True)
    restore=None
    try:
        for p,content in files.items():
            replace(p,content.encode())
        tool=subprocess.run(["/usr/bin/python3","-I",str(D/"bridge.py"),"mcp"],
            input='{"id":1,"method":"tools/list"}\n',capture_output=True,text=True,timeout=10)
        if "get_creambear_life" not in tool.stdout:
            raise RuntimeError("MCP check failed")
        subprocess.run(SERVICE+["restart","hermes-gateway"],check=True,timeout=120)
        for _ in range(30):
            time.sleep(2)
            check=subprocess.run(["/usr/bin/python3","-I",str(D/"bridge.py")],
                input='{"op":"probe"}\n',env=dict(os.environ,SSH_ORIGINAL_COMMAND="creambear"),
                capture_output=True,text=True,timeout=10)
            if check.returncode==0 and json.loads(check.stdout).get("ok"):
                restore=start_clock(backup)
                print("CREAMBEAR_READY")
                return
        raise RuntimeError("Hermes API not ready")
    except BaseException as exc:
        if restore:
            restore()
        for p,data in before.items():
            if data is not None:
                replace(p,data)
            elif p.exists():
                p.unlink()
        print("ROLLED_BACK",type(exc).__name__)
        subprocess.run(SERVICE+["restart","hermes-gateway"],timeout=120)
        raise SystemExit(1)
