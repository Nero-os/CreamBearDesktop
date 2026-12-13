using System.Text.RegularExpressions;

namespace CreamBear;

internal record Round(DateTimeOffset? Start, DateTimeOffset At, string State="started",
    int Commands=0,int Failures=0,int Changes=0,string Summary="",DateTimeOffset? Question=null,
    string QuestionId="", string TurnId="");

internal record Activity(string Id, string Project, string Title, string State, DateTimeOffset Updated,
    DateTimeOffset? Transition, List<Round> Rounds)
{
    public Activity Current(DateTimeOffset now)
    {
        var last=Rounds.LastOrDefault();
        if(last?.State!="started") return this;
        if(last.Question is {} ask && now-ask>=TimeSpan.FromSeconds(30))
            return this with {State="waiting",Transition=ask};
        if(now-Updated>=TimeSpan.FromMinutes(10))
            return this with {State="quiet",Transition=Updated.AddMinutes(10)};
        return this;
    }
}

internal static class WatchReport
{
    public static bool Finished(Round round)=>round.State is "complete" or "error" or "stopped";
    public static object? Digest(IEnumerable<Activity> tasks,DateTime day)
    {
        var list=tasks.SelectMany(t=>t.Rounds).Where(r=>Finished(r) && r.At.LocalDateTime.Date==day.Date).ToList();
        if(list.Count==0)return null;
        return new {complete=list.Count(x=>x.State=="complete"),error=list.Count(x=>x.State=="error"),
            stopped=list.Count(x=>x.State=="stopped"),commands=list.Sum(x=>x.Commands),
            changes=list.Sum(x=>x.Changes),failures=list.Sum(x=>x.Failures)};
    }

    public static IEnumerable<string> Alerts(Activity current,Activity? old,DateTimeOffset? since)
    {
        if(since==null)yield break;
        // A new round can begin between two polls. Still report the preceding result.
        foreach(var r in current.Rounds.Where(Finished))
        {
            if(r.At<(old?.Updated??since.Value))continue;
            if(old?.Rounds.Any(x=>x.At==r.At && x.State==r.State)==true)continue;
            yield return r.State;
        }
        if(current.State is "waiting" or "quiet" &&
            (old!=null ? current.State!=old.State || current.Transition!=old.Transition : current.Transition>=since))
            yield return current.State;
    }
}

/// Keep only bounded local summaries, counts and lifecycle metadata.
internal sealed class CodexWatch
{
    record Entry(long Length, DateTime Written, Activity? Data, long Offset);
    readonly Dictionary<string, Entry> entries = new();
    readonly string home;
    string? lastProject;
    static readonly Regex IdPattern = new(@"[0-9a-fA-F-]{36}$");
    public CodexWatch(string home) => this.home = home;

