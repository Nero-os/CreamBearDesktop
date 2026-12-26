using CreamBear;

internal static class CompanionTests
{
    public static void Run(Action<bool,string> check,string root)
    {
        var now=new DateTimeOffset(2026,12,25,23,45,0,TimeSpan.FromHours(8)); // Friday
        var slot=new QuietSlot("夜间",23*60,6*60,true);
        check(slot.Includes(now.DateTime)&&slot.Includes(now.AddHours(4).DateTime)&&
              !slot.Includes(now.AddMinutes(375).DateTime)&&!slot.Includes(now.AddDays(1).DateTime)&&
              !slot.Includes(now.AddDays(2).AddHours(3).DateTime),"weekday schedule crosses midnight and ends on time");
        var lunch=new QuietSlot("午休",750,810,false);
        check(lunch.Includes(now.Date.AddMinutes(750))&&!lunch.Includes(now.Date.AddMinutes(810)),
            "same day interval is half-open");
        var off=JsonSerializer.Deserialize<Profile>("""{"Notify":true}""")!.Companion;
        check(!off.Apps&&!off.Idle&&off.Allows("listen")&&off.Allows("attach")&&off.Allows("screen"),
            "existing profile retains on-request features without granting passive access");
        var locked=off with {Mic=false,Screen=false,Files=false};
        check(!locked.Allows("listen")&&!locked.Allows("screen")&&!locked.Allows("attach")&&!locked.Allows("other"),
            "independent native permission checks");
        var options=locked with {Apps=true,Idle=true,BreakMinutes=30};
        var file=Path.Combine(root,"companion.dat");
        new Profile{Companion=options with {Slots=[slot]}}.Save(file);
        var restored=Profile.Load(file).Companion;
        check(restored.Slots.Single()==slot&&!restored.Files&&restored.Apps,"encrypted permission and schedule round trip");
        foreach(var bad in new[]{
            off with {Slots=[new("zero",55,55,false)]}, off with {Slots=[new("bad",-1,10,false)]},
            off with {Slots=[..Enumerable.Repeat(slot,13)]}, off with {BreakMinutes=30}
        })
        {
            try {bad.Validate();throw new Exception("invalid options accepted");}
            catch(InvalidDataException){}
        }
        var c=new Companion();
        c.Tick(off,new("private",true,3600),now);
        check(!c.Status.Quiet&&c.Status.App==null&&c.Status.IdleMinutes==null&&!c.Status.FullScreen,
            "disabled sensing drops application, geometry and idle data");
        c.Tick(options,new("Code",false,30),now);
        check(!c.Status.Quiet&&c.Status.Category=="coding","coding identified without default muting");
        c.Tick(options with {QuietCoding=true},new("Code"),now);
        check(c.Status.Quiet&&!c.Status.Tuck,"coding mute keeps pet available");
        c.Tick(options,new("Zoom"),now);
        check(c.Status.Quiet&&c.Status.Tuck&&c.Status.Category=="meeting","foreground meeting suppresses overlays");
        c.Tick(options,new("cs2"),now);
        check(c.Status.Tuck&&c.Status.Category=="game","windowed game classification");
        c.Tick(options,new("unlisted",true),now);
        check(c.Status.Quiet&&c.Status.Tuck,"unknown fullscreen app still suppresses interruptions");
        for(int i=0;i<42;i++)c.Remember(now,i.ToString(),"test");
        c.Tick(options,new("Code"),now.AddSeconds(4));
        check(c.TakeDigest()==0&&c.Inbox.Count==40&&c.Inbox[0].Title=="41","grace period and bounded local history");
        c.Tick(options,new("Code"),now.AddSeconds(8));
        check(c.TakeDigest()==42&&c.TakeDigest()==0&&!c.Status.Tuck,"one digest on return");
        c.Tick(options,new("Zoom"),now);
        c.Tick(off,new("Zoom"),now);
        check(!c.Status.Quiet&&!c.Status.Tuck,"revoke takes effect immediately");
        c.Focus(now,25);
        c.Tick(off,new(),now.AddMinutes(24));
        check(c.Status.FocusMinutes==1&&c.Status.Quiet,"manual focus independent of passive data");
        c.Remember(now,"title","test");
        c.Tick(restored,new(),now.AddMinutes(25));
        check(c.Status.Quiet&&c.Status.FocusMinutes==0&&c.TakeDigest()==0,"overlapping schedule keeps queue quiet");
        c.Clear();c.Tick(off,new(),now.AddMinutes(26));
        check(c.TakeDigest()==0&&c.Inbox.Count==0,"clearing history suppresses pending summary");
        var breaks=new Companion();
        int count=0;
        for(int i=0;i<=450;i++)if(breaks.Tick(options,new(IdleSeconds:2),now.AddSeconds(i*4)))count++;
        check(count==1&&breaks.Status.ActiveMinutes==0,"one rest prompt after 30 active minutes");
        breaks.Tick(options,new(IdleSeconds:300),now.AddSeconds(1804));
        check(breaks.Status.Quiet&&breaks.Status.IdleMinutes==5,"away mode");
        breaks.Tick(options,new(IdleSeconds:0),now.AddHours(8));
        check(!breaks.Status.Quiet&&breaks.Status.ActiveMinutes==0,"sleep gap never counts as activity");
    }
}
