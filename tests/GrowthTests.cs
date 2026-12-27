namespace CreamBear;

internal static class GrowthTests
{
    public static void Run(Action<bool,string> check,string root)
    {
        var start=new DateTimeOffset(DateTime.Today.AddDays(-1).AddHours(23).AddMinutes(58));
        var next=start.AddMinutes(4);
        var book=new GrowthBook {Since=start};
        var old=JsonSerializer.Deserialize<Profile>("""{"Journal":"old"}""")!;
        check(old.Journal=="old" && old.Growth.Days.Count==0,"legacy journal preserved");
        check(book.Answer("failure","test",start)==book && book.Change(new("chats"),start).Answer("cloud","MCP",start).Days.Count==0,
            "ignore errors and disabled chats");
        book=book.Answer("local","Codex",start).Answer("cloud","MCP mcp private-prompt",next);
        var yesterday=DateOnly.FromDateTime(start.LocalDateTime);
        var today=yesterday.AddDays(1);
        check(book.Days.Count==2 && book.Days[today][0].Topics.SequenceEqual(["MCP"]),"local midnight and unique chat tags");
        Activity task=new("private-id","private-path","private-title", "complete",next,next,[
            new(null,start,"complete"),new(null,start.AddMinutes(1),"stopped"),
            new(null,next,"started"),new(null,next,"complete",Summary:"Live2D private-code",TurnId:"private-turn"),
            new(null,next,"error",TurnId:"second"),new(null,next.AddMinutes(1),"error")]);
        book=book.Observe([task,task],next);
        check(book.Days[yesterday].Count==2 && book.Days[today].Count==3 && book.Observe([task],next)==book,
            "deduplicate polls and filter old, active and future rounds");
        var json=JsonSerializer.Serialize(book,JsonSerializerOptions.Web);
        check(!json.Contains("private") && json.Contains("Live2D"),"structured facts exclude private input, IDs and paths");
        var revised=book.Observe([task with {Rounds=[new(null,next,"complete",TurnId:"second")]}],next);
        check(revised.Days[today].Count==3 && revised.Days[today].All(x=>x.Kind!="error"),"corrected terminal status replaces earlier error");
        var late=book.Observe([task with {Rounds=[new(null,next.AddDays(1),"complete",TurnId:"second")]}],next.AddDays(1));
        check(late.Days[today].Count==2 && late.Days[today.AddDays(1)].Single().Kind=="complete","move final status across midnight");
        var paused=book.Change(new("tasks"),next);
        check(paused.Observe([task],next.AddMinutes(2))==paused &&
            paused.Change(new("tasks"),next.AddMinutes(2)).Observe([task],next.AddMinutes(3)).Days[today].Count==3,"no disabled task backfill");
        var erased=book.Change(new("forget",Date:today.ToString("yyyy-MM-dd")),next).Observe([task],next);
        check(!erased.Days.ContainsKey(today) && erased.Answer("local","",next).Days[today].Count==1,"forget stays erased while new events work");
        book=book.Change(new("goal",Label:"Read",Target:1),next);
        var id=book.Goals.Single().Id;
        book=book.Change(new("step",id,"first"),next).Change(new("date",Label:"Leap",Date:"2024-02-29"),next);
        foreach(var input in new GrowthChange[]{new("step",id),new("goal",Label:" ",Target:1),new("goal",Label:"x",Target:366),
            new("date",Label:"x",Date:"2023-02-29"),new("date",Label:"x",Date:"2999-02-01")})
        {
            try {book.Change(input,next);throw new Exception("accepted invalid growth edit");}
            catch(InvalidDataException){}
        }
        var path=Path.Combine(root,"growth.dat");
        new Profile {Growth=book,Journal="personal"}.Save(path);
        var restored=Profile.Load(path);
        check(restored.Journal=="personal" && restored.Growth.Goals.Single().Steps.Single().Note=="first" &&
            restored.Growth.Days[today].Count==3 && restored.Growth.Observe([task],next)==restored.Growth,"encrypted growth reload and deduplication");
        var cleared=restored.Growth.Change(new("clear"),next).Change(new("undo",id),next);
        check(cleared.Days.Count==0 && cleared.Dates.Count==1 && cleared.Goals.Single().Steps.Count==0,"clear retains anniversaries and goals, undo step");
        check(cleared.Change(new("remove",id),next).Change(new("undate",cleared.Dates[0].Id),next) is {Dates.Count:0,Goals.Count:0},
            "remove goal and anniversary");
    }
}