    public List<Activity> Read(string project, DateTimeOffset? clock=null)
    {
        if (lastProject != project) { entries.Clear(); lastProject = project; }
        var sessions = Path.Combine(home, "sessions");
        if (!Directory.Exists(sessions)) return [];
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3,
            AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        var files = new DirectoryInfo(sessions).EnumerateFiles("rollout-*.jsonl", options)
            .OrderByDescending(x => x.LastWriteTimeUtc).Take(80).ToArray();
        var live = files.Select(x => x.FullName).ToHashSet();
        foreach (var old in entries.Keys.Where(k => !live.Contains(k)).ToList()) entries.Remove(old);
        var titles = Titles();
        List<Activity> result = [];
        foreach (var f in files)
        {
            try
            {
                if (!entries.TryGetValue(f.FullName, out var cached) || f.Length != cached.Length ||
                    f.LastWriteTimeUtc != cached.Written)
                {
                    entries[f.FullName] = cached = Parse(f, cached != null && f.Length > cached.Length ? cached : null, project);
                }
                if (cached.Data is not { } item || !SameDirectory(item.Project, project)) continue;
                var label = titles.GetValueOrDefault(item.Id, "");
                if (label.Length == 0) label = "会话 " + item.Id[^6..];
                result.Add(item.Current(clock??DateTimeOffset.UtcNow) with { Title = label });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
        }
        return result.OrderByDescending(x => x.Updated).Take(30).ToList();
    }

    static bool SameDirectory(string path, string project) =>
        string.Equals(Path.TrimEndingDirectorySeparator(path.Replace(@"\\?\", "")),
            Path.TrimEndingDirectorySeparator(project.Replace(@"\\?\", "")), StringComparison.OrdinalIgnoreCase);

    static FileStream Open(string file) => new(file, FileMode.Open, FileAccess.Read,
        FileShare.ReadWrite | FileShare.Delete);
    static string Get(JsonElement e, string field) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(field, out var v) &&
        v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    Dictionary<string,string> Titles()
    {
        Dictionary<string,string> titles = new();
        try
        {
            using var f = Open(Path.Combine(home, "session_index.jsonl"));
            f.Position = Math.Max(0, f.Length - 512 * 1024);
            using var reader = new StreamReader(f);
            while (reader.ReadLine() is {} row)
            {
                try
                {
                    using var doc = JsonDocument.Parse(row);
                    var title = Get(doc.RootElement,"thread_name");
                    titles[Get(doc.RootElement,"id")] = title[..Math.Min(90,title.Length)];
                }
                catch (JsonException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return titles;
    }

    static Entry Parse(FileInfo f, Entry? prev, string selected)
    {
        Entry skip=new(f.Length,f.LastWriteTimeUtc,null,0);
        var id=IdPattern.Match(Path.GetFileNameWithoutExtension(f.Name)).Value;
        if(id=="") return skip;
        using var file=Open(f.FullName);
        var project=prev?.Data?.Project;
        if(project==null)
        {
            var header=new byte[Math.Min(file.Length,1024*1024)];
            file.ReadExactly(header);
            var nl=Array.IndexOf(header,(byte)10);
            if(nl<0) return skip;
            using var meta=JsonDocument.Parse(header.AsMemory(0,nl));
            if(!meta.RootElement.TryGetProperty("payload",out var p)) return skip;
            project=Get(p,"cwd");
            if(!SameDirectory(project,selected)) return skip;
        }
        // Only commit a cursor after a complete newline. Do not count a partial
        // record or replay the last few KB on every incremental poll.
        const int limit=16*1024*1024;
        long offset=prev?.Offset??0, length=file.Length;
        if(length-offset>limit || offset>length) {offset=Math.Max(0,length-limit);prev=null;}
        var rounds=prev?.Data?.Rounds.ToList()??new List<Round>();
        var updated=prev?.Data?.Updated;
        file.Position=offset;
        var buffer=new byte[length-offset];
        file.ReadExactly(buffer);
        int cursor=0;
        while(cursor<buffer.Length)
        {
            int end=Array.IndexOf(buffer,(byte)10,cursor);
            if(end<0) break;
            var row=buffer.AsMemory(cursor,end-cursor);
            cursor=end+1;
            if(row.Length<8 || row.Span[0]!='{')continue;
            try
            {
                using var doc=JsonDocument.Parse(row);
                var root=doc.RootElement;
                if(!DateTimeOffset.TryParse(Get(root,"timestamp"),out var stamp))continue;
                updated=stamp;
                if(!root.TryGetProperty("payload",out var payload)||payload.ValueKind!=JsonValueKind.Object)continue;
                Observe(rounds,stamp,Get(root,"type"),payload);
                if(rounds.Count>100)rounds.RemoveAt(0);
            }
            catch(JsonException){}
        }
        var last=rounds.LastOrDefault();
        var item=new Activity(id,project,"",last?.State??"unknown",updated??f.LastWriteTimeUtc,
            last?.State=="started"?last.Start:last?.At,rounds);
        return new(length,f.LastWriteTimeUtc,item,offset+cursor);
    }

    static string Excerpt(string message)
    {
        var text=Regex.Replace(message.Trim(),@"\s+"," ");
        if(text.Length<=200)return text;
        int stop=char.IsHighSurrogate(text[199])?199:200;
        return text[..stop]+"…";
    }

    static void Observe(List<Round> rounds, DateTimeOffset at,string envelope, JsonElement p)
    {
        var type=Get(p,"type");
        var id=Get(p,"turn_id");
        var r=rounds.LastOrDefault();
        if(envelope=="event_msg")
        {
            if(type=="task_started")
            {
                if(r?.State=="started")rounds[^1]=r with {State="unknown"};
                rounds.Add(new(at,at,TurnId:id));
                return;
            }
            if(type is "task_complete" or "turn_aborted" or "error")
            {
                bool error=type=="error" || (p.TryGetProperty("error",out var err) && err.ValueKind is not (JsonValueKind.Null or JsonValueKind.False));
                var state=type=="turn_aborted"?"stopped":error?"error":"complete";
                if(r==null || (r.State is not ("started" or "unknown") && !(id!="" && r.TurnId==id)) ||
                    (id!="" && r.TurnId!="" && id!=r.TurnId))
                {
                    r=new(null,at,TurnId:id);
                    rounds.Add(r);
                }
                rounds[^1]=r with {At=at,State=state,Summary=Excerpt(Get(p,"last_agent_message")),Question=null,QuestionId=""};
                return;
            }
            if(type!="item_completed" || !p.TryGetProperty("item",out var item) ||
                item.ValueKind!=JsonValueKind.Object)return;
            if(r==null && id!="")
            {
                // The head of a long-running turn may precede the scan window.
                r=new(null,at,"unknown",TurnId:id);
                rounds.Add(r);
            }
            if(r==null || r.State is not ("started" or "unknown") ||
                (id!="" && r.TurnId!="" && id!=r.TurnId))return;
            var status=Get(item,"status");
            switch(Get(item,"type"))
            {
                case "CommandExecution":
                    bool failed=status=="failed" || (item.TryGetProperty("exit_code",out var code) &&
                        code.ValueKind==JsonValueKind.Number && code.TryGetInt32(out var exit) && exit!=0);
                    rounds[^1]=r with {At=at,Commands=r.Commands+1,Failures=r.Failures+(failed?1:0)};
                    break;
                case "FileChange" when status=="completed" && item.TryGetProperty("changes",out var changes) &&
                    changes.ValueKind==JsonValueKind.Object:
                    rounds[^1]=r with {At=at,Changes=r.Changes+changes.EnumerateObject().Count()};
                    break;
            }
            return;
        }
        if(envelope!="response_item" || r?.State!="started")return;
        if(type=="function_call" && Get(p,"name") is "request_user_input" or "request_user_input_async")
            rounds[^1]=r with {At=at,Question=at,QuestionId=Get(p,"name")=="request_user_input"?Get(p,"call_id"):""};
        if(r.Question!=null && ((type=="function_call_output" && r.QuestionId!="" && Get(p,"call_id")==r.QuestionId) ||
            (type=="message" && Get(p,"role")=="user" && p.TryGetProperty("content",out var content) &&
             content.ValueKind==JsonValueKind.Array && content.EnumerateArray().Any(v=>Get(v,"text").TrimStart().StartsWith("<send_user_message_question_reply>")))))
            rounds[^1]=r with {At=at,Question=null,QuestionId=""};
    }
}
