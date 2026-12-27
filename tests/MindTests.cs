namespace CreamBear;

internal static class MindTests
{
    public static void Run(Action<bool,string> check,string root)
    {
        var start=new DateTimeOffset(2026,6,7,9,0,0,TimeSpan.FromHours(8));
        var old=JsonSerializer.Deserialize<Profile>("""{"Journal":"prior","History":"private"}""")!;
        check(old.Mind.Thoughts.Count==0 && old.Journal=="prior","legacy mind defaults");
        var fresh=old.Mind.Advance("tick",start);
        check(fresh.Wish=="pat" && fresh.Thoughts.Count==1,"initial thought and wish");
        check(fresh.Advance("tick",start.AddMinutes(89)).Thoughts==fresh.Thoughts &&
            fresh.Advance("tick",start.AddMinutes(90)).Thoughts.Count==2,"autonomous interval");
        var away=fresh.Advance("tick",start.AddDays(300));
        check(away.Thoughts.Count==2 && away.Joy>=60 && away.Energy>=65,"no absence penalty or replay");
        check(fresh.Advance("tick",start.AddDays(-1)).Thoughts.Count==2,"recover after clock rolls back");
        var pat=fresh.Advance("pat",start.AddMinutes(1));
        check(pat.Joy>fresh.Joy && pat.Thoughts[0].Fulfilled==fresh.WishText() && pat.Wish=="read" &&
            pat.Completed==1,"matching interaction fulfills wish and advances");
        check(pat.Advance("pat",start.AddMinutes(2))==pat,"pet spam suppressed");
        var swapped=pat.Advance("swap",start.AddMinutes(2));
        check(swapped.Wish!=pat.Wish && swapped.Completed==pat.Completed && swapped.Thoughts==pat.Thoughts,
            "skipping does not complete or log a wish");
        var m=pat;
        for(int i=1;i<=3;i++)m=m.Advance("read",start.AddMinutes(10*i));
        check(m.Trait()=="好学" && m.Wonder>pat.Wonder && m.Mood(false)=="好奇满满","habit and curiosity after reading");
        var wrote=m.Advance("jot",start.AddMinutes(34));
        var reflection=wrote.Advance("reflect",start.AddMinutes(35));
        check(reflection.Thoughts[0].Reason=="有了新发现 → 写下日记" &&
            reflection.Thoughts[0].Text.Contains("先探索") && reflection.Wish==wrote.Wish &&
            reflection.Advance("reflect",start.AddMinutes(36))==reflection,"reflect on a pair just once");
        check(wrote.Advance("tick",start.AddMinutes(124)).Thoughts[0].Reason==reflection.Thoughts[0].Reason &&
            !wrote.CanReflect(start.AddDays(2),true),"bounded automatic reflection from recent activity");
        var nap=m.Advance("sleep",start.AddMinutes(32),true);
        var wake=nap.Advance("wake",start.AddMinutes(65));
        check(nap.Mood(true)=="酣睡中" && wake.Energy>nap.Energy && wake.Mood(false)!="酣睡中",
            "sleep recovers energy");
        var night=new InnerMind().Advance("tick",start.AddHours(14));
        check(night.Wish=="sleep" && night.Energy<40,"night wish follows clock");
        var disabled=(m with {Wish="jot"}).Advance("swap",start.AddMinutes(31),false,false);
        check(disabled.Wish!="chat" && disabled.Advance("chat",start,false,false)==disabled,
            "disabled chat source excluded");
        var pause=m.Advance("pause",start.AddHours(1));
        check(pause.Advance("tick",start.AddHours(4))==pause && pause.Advance("chat",start.AddHours(2))==pause &&
            pause.Advance("swap",start)==pause,"paused stops automatic and manual observations");
        var resumed=pause.Advance("resume",start.AddHours(6));
        check(!resumed.Paused && resumed.Energy==pause.Energy && resumed.Thoughts==pause.Thoughts,"resume keeps state");
        var cleared=pause.Advance("clear",start);
        check(cleared.Paused && cleared.Wish=="" && cleared.Habits.Count==0 && cleared.Thoughts.Count==0 &&
            cleared.Completed==0,"reset keeps pause, deletes state");
        check(m.Advance("arbitrary private text",start)==m,"unknown event rejected");
        for(int i=0;i<120;i++)
        {
            var actions=new[]{"read","jot","step","chat","pat"};
            m=m.Advance(actions[i%actions.Length],start.AddMinutes(45+6*i));
        }
        check(m.Thoughts.Count==60 && m.Thoughts[0].At>m.Thoughts[^1].At && m.Joy is >=0 and <=100 &&
            m.Wonder is >=0 and <=100 && m.Energy is >=0 and <=100,"bounded thoughts and levels");
        old.Mind=m;
        var path=Path.Combine(root,"mind.dat");
        old.Save(path);
        var restored=Profile.Load(path);
        check(JsonSerializer.Serialize(restored.Mind)==JsonSerializer.Serialize(m) && restored.History=="private" &&
            !JsonSerializer.Serialize(m).Contains("private"),"encrypted mind round trip independent of text");
    }
}
