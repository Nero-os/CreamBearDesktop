"""CreamBear cloud adapter. stdio MCP and a single restricted SSH operation per connection."""
import datetime as dt
import http.client
import json
import os
from pathlib import Path
import re
import secrets
import sys
import time

BASE = Path(__file__).resolve().parent
STATUS = BASE / "status.json"
API = BASE / "api.key"
VERSION = "0.3.0"
NAME = "get_codex_status"
STATES = ("started", "complete", "stopped", "unknown", "paused", "empty")
TOOL = {
    "name": NAME,
    "description": "查看奶油小熊桌面端关注的 Codex 会话或该项目最近一条会话的进度。只返回状态和时间。超过 3 分钟没有同步时，请明确说明数据已过期。结束不代表测试通过。",
    "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    "annotations": {"readOnlyHint": True, "openWorldHint": False}
}

def update(data):
    state = data.get("state")
    stamp = data.get("updated", 0)
    if state not in STATES or type(stamp) is not int or not 0 <= stamp <= time.time()+86400:
        raise ValueError()
    payload = dict(state=state, updated=stamp, synced=int(time.time()))
    tmp = BASE / ("status-"+secrets.token_hex(8))
    tmp.write_text(json.dumps(payload), encoding="utf-8")
    os.replace(tmp, STATUS)
    return {"ok": True, "state": state}

def status():
    if not STATUS.is_file():
        return {"state": "尚未同步", "stale": True}
    data = json.loads(STATUS.read_text(encoding="utf-8"))
    now = time.time()
    states = dict(started="近期有活动", complete="本轮结束，测试结果未知", stopped="本轮中断",
                  unknown="状态未知", paused="监工已暂停", empty="没有匹配的会话")
    state = states.get(data.get("state"), "状态未知")
    if data["state"]=="started" and now-data["updated"]>600:
        state = "十分钟没有新记录，当前状态未知"
    def utc(epoch):
        return dt.datetime.fromtimestamp(epoch,dt.timezone.utc).isoformat() if epoch else None
    return {"state": state, "last_event": utc(data["updated"]), "last_sync": utc(data["synced"]),
            "stale": now-data["synced"]>180}

def rpc(msg):
    if "id" not in msg:
        return None
    method = msg.get("method")
    params = msg.get("params") or {}
    base = {"jsonrpc":"2.0", "id":msg["id"]}
    if method == "initialize":
        protocol = params.get("protocolVersion")
        if protocol not in ("2024-11-05","2025-03-26","2025-06-18","2025-11-25"):
            protocol = "2025-06-18"
        result = {"protocolVersion":protocol, "capabilities":{"tools":{}},
                  "serverInfo":{"name":"creambear", "version":VERSION}}
    elif method == "ping":
        result = {}
    elif method == "tools/list":
        result = {"tools":[TOOL]}
    elif method == "tools/call" and params.get("name")==NAME and params.get("arguments",{}) == {}:
        result = {"content":[{"type":"text","text":json.dumps(status(),ensure_ascii=False)}]}
    else:
        return dict(base,error={"code":-32601,"message":"Unsupported tool or method"})
    return dict(base,result=result)

def api(text=None, thread=None):
    headers = {"Authorization":"Bearer "+API.read_text(encoding="ascii").strip()}
    conn = http.client.HTTPConnection("127.0.0.1",8642,timeout=155 if text else 6)
    try:
        if text is None:
            conn.request("GET","/v1/models",headers=headers)
        else:
            if not isinstance(text,str) or not 1 <= len(text) <= 12000 or not re.fullmatch("[a-f0-9]{32}",thread):
                raise ValueError()
            headers.update({"Content-Type":"application/json","X-Hermes-Session-Id":"cream-bear-"+thread})
            payload = {"model":"hermes-agent","messages":[{"role":"user","content":text}]}
            conn.request("POST","/v1/chat/completions",json.dumps(payload),headers)
        r = conn.getresponse()
        if r.status!=200:
            return {"ok":False,"code":"http_"+str(r.status)}
        body = json.loads(r.read(4194304))
        if text is None:
            return {"ok":isinstance(body.get("data"),list),"version":VERSION,"status":status()}
        reply = body["choices"][0]["message"]["content"]
        if not isinstance(reply,str) or not reply.strip():
            raise ValueError()
        return {"ok":True,"text":reply}
    finally:
        conn.close()

def dispatch(data):
    op = data["op"]
    if op=="sync":
        return update(data)
    if op=="probe":
        return api()
    if op=="chat":
        return api(data["text"],data["thread"])
    return {"ok":False,"code":"invalid"}

def main():
    os.umask(0o077)
    if sys.argv[1:] == ["mcp"]:
        for line in sys.stdin:
            try:
                reply = rpc(json.loads(line))
            except Exception:
                reply = {"jsonrpc":"2.0","id":None,"error":{"code":-32603,"message":"Status unavailable"}}
            if reply is not None:
                print(json.dumps(reply),flush=True)
    elif not sys.argv[1:] and os.getenv("SSH_ORIGINAL_COMMAND") == "creambear":
        try:
            reply = dispatch(json.loads(sys.stdin.buffer.readline(200000)))
        except OSError:
            reply = {"ok":False,"code":"offline"}
        except Exception:
            reply = {"ok":False,"code":"invalid"}
        print(json.dumps(reply))
    else:
        sys.exit(1)

if __name__ == "__main__":
    main()
