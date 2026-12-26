namespace CreamBear;

internal sealed record QuietSlot(string Label, int Start, int End, bool Weekdays)
{
    public bool Includes(DateTime local)
    {
        int minute=local.Hour*60+local.Minute;
        bool crosses=Start>End;
        if(crosses ? minute>=End && minute<Start : minute<Start || minute>=End)return false;
        var startDay=crosses && minute<End ? local.AddDays(-1) : local;
        return !Weekdays || startDay.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
    }

    public void Validate()
    {
        if(string.IsNullOrWhiteSpace(Label) || Label.Length>25 || Label.Any(char.IsControl) ||
            Start is <0 or >=1440 || End is <0 or >=1440 || Start==End)
            throw new InvalidDataException("请填写日程名称和不同的起止时间。");
    }
}

internal sealed record CompanionOptions
{
    public bool Apps {get;init;}
    public bool Idle {get;init;}
    // These switches only allow the existing foreground confirmation or picker.
    public bool Mic {get;init;}=true;
    public bool Screen {get;init;}=true;
    public bool Files {get;init;}=true;
    public bool AutoQuiet {get;init;}=true;
    public bool QuietCoding {get;init;}
    public int BreakMinutes {get;init;}
    public List<QuietSlot> Slots {get;init;}=[];

    public void Validate()
    {
        if(Slots is null || Slots.Count>12 || Slots.Any(x=>x is null))
            throw new InvalidDataException("最多添加 12 个静音时段。");
        foreach(var slot in Slots)slot.Validate();
        if(BreakMinutes is not (0 or 30 or 45 or 60 or 90) || !Idle && BreakMinutes!=0)
            throw new InvalidDataException("休息提醒需要开启空闲感知。");
    }

    public bool Allows(string action)=>action switch {
        "listen"=>Mic, "screen"=>Screen, "attach"=>Files, _=>false
    };
}

internal sealed record Presence(string? App=null,bool FullScreen=false,int? IdleSeconds=null)
{
    public string Category=>App?.ToLowerInvariant() switch {
        null=>"unknown",
        "code" or "code - insiders" or "devenv" or "idea64" or "rider64" or "pycharm64" or
        "webstorm64" or "androidstudio" or "studio64" or "cursor" or "codex" or "zed" or "windsurf"=>"coding",
        "wemeetapp" or "wemeet" or "tencentmeeting" or "zoom" or "cpthost" or "teams" or
        "ms-teams" or "webex" or "voovmeeting" or "webexmta"=>"meeting",
        "minecraft.windows" or "genshinimpact" or "yuanshen" or "starrail" or "cs2" or "dota2" or
        "league of legends" or "valorant-win64-shipping" or "overwatch" or "eldenring" or
        "bg3" or "bg3_dx11" or "fortniteclient-win64-shipping"=>"game",
        _=>"other"
    };
}

internal sealed record CompanionStatus(string? App,string Category,bool FullScreen,int? IdleMinutes,
    string Reason,bool Tuck,string? Until,int FocusMinutes,int ActiveMinutes)
{
    public bool Quiet=>Reason.Length>0;
}

internal sealed record LocalReminder(string Time,string Title,string Message);

// Ephemeral local state. No application history or activity timeline is persisted.
internal sealed class Companion
{
    public CompanionStatus Status {get;private set;}=new(null,"unknown",false,null,"",false,null,0,0);
    public List<LocalReminder> Inbox {get;}=[];
    public int Deferred {get;private set;}
    DateTimeOffset? focusEnd, lastTick, calmAfter;
    TimeSpan active;
    int lastBreak;
    bool tucked;

    public void Focus(DateTimeOffset now,int minutes)
    {
        if(minutes is not (0 or 25 or 60))throw new InvalidDataException("请选择专注时长。");
        focusEnd=minutes==0?null:now.AddMinutes(minutes);
    }

    public void Clear()
    {
        Inbox.Clear();
        Deferred=0;
    }

    public void Remember(DateTimeOffset now,string title,string message)
    {
        Inbox.Insert(0,new(now.ToString("HH:mm"),title,message));
        if(Inbox.Count>40)Inbox.RemoveAt(40);
        if(Status.Quiet)Deferred++;
    }

    public int TakeDigest()
    {
        if(Status.Quiet)return 0;
        var n=Deferred;
        Deferred=0;
        return n;
    }

    // Return true only on the tick that should actually emit a break reminder.
    public bool Tick(CompanionOptions options, Presence sample, DateTimeOffset now)
    {
        var delta=now-(lastTick??now);
        lastTick=now;
        if(!options.Apps)sample=sample with {App=null,FullScreen=false};
        int? idle=options.Idle?sample.IdleSeconds:null;
        var slot=options.Slots.FirstOrDefault(s=>s.Includes(now.DateTime));
        if(focusEnd<=now)focusEnd=null;
        var appReason=options.Apps && options.AutoQuiet ? sample switch {
            { FullScreen:true }=>"全屏应用",
            { Category:"meeting" }=>"会议应用",
            { Category:"game" }=>"游戏中",
            { Category:"coding" } when options.QuietCoding=>"编程中",
            _=>""
        } : "";
        if(!options.Apps || !options.AutoQuiet)calmAfter=null;
        if(appReason!="")
        {
            calmAfter=now.AddSeconds(8);
            tucked=appReason!="编程中";
        }
        else if(calmAfter>now && calmAfter<=now.AddSeconds(8))appReason="等你切换完窗口";
        else {calmAfter=null;tucked=false;}
        var reason=focusEnd!=null?"手动专注":slot?.Label??(idle>=300?"暂时离开":appReason);

        if(idle is null or >=300 || delta.TotalSeconds is <0 or >30 || options.BreakMinutes!=lastBreak)
            active=TimeSpan.Zero;
        else if(idle<60 && options.BreakMinutes>0)active+=delta;
        lastBreak=options.BreakMinutes;
        bool remind=lastBreak>0 && active.TotalMinutes>=lastBreak && reason=="" && idle<60;
        if(remind)active=TimeSpan.Zero;
        Status=new(sample.App,sample.Category,sample.FullScreen,idle/60,reason,tucked,
            focusEnd?.ToString("HH:mm"),focusEnd==null?0:(int)Math.Ceiling((focusEnd.Value-now).TotalMinutes),
            (int)active.TotalMinutes);
        return remind;
    }
}
