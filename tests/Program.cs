global using System.IO;
global using System.Text.Json;
using System.Net.Http;
using CreamBear;
using System.Diagnostics;

if (args.Contains("--stdio-test"))
{
    var input = Console.ReadLine();
    Console.WriteLine(input == "hello" ? "reply" : "unexpected");
    return;
}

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
    var target = new SshTarget("example.com","ubuntu",22,8642,"");
    var hm = Connection.Validate("", "", "test-only-example","hermes",target);
    var arguments = target.StartInfo().ArgumentList;
    Check(arguments.Contains("127.0.0.1:8642") && arguments.Contains("StrictHostKeyChecking=yes") &&
       arguments.Contains("-W") && !arguments.Contains(hm.Token) && !arguments.Contains("-L"),"private SSH stream");
    try { (target with {Host="-oProxyCommand=invalid"}).Validate(); throw new Exception("invalid host"); }
    catch (InvalidDataException) {Check(true,"unsafe SSH host rejected");}
    var mock = new Gateway(new HttpClient(new HermesServer()));
    var direct=hm with {Ssh=null};
    Check((await mock.Request(direct with {Token=""},"",null,default)).Contains("要求身份验证"),"unauthenticated service check");
    await mock.Request(direct,"",null,default);
    Check(await mock.Request(direct,"session","你好",default)=="hello","Hermes session and payload");
    var old=JsonSerializer.Deserialize<Connection>("""{"Url":"https://example.com","Agent":"default","Token":"fake"}""");
    Check(old?.Provider=="openclaw" && old.Ssh==null,"v0.1 profile compatibility");
    var start = new ProcessStartInfo(Environment.ProcessPath!, "--stdio-test"){
        RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false,CreateNoWindow=true
    };
    using (var stream = new SshStream(Process.Start(start)!))
    {
        await stream.WriteAsync("hello\n"u8.ToArray());
        await stream.FlushAsync();
        string? reply=await new StreamReader(stream).ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(6));
        Check(reply=="reply","duplex child stream");
    }
    if (args.Contains("--local")){
        var local = new CodexWatch(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"));
        var rows = local.Read(project);
        Check(rows.Count > 0,"local MineAI metadata read");
        Console.WriteLine("Count: "+rows.Count+", latest state: "+rows.First().State);
    }
} finally {root.Delete(true);}

class HermesServer : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
        if(req.Headers.Authorization is null) return new(System.Net.HttpStatusCode.Unauthorized);
        if(req.Headers.Authorization.ToString()!="Bearer test-only-example")throw new Exception("Hermes auth");
        if(req.Method==HttpMethod.Get && req.RequestUri?.AbsolutePath=="/v1/models")
            return new() {Content=new StringContent("""{"data":[{"id":"hermes-agent"}]}""")};
        if(req.RequestUri?.AbsolutePath!="/v1/chat/completions" ||
            req.Headers.GetValues("X-Hermes-Session-Id").Single()!="cream-bear-session")throw new Exception("Hermes session");
        using var json=JsonDocument.Parse(await req.Content!.ReadAsStringAsync(ct));
        var data=json.RootElement;
        if(data.GetProperty("model").GetString()!="hermes-agent" || data.TryGetProperty("user",out _) ||
            data.GetProperty("messages")[0].GetProperty("content").GetString()!="你好")throw new Exception("Hermes payload");
        return new() {Content=new StringContent("""{"choices":[{"message":{"content":"hello"}}]}""")};
    }
}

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
