global using System.IO;
global using System.Text;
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
    CompanionTests.Run(Check,root.FullName);
    GrowthTests.Run(Check,root.FullName);
    MindTests.Run(Check,root.FullName);
    LoginShortcutTests.Run(Check,root.FullName);
    WardrobeTests.Run(Check,root.FullName);
    LivePackageTests.Run(Check,root.FullName);
    await ExplorationTests.Run(Check,root.FullName);
    if(args.Contains("--public-reading"))
    {
        var sources=await PublicReading.Search("关键帧",CancellationToken.None);
        foreach(var item in sources)Console.WriteLine(new Uri(item.Url).Host+" "+item.Title);
        Check(sources.Any() && sources.All(s=>PublicReading.Safe(s.Url)),"live public reading");
    }
    var route=PetRoute.Plan(-260,-1920,-245,1,10)!;
    Check(route.Direction==-1 && route.Step(0)==0 && route.LeftAt(route.Step(10))==-380 &&
        PetRoute.Plan(10,0,19,1,10)==null,"pet turns at screen edges and stays on narrow screens");
    Check(Enumerable.Range(0,300).All(i=>route.Step(i*.02)<=route.Step((i+1)*.02) &&
        route.LeftAt(route.Step(i*.02))>=-1920),"walking position is monotonic and bounded");
    var create=new MemoryChange("create",Kind:"bear",Text:"  轻松温柔  ",Source:"persona").Validate(false);
    var notes=create.Apply([]);
    var key=notes.Single().Id;
    var noteFile=Path.Combine(root.FullName,"memory-test.dat");
    new Profile{Memories=notes}.Save(noteFile);
    Check(Profile.Load(noteFile).Memories.Single().Text=="轻松温柔","encrypted memory round trip");
    var locked=new MemoryChange("lock",key,1,Locked:true).Validate(false).Apply(notes);
    foreach(var command in new[]{ new MemoryChange("delete",key,2),new MemoryChange("edit",key,2,"story","变更"),
        new MemoryChange("lock",key,1),new MemoryChange("approve",key,2,"user","abc"),
        new MemoryChange("create",Kind:"user",Text:new string('x',401)) })
    {
        try {command.Validate(false).Apply(locked); throw new Exception("unexpected note change");}
        catch(InvalidDataException){}
    }
    Check(locked.Single().Locked && !notes.Single().Locked, "lock, stale revision and invalid note rejected");
    var unlocked=new MemoryChange("lock",key,2,Locked:false).Validate(false).Apply(locked);
    var changed=new MemoryChange("edit",key,3,"story","共同经历").Validate(false).Apply(unlocked);
    Check(changed.Single().Source=="persona" && changed.Single().Kind=="story" &&
        new MemoryChange("delete",key,4).Validate(false).Apply(changed).Count==0,"source, edit and forget");
    var wire=JsonSerializer.Deserialize<MemoryChange>("""{"action":"create","kind":"promise","text":"明天","source":"chat"}""", JsonSerializerOptions.Web);
    Check(wire!.Validate(true).Id.Length==32,"new shared note via WebView");
    if(args.Contains("--paired-memory"))
    {
        var paired=new Pairing(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CreamBearDesktop"));
        var list=await paired.Memories(new MemoryChange("list"),CancellationToken.None);
        Check(list.All(r=>r.Id.Length==32 && r.Rev>0),"paired memory list");
    }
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
    var snapshot=JsonSerializer.Serialize(Pairing.Snapshot(task,true));
    Check(!snapshot.Contains(task.Title) && !snapshot.Contains("MineAI") && !snapshot.Contains(id) &&
        !snapshot.Contains("Project") && snapshot.Contains("started"),"status sync omits title, path, and ID");
    Check(JsonSerializer.Serialize(Pairing.Snapshot(task,false)).Contains("\"updated\":0"), "paused status omits timestamp");
    File.AppendAllText(path,JsonSerializer.Serialize(new { type="response_item",payload=new string('x',1200000) })+"\n");
    Check(new CodexWatch(root.FullName).Read(project).Single().State=="started","large intervening row");
    File.AppendAllText(path,Event("task_complete")+"{\"type\":");
    Check(watch.Read(project).Single().State=="complete","partial tail ignored");
    File.AppendAllText(path,"\n"+Event("turn_aborted"));
    Check(watch.Read(project).Single().State=="stopped","interrupt transition");
    var baseline=DateTimeOffset.Now;
    void Append(object payload,string type="event_msg",int offset=0){
        File.AppendAllText(path,JsonSerializer.Serialize(new { timestamp=baseline.AddSeconds(offset),type,payload })+"\n");
    }
    Append(new {type="task_started",turn_id="t3"});
    Append(new {type="item_completed",item=new {type="CommandExecution",status="failed",exit_code=1,aggregated_output="private-output"}});
    Append(new {type="item_completed",item=new {type="FileChange",status="completed",changes=new {a=1,b=1}}});
    Append(new {type="function_call",name="request_user_input_async"},"response_item");
    var first=watch.Read(project,baseline).Single();
    var waiting=watch.Read(project,baseline.AddSeconds(31)).Single();
    Check(first.State=="started" && waiting.State=="waiting" &&
        WatchReport.Alerts(waiting,first,baseline).Single()=="waiting" &&
        !WatchReport.Alerts(waiting,waiting,baseline).Any() &&
        !WatchReport.Alerts(waiting,null,null).Any(),"pending question, no startup or duplicate alerts");
    Append(new {type="message",role="user",content=new[]{new {text="<send_user_message_question_reply>private-answer"}}},"response_item",32);
    var back=watch.Read(project,baseline.AddSeconds(33)).Single();
    Check(back.State=="started" && watch.Read(project,baseline.AddMinutes(11)).Single().State=="quiet","question resolved and inactivity threshold");
    var longRow=JsonSerializer.Serialize(new {timestamp=baseline.AddSeconds(40),type="event_msg",payload=new {
        type="item_completed",item=new {type="CommandExecution",aggregated_output=new string('x',30000),status="completed",exit_code=0}}});
    File.AppendAllText(path,longRow[..25000]);
    Check(watch.Read(project).Single().Rounds.Last().Commands==1,"partial tool record not counted");
    File.AppendAllText(path,longRow[25000..]+"\n");
    Append(new {type="task_complete",turn_id="t3",last_agent_message="成果摘要"},offset:45);
    Append(new {type="task_started",turn_id="t4"},offset:46);
    Append(new {type="task_complete",turn_id="t4",error=new {message="private-failure"}},offset:48);
    var outcome=watch.Read(project).Single();
    var round=outcome.Rounds.Single(r=>r.TurnId=="t3");
    Check(outcome.State=="error" && round.Commands==2 && round.Failures==1 && round.Changes==2 &&
        round.Summary=="成果摘要" && round.State=="complete","round history, tool counters, fatal vs recoverable errors");
    Check(WatchReport.Alerts(outcome,back,baseline).SequenceEqual(new[]{"complete","error"}),"two transitions between polls");
    Check(!JsonSerializer.Serialize(outcome).Contains("private-"),"no tool output, user message or raw error sent to UI");
    var digest=JsonSerializer.Serialize(WatchReport.Digest([outcome],baseline.AddSeconds(45).LocalDateTime));
    Check(digest.Contains("\"commands\":2") && !digest.Contains("MineAI") && !digest.Contains(id)
        && WatchReport.Digest([outcome],baseline.LocalDateTime.AddDays(-2))==null,"date range and report privacy");
    var config = Connection.Validate("http://127.0.0.1:18789/v1/","main","test-only-example");
    try { Connection.Validate("http://example.com","main","fake");throw new Exception("unsafe HTTP accepted"); }
    catch (InvalidDataException){ Check(true,"insecure non-loopback HTTP blocked"); }
    var file = Path.Combine(root.FullName,"test.dat");
    new Profile { Cloud=config, Journal="private diary" }.Save(file);
    Check(!File.ReadAllText(file).Contains(config.Token) && Profile.Load(file).Cloud==config,"DPAPI round trip");
    var gateway = new Gateway(new HttpClient(new FakeServer()));
    await gateway.Request(config,"",null,default);
    Check(await gateway.Request(config,"session","测试",default)=="OK","model probe and chat request");
    Check(await gateway.Request(config,"session","图片",default,"test-data")=="image","multimodal payload");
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
    var start = new ProcessStartInfo(Environment.ProcessPath!){
        RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false,CreateNoWindow=true
    };
    if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet",StringComparison.OrdinalIgnoreCase))
        start.ArgumentList.Add(typeof(Program).Assembly.Location);
    start.ArgumentList.Add("--stdio-test");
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
    if (args.Contains("--paired"))
    {
        var pair=new Pairing(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CreamBearDesktop"));
        Check(pair.Available,"pair files");
        await pair.Request(new { op="probe" }, default);
        Check(true,"live SSH and Hermes models");
        var home = Environment.GetEnvironmentVariable("CODEX_HOME") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        var latest = new CodexWatch(home).Read(project).FirstOrDefault();
        Check(latest!=null,"local task for limited sync");
        await pair.Request(Pairing.Snapshot(latest,true), default);
        Check(true,"remote status write");
        if (args.Contains("--verify-chat"))
        {
            var query = new {op="chat",thread=Guid.NewGuid().ToString("N"),
                text="奶油小熊配对测试。请仅调用 creambear 的 get_codex_status 工具一次，禁止调用其他工具或发送外部消息。只回复工具返回的 last_event 时间戳（保留秒和时区）以及 stale 值。没有该工具就只回复 NO_TOOL。"};
            var reply=await pair.Request(query,default,true);
            Check(reply.Length>0,"live Hermes chat");
            var expected = latest!.Updated.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
            Console.WriteLine("MCP timestamp match: "+reply.Contains(expected)+", fresh: "+reply.Contains("false",StringComparison.OrdinalIgnoreCase)+", tool unavailable: "+reply.Contains("NO_TOOL"));
        }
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
        var parts=data.GetProperty("messages")[0].GetProperty("content");
        if(parts.ValueKind==JsonValueKind.Array && parts[0].GetProperty("text").GetString()=="图片" &&
            parts[1].GetProperty("image_url").GetProperty("url").GetString()=="data:image/jpeg;base64,test-data")
            return new() {Content=new StringContent("""{"choices":[{"message":{"content":"image"}}]}""")};
        if(data.GetProperty("model").GetString()!="openclaw/main" || data.GetProperty("user").GetString()!="cream-bear-session"
            || data.GetProperty("messages")[0].GetProperty("content").GetString()!="测试") throw new Exception("payload");
        return new() {Content=new StringContent("""{"choices":[{"message":{"content":"OK"}}]}""")};
    }
}
