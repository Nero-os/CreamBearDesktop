using System.Globalization;
using System.Security.Cryptography;

namespace CreamBear;

// Keep only structured observations. No prompts, paths, task titles or model output.
internal record Observation(string Kind, string Time, string[] Topics, string Key="");
internal record Milestone(string Id, string Label, DateOnly Date);
internal record Step(DateTimeOffset At, string Note);
internal record Goal(string Id, string Label, int Target, List<Step> Steps);
internal record GrowthChange(string Action, string Id="", string Label="", string Date="", int Target=0);

internal record GrowthBook
{
    public bool Chats {get;init;} = true;
    public bool Tasks {get;init;} = true;
    public DateTimeOffset Since {get;init;} = DateTimeOffset.Now;
    public Dictionary<DateOnly,DateTimeOffset> Forgotten {get;init;} = [];
    public Dictionary<DateOnly,List<Observation>> Days {get;init;} = [];
    public List<Milestone> Dates {get;init;} = [];
    public List<Goal> Goals {get;init;} = [];

    static readonly string[] topics = ["Codex","MCP","GitHub","Python","C#","Live2D","OpenClaw","Hermes",
        "动画","桌宠","语音","音乐","绘画","游戏","阅读","旅行","摄影","记忆","日记","微信","网站","设计",
        "早安","晚安","你好","摸摸头","监工","日报","进度"];
    static string[] Match(string text) => topics.Where(t=>text.Contains(t,StringComparison.OrdinalIgnoreCase)).Take(4).ToArray();
    static string Clock(DateTimeOffset time) => time.LocalDateTime.ToString("HH:mm",CultureInfo.InvariantCulture);
    static DateOnly Day(DateTimeOffset time) => DateOnly.FromDateTime(time.LocalDateTime);

    GrowthBook Append(DateOnly day, Observation item)
    {
        var days = new Dictionary<DateOnly,List<Observation>>(Days);
        // Bound the size of the encrypted profile even on very busy machines.
        var events = Days.GetValueOrDefault(day) ?? [];
        if(events.Count>=500) return this;
        days[day]=[..events,item];
        return this with {Days=days};
    }

    public GrowthBook Answer(string kind,string prompt,DateTimeOffset now) =>
        Chats && kind is "local" or "cloud" ? Append(Day(now),new(kind,Clock(now),Match(prompt))) : this;

    public GrowthBook Observe(IEnumerable<Activity> rows,DateTimeOffset now)
    {
        if(!Tasks)return this;
        var book=this;
        foreach(var task in rows)
        foreach(var r in task.Rounds)
        {
            if(!WatchReport.Finished(r) || r.At<=Since || r.At>now)continue;
            var date=Day(r.At);
            if(r.At<=Forgotten.GetValueOrDefault(date))continue;
            var id=r.TurnId.Length>0 ? r.TurnId : r.At.UtcTicks.ToString(CultureInfo.InvariantCulture);
            var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(task.Id+"\n"+id)),0,16);
            var items=book.Days.GetValueOrDefault(date);
            var index=items?.FindIndex(e=>e.Key==key)??-1;
            if(items!=null && index>=0)
            {
                // A terminal error can be superseded by the final event for this turn.
                if(items[index].Kind!=r.State)
                {
                    var revised=new List<Observation>(items) {
                        [index]=new(r.State,Clock(r.At),Match(task.Title+"\n"+r.Summary),key)
                    };
                    book=book with {Days=new(book.Days){[date]=revised}};
                }
                continue;
            }
            if(items?.Count>=500)continue;
            // A late final status can cross midnight. Move the observation, never count it twice.
            if(r.TurnId.Length>0)
            {
                var prior=book.Days.FirstOrDefault(d=>d.Key!=date && d.Value.Any(x=>x.Key==key));
                if(prior.Value!=null)
                {
                    var days=new Dictionary<DateOnly,List<Observation>>(book.Days);
                    if(prior.Value.Count==1)days.Remove(prior.Key);
                    else days[prior.Key]=prior.Value.Where(x=>x.Key!=key).ToList();
                    book=book with {Days=days};
                }
            }
            book=book.Append(date,new(r.State,Clock(r.At),Match(task.Title+"\n"+r.Summary),key));
        }
        return book;
    }

    public GrowthBook Change(GrowthChange input,DateTimeOffset now)
    {
        var label=(input.Label??"").Trim();
        var id=Guid.NewGuid().ToString("N");
        bool named=label.Length is >0 and <=48;
        var goal=Goals.FirstOrDefault(g=>g.Id==input.Id);
        var validDate=DateOnly.TryParseExact(input.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out var day);
        GrowthBook Replace(List<Step> steps)=>this with {Goals=Goals.Select(g=>g==goal?g with {Steps=steps}:g).ToList()};
        switch(input.Action)
        {
            case "chats": return this with {Chats=!Chats};
            case "tasks": return this with {Tasks=!Tasks,Since=now,Forgotten=[]};
            case "clear": return this with {Days=[],Since=now,Forgotten=[]};
            case "forget" when validDate && Days.ContainsKey(day):
                var days=new Dictionary<DateOnly,List<Observation>>(Days);
                days.Remove(day);
                // Don't recreate a deleted page on the next Codex poll.
                return this with {Days=days,Forgotten=new(Forgotten){[day]=now}};
            case "date" when named && validDate && day.Year>=1900 && day<=Day(now) && Dates.Count<100:
                return this with {Dates=[..Dates,new(id,label,day)]};
            case "undate": return this with {Dates=Dates.Where(x=>x.Id!=input.Id).ToList()};
            case "goal" when named && input.Target is >=1 and <=365 && Goals.Count<50:
                return this with {Goals=[new(id,label,input.Target,[]),..Goals]};
            case "step" when goal!=null && goal.Steps.Count<goal.Target && label.Length<=100:
                return Replace([..goal.Steps,new(now,label)]);
            case "undo" when goal?.Steps.Count>0: return Replace(goal.Steps.SkipLast(1).ToList());
            case "remove": return this with {Goals=Goals.Where(x=>x.Id!=input.Id).ToList()};
            default: throw new InvalidDataException("请检查名称、日期、目标次数或记录数量。");
        }
    }
}
