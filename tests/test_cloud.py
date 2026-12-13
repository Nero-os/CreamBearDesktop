from pathlib import Path
import sys, unittest, tempfile, json, os, subprocess, time
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"cloud"))
import bridge, install

class Pair(unittest.TestCase):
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
