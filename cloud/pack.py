"""Build a readable paste-once installer. Only the desktop public key is included."""
import sys
import re
from pathlib import Path

base = Path(__file__).parent
pub = sys.argv[1].strip()
assert re.fullmatch(r"ssh-ed25519 [A-Za-z0-9+/=]{68} creambear-desktop",pub)
bridge = (base/"bridge.py").read_text(encoding="utf8")
install = (base/"timer.py").read_text(encoding="utf8")+"\n"+(base/"install.py").read_text(encoding="utf8")
compile(bridge,"bridge.py","exec")
assert "'''" not in bridge
notice = (base.parent/"LICENSE").read_text(encoding="utf8")
content = "".join("# "+line+"\n" for line in notice.splitlines())
content += install + "\nsource = r'''"+bridge+"'''\ninstall("+repr(pub)+",source)\n"
compile(content,"payload","exec")
out = base.parent/"dist"/"Pair-Hermes.txt"
out.parent.mkdir(exist_ok=True)
out.write_bytes(("python3 -I - <<'CREAMBEAR_SETUP'\n"+content+"CREAMBEAR_SETUP\n").encode("utf-8"))
print(out)
