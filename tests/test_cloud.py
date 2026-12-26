from pathlib import Path
import sys, unittest, tempfile, json, os, subprocess, time
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"cloud"))
import bridge, install
from unittest.mock import patch

class Pair(unittest.TestCase):
    def test_vision(self):
        import base64
        image=base64.b64encode(b'\xff\xd8\xfftest\xff\xd9').decode()
        data=dict(op="vision",image=image,thread="a"*32,text="看一下")
        with patch.object(bridge,"API") as key,patch.object(bridge.http.client,"HTTPConnection") as factory:
            key.read_text.return_value="test"
            conn=factory.return_value
            reply=conn.getresponse.return_value
            reply.status=200
            reply.read.return_value=b'{"data":[]}'
            self.assertTrue(bridge.dispatch(dict(op="probe"))["vision"])
            reply.read.return_value=b'{"choices":[{"message":{"content":"ok"}}]}'
            self.assertEqual(bridge.dispatch(data)["text"],"ok")
            args=conn.request.call_args.args
            content=json.loads(args[2])["messages"][-1]["content"]
            self.assertEqual(content[0],dict(type="text",text="看一下"))
            self.assertEqual(content[1]["image_url"]["url"],"data:image/jpeg;base64,"+image)
            self.assertEqual(args[3]["X-Hermes-Session-Id"],"cream-bear-"+"a"*32)
            for invalid in ["","https://example.org","YQ==","A"*700001]:
                with self.assertRaises(ValueError):
                    bridge.dispatch(dict(data,image=invalid))
            self.assertEqual(conn.request.call_count,2)

    def test_traffic(self):
        data=dict(op="notify",event="daily",eventId="a"*32,recipient="elsewhere",text="secret",
                  counts=dict(complete=2,stopped=1,error=0,changes=5,commands=7,failures=2,private=12))
        with patch("bridge.subprocess.run") as call:
            call.return_value.returncode=0
            for _ in range(2):
                self.assertTrue(bridge.dispatch(data)["ok"])
            call.assert_called_once()
            args,kw=call.call_args
            self.assertEqual(args[0][1:],["send","--to","weixin","--file","-"])
            self.assertNotIn(b"secret",kw["input"])
            self.assertIn("结束 2 轮",kw["input"].decode())
            call.return_value.returncode=1
            self.assertFalse(bridge.notify(dict(data,eventId="b"*32))["ok"])
            with self.assertRaises(ValueError):
                bridge.notify(dict(data,event="arbitrary"))
        bridge.update(dict(state="waiting",updated=100,counts=data["counts"]))
        self.assertNotIn("private",bridge.status()["turn_counts"])
        self.assertIn("提问",bridge.status()["state"])
        bridge.update(dict(state="paused",updated=0,counts=data["counts"]))
        self.assertEqual(bridge.status()["turn_counts"],{})

    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        bridge.BASE=Path(tmp.name)
        bridge.STATUS=bridge.BASE/"status.json"

    def test_memory(self):
        def run(action,**kw):
            return bridge.dispatch(dict(op="memory",action=action,**kw))
        key="a"*32
        row=run("create",id=key,kind="bear",text="温柔",source="persona")["items"][0]
        self.assertEqual(bridge.recall()["notes"],[["小熊人格","温柔"]])
        self.assertTrue(run("lock",id=key,rev=1,locked=True)["ok"])
        self.assertEqual(run("delete",id=key,rev=2)["code"],"locked")
        self.assertEqual(run("edit",id=key,rev=1,kind="user",text="abc")["code"],"conflict")
        run("lock",id=key,rev=2,locked=False)
        run("edit",id=key,rev=3,kind="project",text="MineAI")
        self.assertEqual(bridge.recall("mine")["notes"],[["项目记忆","MineAI"]])
        self.assertEqual(run("delete",id=key,rev=4)["items"],[])
        self.assertEqual(row["source"],"persona")
        with self.assertRaises(ValueError):
            run("create",id=key,kind="user",text="a"*401,source="chat")

    def test_suggestions(self):
        def call(name,**kw):
            return bridge.rpc(dict(id=1,method="tools/call",params=dict(name=name,arguments=kw)))["result"]
        call("suggest_creambear",kind="promise",text="明天再聊")
        self.assertFalse(bridge.recall()["notes"])
        row=bridge.memory(dict(action="list"))["items"][0]
        self.assertTrue(row["pending"])
        self.assertTrue(call("suggest_creambear",kind="promise",text="修改",action="approve")["isError"])
        bridge.memory(dict(action="approve",id=row["id"],rev=1,text="周末再聊",kind="promise"))
        self.assertIn("周末再聊",call("recall_creambear")["content"][0]["text"])
        self.assertNotIn("明天再聊",str(bridge.recall()))

    def test_env(self):
        s,k=install.patch_env("WEIXIN=keep\n# API_SERVER_KEY=ignore\n")
        self.assertTrue(s.startswith("WEIXIN=keep\n"))
        self.assertTrue(len(k)>32)
        self.assertEqual(install.patch_env(s),(s,k))
        with self.assertRaises(SystemExit):
            install.patch_env("API_SERVER_HOST=0.0.0.0\n")

    def test_mcp(self):
        for old in ["model: test\n","mcp_servers: {}\n","mcp_servers:\n  github:\n    command: test\n"]:
            new=install.patch_yaml(old)
            self.assertIn("  creambear:",new)
            self.assertEqual(install.patch_yaml(new),new)
            if 'github' in old: self.assertIn("  github:",new)
        exe=[sys.executable,"-I",bridge.__file__,"mcp"]
        lines=[dict(id=1,method="initialize"),dict(method="notifications/initialized"),dict(id=2,method="tools/list"),
            dict(id=3,method="tools/call",params=dict(name=bridge.NAME, arguments={}))]
        process=subprocess.run(exe,input="".join(json.dumps(l)+"\n" for l in lines),text=True,capture_output=True,check=True)
        self.assertEqual([json.loads(l)["id"] for l in process.stdout.splitlines()],[1,2,3])
        self.assertIn("error",bridge.rpc(dict(id=1,method="tools/call",params=dict(name='shell'))))

    def test_sync(self):
        with tempfile.TemporaryDirectory() as tmp:
            bridge.BASE=Path(tmp)
            bridge.STATUS=bridge.BASE/"status.json"
            self.assertTrue(bridge.status()["stale"])
            bridge.dispatch(dict(op='sync',state="complete",title="do not share",updated=1234))
            self.assertNotIn("title",bridge.STATUS.read_text())
            self.assertFalse(bridge.status()["stale"])
            self.assertFalse(bridge.dispatch(dict(op='shell'))["ok"])
            with self.assertRaises(ValueError): bridge.update({"state":"private text"})
            self.assertTrue("结束" in bridge.status()['state'])
if __name__=="__main__":unittest.main()
