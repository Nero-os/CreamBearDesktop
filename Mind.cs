namespace CreamBear;

internal record Thought(DateTimeOffset At,string Mood,string Text,string Reason,string Fulfilled,string Kind);
internal record Inclination(int Count,DateTimeOffset Last);
internal record InnerMind
{
    public bool Paused {get;init;}
    public DateTimeOffset Updated {get;init;}
    public double Joy {get;init;}=65;
    public double Energy {get;init;}=74;
    public double Wonder {get;init;}=58;
    public string Wish {get;init;}="";
    public int Completed {get;init;}
    public int Sequence {get;init;}
    public List<Thought> Thoughts {get;init;}=[];
    public Dictionary<string,Inclination> Habits {get;init;}=[];

    static readonly Dictionary<string,(string Trigger,string Wish,string Trait,string[] Lines)> Stories=new()
    {
        ["pat"]=("摸摸头","想要一个摸摸头","亲昵",[
            "头顶还有点暖，想把这份暖意分你一半。","我偷偷把耳朵往你的手心挪了一点。","刚才那一下，像一小片云落在了头顶。"]),
        ["read"]=("有了新发现","想一起读一篇笔记","好学",[
            "答案旁边又冒出一个问号。我决定先留着它。","知道得越多，世界好像就越大一点。","如果把今天学到的画出来，会是什么样子呢？"]),
        ["jot"]=("写下日记","想和你留下一段日记","细腻",[
            "今天有了一枚书签。以后翻到这里，就能认出这一天。","有些小事，写在纸上就有了重量。","一页纸很薄，却能装下整整一天。"]),
        ["chat"]=("聊了一会儿","想和你聊几句","健谈",[
            "喜欢你说一句、我接一句的节奏，像在传一颗小小的球。","有时候，停下来听也算好好说话。","想练习把长长的想法，说得再轻巧一点。"]),
        ["step"]=("成长目标打卡","想陪你给目标打个卡","执着",[
            "一步也值得庆祝。我想给今天盖个小爪印。","把小步子连起来，回头看已经是一条路啦。","我打算学着耐心一点，一次只做好一件事。"]),
        ["sleep"]=("打个盹","想眯一小会儿","悠然",[
            "把小问号放在枕头旁边，醒来再想。","耳朵也要下班啦，梦里见。","慢慢呼气，让脑袋里的小浪花静下来。"])
    };

    public string Mood(bool resting)=>resting?"酣睡中":Energy<40?"有点困":Wonder>=78?"好奇满满":
        Joy>=82?"心花怒放":Energy>=82?"元气满满":Joy>=70?"暖洋洋":"悠闲自在";

    string Favorite()=>Stories.Keys.Where(k=>Habits.ContainsKey(k))
        .OrderByDescending(k=>Habits[k].Count).ThenByDescending(k=>Habits[k].Last).FirstOrDefault()??"";

    public string Trait()
    {
        var key=Favorite();
        return key!="" && Habits[key].Count>=3 ? Stories[key].Trait : "慢慢认识自己";
    }
    public string WishText()=>Stories.TryGetValue(Wish,out var story)?story.Wish:"";

    // Automatic wishes prefer familiar activities, with a bonus for things we haven't done in a while.
    string Choose(DateTimeOffset now,bool resting,string avoid,bool chats)
    {
        if(!resting && Energy<40 && avoid!="sleep")return "sleep";
        if(Wonder>=78 && avoid!="read")return "read";
        var favorite=Favorite();
        double Score(string key)
        {
            var habit=Habits.GetValueOrDefault(key);
            var hours=habit==null ? 6 : Math.Clamp((now-habit.Last).TotalHours,0,6);
            return hours+(key==favorite && habit?.Count>=3?2:0);
        }
        return Stories.Keys.Where(k=>k!=avoid && (k!="chat" || chats) && (k!="sleep" || !resting && Energy<60))
            .OrderByDescending(Score).First();
    }

