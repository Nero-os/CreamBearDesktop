"""Upgrade the paired bridge and install the per-user cloud activity timer."""
from pathlib import Path
import hashlib, os, json, subprocess, tempfile, time

def upgrade(source):
    os.umask(0o077)
    folder=Path.home()/".hermes"/"creambear"
    path=folder/"bridge.py"
    if str(folder)!="/home/ubuntu/.hermes/creambear" or folder.resolve()!=folder or path.is_symlink() or not path.is_file():
        raise SystemExit("STOP: expected original CreamBear pairing")
    if folder.stat().st_uid!=os.getuid() or os.getuid()==0:
        raise SystemExit("STOP: run as ubuntu")
    os.environ["XDG_RUNTIME_DIR"]="/run/user/"+str(os.getuid())
    os.environ["DBUS_SESSION_BUS_ADDRESS"]="unix:path="+os.environ["XDG_RUNTIME_DIR"]+"/bus"
    old=path.read_bytes()
    current=old==source
    if not current and hashlib.sha256(old).hexdigest() not in {
        "dbf0b69a827d7dbaf459095cbcc07d0057344d66498650c3b196ec3f2153de4c",
        "364efe5e3bf715fc42a1e6037d87a861f929dbff4d3e834d34d78116f66e36e8",
        "24083132149243b728ab57fa8847f2e28aaaff595254f06f209b24b57d04f81d",
        "567dea7eb6dd689e4c1b21542efc1c9d57160bc5f0ac25fd11c1c306cae814a5"}:
        raise SystemExit("STOP: unrecognized bridge, nothing changed")
    service=["systemctl","--user"]
    if subprocess.call(service+["is-active","--quiet","hermes-gateway"]):
        raise SystemExit("STOP: gateway inactive")
    def replace(data):
        fd,tmp=tempfile.mkstemp(dir=folder)
        with os.fdopen(fd,"wb") as f:
            f.write(data)
        os.replace(tmp,path)
    def invoke(data,*args):
        p=subprocess.run(["/usr/bin/python3","-I",str(path),*args],capture_output=True,timeout=12,
            input=json.dumps(data).encode()+b"\n",env=dict(os.environ,SSH_ORIGINAL_COMMAND="creambear"),check=True)
        return json.loads(p.stdout)
    backup=Path(tempfile.mkdtemp(dir=folder,prefix="backup-"))/"bridge.py"
    backup.write_bytes(old)
    print("Backup:",backup,flush=True)
    restore=None
    try:
        replace(source)
        tools=invoke(dict(id=1,method="tools/list"),"mcp")["result"]["tools"]
        if not {"recall_creambear","suggest_creambear","get_codex_status","get_creambear_life"} <= {v["name"] for v in tools}:
            raise ValueError()
        if not invoke(dict(op="memory",action="list")).get("ok"):
            raise ValueError()
        if not current:
            subprocess.run(service+["restart","hermes-gateway"],check=True,timeout=120)
        for _ in range(40):
            time.sleep(2)
            result=invoke(dict(op="probe"))
            if result.get("ok") and result.get("vision") and result.get("life"):
                restore=start_clock(backup.parent)
                if not invoke(dict(op="life",action="list")).get("healthy"):
                    raise RuntimeError("Clock failed")
                print("CREAMBEAR_LIFE_READY")
                return
        raise RuntimeError()
    except BaseException as ex:
        replace(old)
        if restore:
            restore()
        print("ROLLED_BACK",type(ex).__name__)
        if not current:
            subprocess.run(service+["restart","hermes-gateway"],timeout=120)
        raise SystemExit(1)

def pack():
    root=Path(__file__).resolve().parent
    bridge=(root/"bridge.py").read_text(encoding="utf8")
    compile(bridge,"bridge.py","exec")
    assert "'''" not in bridge
    notice=(root.parent/"LICENSE").read_text(encoding="utf8")
    content="".join("# "+line+"\n" for line in notice.splitlines())
    content+=(root/"timer.py").read_text(encoding="utf8")+"\n"
    content+=Path(__file__).read_text(encoding="utf8").split("\ndef pack():")[0]
    content+="\nsource=r'''"+bridge+"'''\nupgrade(source.encode('utf8'))\n"
    compile(content,"upgrade","exec")
    out=root.parent/"dist"/"Upgrade-Life.txt"
    out.parent.mkdir(exist_ok=True)
    out.write_bytes(("python3 -I - <<'CREAMBEAR_LIFE'\n"+content+"CREAMBEAR_LIFE\n").encode("utf8"))
    print(out)

if __name__=="__main__":
    pack()
