"""Package the bridge-only upgrade for existing v0.3 through v0.6 installations."""
from pathlib import Path
import hashlib, os, json, subprocess, tempfile, time

def upgrade(source):
    os.umask(0o077)
    folder=Path.home()/".hermes"/"creambear"
    path=folder/"bridge.py"
    if str(folder)!="/home/ubuntu/.hermes/creambear" or folder.resolve()!=folder or path.is_symlink() or not path.is_file():
        raise SystemExit("STOP: expected original CreamBear pairing")
    old=path.read_bytes()
    # v0.5 already has all MCP tools. Vision uses a fresh SSH process per request.
    current=old==source or hashlib.sha256(old).hexdigest()=="dbf0b69a827d7dbaf459095cbcc07d0057344d66498650c3b196ec3f2153de4c"
    if not current and hashlib.sha256(old).hexdigest() not in {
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
    try:
        replace(source)
        tools=invoke(dict(id=1,method="tools/list"),"mcp")["result"]["tools"]
        if not {"recall_creambear","suggest_creambear","get_codex_status"} <= {v["name"] for v in tools}:
            raise ValueError()
        if not invoke(dict(op="memory",action="list")).get("ok"):
            raise ValueError()
        if current:
            result=invoke(dict(op="probe"))
            if not result.get("ok") or not result.get("vision"):
                raise ValueError()
            print("CREAMBEAR_VISION_READY")
            return
        subprocess.run(service+["restart","hermes-gateway"],check=True,timeout=120)
        for _ in range(40):
            time.sleep(2)
            if invoke(dict(op="probe")).get("ok"):
                cli=subprocess.run([str(Path.home()/".local/bin/hermes"),"send","--help"],capture_output=True,timeout=20)
                print("WEIXIN_CLI", "AVAILABLE" if cli.returncode==0 and b"--to" in cli.stdout else "CHECK")
                print("CREAMBEAR_VISION_READY")
                return
        raise RuntimeError()
    except BaseException as ex:
        replace(old)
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
    content+=Path(__file__).read_text(encoding="utf8").split("\ndef pack():")[0]
    content+="\nsource=r'''"+bridge+"'''\nupgrade(source.encode('utf8'))\n"
    compile(content,"upgrade","exec")
    out=root.parent/"dist"/"Upgrade-Vision.txt"
    out.parent.mkdir(exist_ok=True)
    out.write_bytes(("python3 -I - <<'CREAMBEAR_VISION'\n"+content+"CREAMBEAR_VISION\n").encode("utf8"))
    print(out)

if __name__=="__main__":
    pack()