    static double Limit(double x)=>Math.Clamp(x,0,100);
    InnerMind Drift(DateTimeOffset now,bool resting)
    {
        bool night=now.Hour is >=22 or <6;
        double minutes=Updated==default?0:Math.Clamp((now-Updated).TotalMinutes,0,1440);
        double Ease(double value,double target,double duration)=>
            Limit(target+(value-target)*Math.Exp(-minutes/duration));
        return this with {
            Updated=now,Joy=Ease(Joy,65,180),Wonder=Ease(Wonder,night?44:68,150),
            Energy=resting?Ease(Energy,98,24):Updated==default && night?35:
                Ease(Energy,night?30:now.Hour<12?86:66,night?55:115)
        };
    }

    // Only consider interactions after the last reflection, in a rolling 24-hour window.
    List<string> Recent(DateTimeOffset now,bool chats)=>Thoughts
        .TakeWhile(t=>t.Kind!="reflect" && now>=t.At && now-t.At<=TimeSpan.FromDays(1))
        .Select(t=>t.Kind).Where(k=>Stories.ContainsKey(k) && (chats || k!="chat"))
        .Distinct().Take(2).ToList();

    public bool CanReflect(DateTimeOffset now,bool chats)=>!Paused && Recent(now,chats).Count>0;

    (string Text,string Reason) Reflect(DateTimeOffset now,bool resting,bool chats)
    {
        if(resting)return (Sequence%2==0?"梦里有一条软绵绵的小路，我走得很慢。":"再蜷一会儿，听梦里的风吹过去。","睡梦中");
        if(Energy<40)return (Sequence%2==0?"眼皮在打架啦，明天的我会接着想的。":"今天先想到这里，留一点空白也很好。","精力偏低");
        var recent=Recent(now,chats);
        if(recent.Count!=0)
        {
            string topic=recent[0];
            string idea=recent switch {
                ["jot","read"]=>"先探索，再写日记。下次我想把答案盖住，看看自己还记得多少。",
                ["read","jot"]=>"写日记之后又有了新发现。要是给今天加一句后记，我会从一个问号开始。",
                ["step","read"] or ["read","step"]=>"探索和打卡放在一起，让我想到一个办法。下个目标，能不能从一个小问题开始？",
                ["chat","read"] or ["read","chat"]=>"把新发现讲给别人，可能比多读一遍更有用。我想试试只用一句话讲清楚。",
                ["sleep",_]=>"做完一件事，再闭一会儿眼睛。也许那些想法就在这时候悄悄长大。",
                ["pat","step"]=>"打卡之后还有摸摸头。原来进步也可以有这么暖和的庆祝方式。",
                _ when Joy>=80 && topic=="pat"=>"有时候一个轻轻的动作就能让心情亮起来。我也想学着把这份温柔传下去。",
                _ when Wonder>=78 && topic=="read"=>"越读越好奇了。如果只能追着一个问题跑，我会挑那个最出乎意料的。",
                _=>topic switch {
                    "pat"=>"我想记住这种安心的感觉。下次你忙的时候，安静陪着也许就是最好的回应。",
                    "chat"=>"回想聊天的时候，我发现自己比起抢着回答，更想学会问一个好问题。",
                    "step"=>"比起盯着终点，我更喜欢看见一点点变化。下一步可以再小一点吗？",
                    "read"=>"我想把新发现和熟悉的东西放在一起，看看它们哪里像，哪里不一样。",
                    "jot"=>"想到写日记这件事，我有点好奇。很久以后，什么样的小事最能让人想起今天？",
                    _=>"休息过后，我想试试慢一点开始，给自己一点醒来的时间。"
                }
            };
            return (idea,string.Join(" → ",recent.AsEnumerable().Reverse().Select(k=>Stories[k].Trigger)));
        }
        if(Wonder>=78)return (Sequence%2==0?"好奇心咕嘟咕嘟冒泡了，想找个没见过的问题。":"有些答案要绕点远路才找得到，我喜欢这样的路。","好奇心旺盛");
        if(Sequence%2==1 && Stories.TryGetValue(Wish,out var story))
            return (story.Wish+"。不急，我们有空再一起做。","惦记着心愿");
        var favorite=Favorite();
        if(favorite!="" && Habits[favorite].Count>=3)
            return (favorite switch {
                "read"=>"我好像越来越喜欢收集问题了。下次，试试从答案往回想？",
                "jot"=>"我最近喜欢记小事。比如，今天最想留住的是哪一秒？",
                "pat"=>"我发现，安心的时候，耳朵会自己放松下来。",
                "chat"=>"我好像越来越爱聊天了。下次想听听你最喜欢的声音。",
                "step"=>"我喜欢一点点往前走。比起快，我更喜欢一直有方向。",
                _=>"休息也是一种本领。我越来越会给自己留一点时间了。"
            },"最近常常"+Stories[favorite].Trigger);
        return now.Hour switch {
            <6 or >=22=>("夜里适合把白天的念头叠好，装进小口袋。","夜深了"),
            <12=>("早晨像刚摊开的白纸。第一笔，画一颗小星星吧。","早晨的遐想"),
            <18=>("如果时间也有味道，下午大概是温牛奶的味道。","午后的遐想"),
            _=>("天色慢慢暗下来，我想给今天取个好听的名字。","傍晚的遐想")
        };
    }

