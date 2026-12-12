global using System.IO;
global using System.Text.Json;
using System.Net.Http;
using CreamBear;

void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
    Console.WriteLine("PASS " + label);
}
var root = Directory.CreateTempSubdirectory("CreamBearTests-");
try {
    var folder = root.CreateSubdirectory("sessions");
    const string id = "c1dbedc5-0000-4837-af39-0123456789ab";
    var path = Path.Combine(folder.FullName, $"rollout-2026-12-12-{id}.jsonl");
    var watch = new CodexWatch(root.FullName);
    var project = @"E:\MineAI";
    string Event(string name) => JsonSerializer.Serialize(new { timestamp = DateTimeOffset.UtcNow, type="event_msg",payload=new { type=name } }) + "\n";
    File.WriteAllText(path, JsonSerializer.Serialize(new { type="session_meta",payload=new {cwd=project}}) + "\n"+Event("task_started"));
    File.WriteAllText(Path.Combine(root.FullName,"session_index.jsonl"),JsonSerializer.Serialize(new { id,thread_name="My test" }));
    Check(watch.Read("E:\\Other").Count==0,"project isolation");
    var task = watch.Read(project).Single();
    Check(task.Title=="My test" && task.State=="started","indexed local task");
    File.AppendAllText(path,JsonSerializer.Serialize(new { type="response_item",payload=new string('x',1200000) })+"\n");
    Check(new CodexWatch(root.FullName).Read(project).Single().State=="started","large intervening row");
    File.AppendAllText(path,Event("task_complete")+"{\"type\":");
    Check(watch.Read(project).Single().State=="complete","partial tail ignored");
    File.AppendAllText(path,"\n"+Event("turn_aborted"));
    Check(watch.Read(project).Single().State=="stopped","interrupt transition");
    var config = Connection.Validate("http://127.0.0.1:18789/v1/","main","test-only-example");
    try { Connection.Validate("http://example.com","main","fake");throw new Exception("unsafe HTTP accepted"); }
    catch (InvalidDataException){ Check(true,"insecure non-loopback HTTP blocked"); }
    var file = Path.Combine(root.FullName,"test.dat");
    new Profile { Cloud=config, Journal="private diary" }.Save(file);
    Check(!File.ReadAllText(file).Contains(config.Token) && Profile.Load(file).Cloud==config,"DPAPI round trip");
    var gateway = new Gateway(new HttpClient(new FakeServer()));
    await gateway.Request(config,"",null,default);
    Check(await gateway.Request(config,"session","测试",default)=="OK","model probe and chat request");
    if (args.Contains("--local")){
        var local = new CodexWatch(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"));
        var rows = local.Read(project);
        Check(rows.Count > 0,"local MineAI metadata read");
        Console.WriteLine("Count: "+rows.Count+", latest state: "+rows.First().State);
    }
} finally {root.Delete(true);}

class FakeServer : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
        if(req.Headers.Authorization?.ToString()!="Bearer test-only-example")throw new Exception("auth");
        if(req.Method==HttpMethod.Get && req.RequestUri?.AbsolutePath=="/v1/models")
            return new() {Content=new StringContent("""{"data":[]}""")};
        if(req.RequestUri?.AbsolutePath!="/v1/chat/completions")throw new Exception("url");
        using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
        var data=json.RootElement;
        if(data.GetProperty("model").GetString()!="openclaw/main" || data.GetProperty("user").GetString()!="cream-bear-session"
            || data.GetProperty("messages")[0].GetProperty("content").GetString()!="测试") throw new Exception("payload");
        return new() {Content=new StringContent("""{"choices":[{"message":{"content":"OK"}}]}""")};
    }
}
