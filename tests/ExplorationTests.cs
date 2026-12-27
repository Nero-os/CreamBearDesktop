using System.Net;
using System.Net.Http;
namespace CreamBear;

internal static class ExplorationTests
{
    public static async Task Run(Action<bool,string> check,string root)
    {
        var now=new DateTimeOffset(2026,12,30,15,12,0,TimeSpan.FromHours(8));
        var day=DateOnly.FromDateTime(now.Date);
        var state=JsonSerializer.Deserialize<Profile>("""{"Journal":"legacy"}""")!.Curiosity;
        check(!state.Online && !state.UseTags && !state.Due(now.AddHours(-6)) && state.Due(now),"offline daily default on old profiles");
        var growth=new GrowthBook {Days=new(){[day]=[new("local","12:00",["游戏","sensitive"])]}};
        check(state.Next(growth,day).Trail.Topic=="桌宠动画" && (state with {UseTags=true}).Next(growth,day).Trail.Topic=="游戏设计",
            "recent topic signal is opt in");
        var first=state.Next(growth,day).Trail;
        state=state.Record(first,"",now,[],false);
        check(state.Next(growth,day).Trail.Topic!="桌宠动画","curiosity diversifies");
        state=state.Edit(new("star",state.Findings[0].Id));
        check(state.Next(growth,day).Trail.Topic=="桌宠动画","favorite affects the next question");
        for(int i=1;i<16;i++)state=state.Record(state.Next(growth,day).Trail,"",now,[],false);
        check(state.Findings.Select(f=>f.Trail.Term).Distinct().Count()==16 && state.Next(growth,day).Trail==first,"no repeat before rotation");
        state=state.Reserve(day,true,true);
        check(!state.Due(now) && state.Due(now.AddDays(1)),"one autonomous slot per local day");
        for(int i=1;i<Curiosity.Limit;i++)state=state.Reserve(day,false,true);
        try {state.Reserve(day,false,true);throw new Exception("over budget");}catch(InvalidDataException){}
        check(state.Remaining(day)==0 && state.Remaining(day.AddDays(1))==6 && state.Edit(new("clear")).Remaining(day)==0,
            "online limit survives deletion and resets tomorrow");
        foreach(var action in new CuriosityChange[]{new("settings",Topics:[]),new("settings",Topics:["anything"]),new("settings",Topics:["绘画"],Hour:25)})
        {
            try {state.Edit(action);throw new Exception("bad options");}catch(InvalidDataException){}
        }
        foreach(var word in new[]{"", "https://test.example", "123456", "user@example.org", "bad\nterm"})
        {
            try {PublicReading.Keyword(word);throw new Exception("bad term");}catch(InvalidDataException){}
        }
        var handler=new ReadingStub();
        using var client=new HttpClient(handler);
        var refs=await PublicReading.Search("关键帧",CancellationToken.None,client);
        check(handler.Calls==2 && refs.Count==2 && refs.All(x=>PublicReading.Safe(x.Url)) &&
            refs.All(x=>!x.Excerpt.Contains("<b>")),"public readers strip markup, reject foreign URLs and deduplicate");
        check(PublicReading.Clues("关键帧",refs).Contains("动画"),"related concepts have multiple sources");
        var smart=new Curiosity {Online=true}.Record(first,"",now,refs,true);
        var link=smart.FollowUp(day);
        check(link?.Trail.Term=="动画" && link?.Parent.Id==smart.Findings[0].Id &&
            (smart with {Online=false}).FollowUp(day)==null &&
            smart.Record(link!.Value.Trail,"",now,refs,true,link.Value.Parent.Id).FollowUp(day)==null,
            "daily follows real overlapping concepts only with consent and breaks the chain");
        var untrusted=smart with {Findings=[smart.Findings[0] with {Clues=["neverForward"]}]};
        check(untrusted.FollowUp(day)==null &&
            smart.Record(first with {Topic="自由探索"},"",now,refs,true).Edit(new("delete",smart.Findings[0].Id)).FollowUp(day)==null,
            "remote titles and free searches cannot seed background queries");
        check(!PublicReading.Safe("https://learn.microsoft.com.evil.invalid/zh-cn/guide") &&
            !PublicReading.Safe("https://learn.microsoft.com/zh-cn/guide?next=test") &&
            !PublicReading.Safe("file:///secret") && !PublicReading.Safe("http://zh.wikipedia.org/wiki/Special:Redirect/page/123"),
            "only validated HTTPS article links");
        state=state.Record(first,"",now,refs,true);
        var path=Path.Combine(root,"discovery.dat");
        new Profile {Curiosity=state}.Save(path);
        var copy=Profile.Load(path).Curiosity;
        check(copy.Findings[0].Sources.SequenceEqual(refs) && copy.Findings[0].Clues!.Contains("动画") &&
            copy.Findings.Last().Star && !copy.Due(now),"encrypted discovery persistence");
        for(int i=0;i<155;i++)copy=copy.Record(first,"",now,[],false);
        check(copy.Findings.Count==150 && copy.Findings.Last().Star,"retention protects favorites");
        check((await PublicReading.Search("unrelated",CancellationToken.None,client)).Count==0,"drop search hits that lack the requested keyword");
        handler.Fail=true;
        check((await PublicReading.Search("动画",CancellationToken.None,client)).Count==0,"no invented citations on partial or malformed response");
        using var cancel=new CancellationTokenSource();
        cancel.Cancel();
        try {await PublicReading.Search("动画",cancel.Token,client);throw new Exception("cancellation");}
        catch(OperationCanceledException){check(true,"public exploration cancellation");}
    }
    sealed class ReadingStub:HttpMessageHandler
    {
        public int Calls;
        public bool Fail;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct)
        {
            Calls++;
            if(req.Method!=HttpMethod.Get || req.Headers.Authorization!=null || req.Content!=null ||
                req.RequestUri!.Host is not ("zh.wikipedia.org" or "learn.microsoft.com") ||
                req.RequestUri.Query.Contains("sensitive"))throw new Exception("unexpected outbound request");
            bool wiki=req.RequestUri.Host=="zh.wikipedia.org";
            if(Fail)return Task.FromResult(new HttpResponseMessage(wiki?HttpStatusCode.TooManyRequests:HttpStatusCode.OK){Content=new StringContent("bad")});
            if(req.RequestUri.Query.Contains("unrelated"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""
                    {"results":[{"title":"API 概述","description":"关键绩效指标也有很多种表现形式。","url":"https://learn.microsoft.com/zh-cn/guide"}]}
                    """)});
            var text=wiki?
                """{"query":{"pages":[{"pageid":21,"title":"关键帧","extract":"<b>动画</b>示例中的关键帧是一种画面。"}]}}""":
                """{"results":[{"title":"时间","description":"动画的播放速度和时间有关，可以设置关键帧。","url":"https://learn.microsoft.com/zh-cn/test"},{"title":"duplicate","description":"动画的播放速度和时间有关，可以设置关键帧。","url":"https://learn.microsoft.com/zh-cn/test"},{"title":"bad","description":"动画的播放速度和时间有关，可以设置关键帧。","url":"https://bad.example/"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(text)});
        }
    }
}