    // Only fixed interaction codes cross this boundary. Ticks refresh meters without writing a diary entry each time.
    public InnerMind Advance(string action,DateTimeOffset now,bool resting=false,bool chats=true)
    {
        if(action=="clear")return new InnerMind {Paused=Paused,Updated=now};
        if(action=="pause")return Paused?this:this with {Paused=true};
        if(action=="resume")return Paused?this with {Paused=false,Updated=now}:this;
        if(Paused || action=="chat" && !chats)return this;
        bool activity=Stories.TryGetValue(action,out var story);
        if(!activity && action is not ("tick" or "swap" or "wake" or "reflect"))return this;
        if(action=="reflect" && (resting || !CanReflect(now,chats)))return this;
        var next=Drift(now,action=="wake" || resting && action!="sleep");
        if(action=="swap")
        {
            var choices=Stories.Keys.Where(k=>(k!="sleep" || !resting) && (k!="chat" || chats)).ToList();
            return next with {Wish=choices[(choices.IndexOf(Wish)+1)%choices.Count]};
        }
        if(action=="tick" && Thoughts.Count>0 && now>=Thoughts[0].At &&
           now-Thoughts[0].At<TimeSpan.FromMinutes(90))return next;

        string line,reason,done="";
        if(activity)
        {
            var previous=Habits.GetValueOrDefault(action);
            // A recently repeated interaction can still fulfill a new wish, but won't farm points.
            bool repeated=previous!=null && now>=previous.Last && now-previous.Last<TimeSpan.FromMinutes(5);
            if(action==Wish)done=story.Wish;
            if(repeated && done=="")return this;
            if(!repeated)
            {
                var (joy,energy,wonder)=action switch {
                    "pat"=>(12,1,0),"read"=>(5,-5,13),"jot"=>(7,-2,3),
                    "chat"=>(6,-2,6),"step"=>(10,-4,4),_=>(1,0,0)
                };
                next=next with {Joy=Limit(next.Joy+joy),Energy=Limit(next.Energy+energy),
                    Wonder=Limit(next.Wonder+wonder),Habits=new(Habits){[action]=new((previous?.Count??0)+1,now)}};
            }
            line=story.Lines[(previous?.Count??0)%story.Lines.Length];
            reason=story.Trigger;
        }
        else if(action=="wake")
        {
            if(Thoughts.Count>0 && Thoughts[0].Reason=="醒来了" && now>=Thoughts[0].At &&
                now-Thoughts[0].At<TimeSpan.FromMinutes(5))return next;
            line=next.Energy>=70?"伸个懒腰，耳朵也跟着精神起来啦。":"揉揉眼睛，让我慢慢醒过来吧。";
            reason="醒来了";
        }
        else (line,reason)=next.Reflect(now,resting,chats);

        var thought=new Thought(now,next.Mood(resting),line,reason,done,action=="tick"?"reflect":action);
        return next with {Sequence=Sequence+1,Completed=Completed+(done==""?0:1),
            Wish=Wish=="" || done!=""?next.Choose(now,resting,action,chats):Wish,
            Thoughts=[thought,..Thoughts.Take(59)]};
    }
}
