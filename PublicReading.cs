using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace CreamBear;

internal static class PublicReading
{
    static readonly HttpClient client=new(new HttpClientHandler {
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.All
    }) {Timeout=TimeSpan.FromSeconds(14),MaxResponseContentBufferSize=512*1024};

    public static string Keyword(string term)
    {
        var text=(term??"").Trim();
        if(!Regex.IsMatch(text,@"\A[\p{L}\p{N}\p{M} +#·-]{1,40}\z") || !text.Any(char.IsLetter))
            throw new InvalidDataException("请输入 1～40 字的公开关键词，不要填写网址、账号或隐私信息。");
        return text;
    }

    public static bool Safe(string url)
    {
        if(url.Length>500 || !Uri.TryCreate(url,UriKind.Absolute,out var u) ||
            u.Scheme!="https" || !u.IsDefaultPort || u.UserInfo!="" || u.Fragment!="" || u.Query!="")return false;
        return (u.Host=="zh.wikipedia.org" && Regex.IsMatch(u.AbsolutePath,@"^/wiki/Special:Redirect/page/[1-9][0-9]*$")) ||
            (u.Host=="learn.microsoft.com" && Regex.IsMatch(u.AbsolutePath,@"^/(zh-cn|en-us)/[a-zA-Z0-9_./-]+$"));
    }

    static string Plain(string? value,int max)
    {
        if(string.IsNullOrWhiteSpace(value))return "";
        var s=WebUtility.HtmlDecode(Regex.Replace(value,"<[^>]*>"," ",RegexOptions.NonBacktracking));
        s=Regex.Replace(s,@"[\p{C}\s]+"," ",RegexOptions.NonBacktracking).Trim();
        if(s.Length<=max)return s;
        var end=s.LastIndexOfAny(['。','！','？'],max-1);
        if(end>=max/3)return s[..(end+1)];
        return s[..(char.IsHighSurrogate(s[max-1])?max-1:max)]+"…";
    }

    static async Task<List<Reference>> Fetch(HttpClient http,string term,bool wiki,CancellationToken ct)
    {
        var query=Uri.EscapeDataString(term);
        var uri=wiki?
            "https://zh.wikipedia.org/w/api.php?action=query&format=json&formatversion=2&generator=search&gsrlimit=5&prop=extracts&exintro=1&explaintext=1&exchars=350&exlimit=5&variant=zh-hans&gsrsearch="+query:
            "https://learn.microsoft.com/api/search?locale=zh-cn&$top=6&search="+query;
        try
        {
            using var req=new HttpRequestMessage(HttpMethod.Get,uri);
            req.Headers.UserAgent.ParseAdd("CreamBearDesktop/1.1 (https://github.com/Nero-os/CreamBearDesktop)");
            using var res=await http.SendAsync(req,ct).ConfigureAwait(false);
            if(!res.IsSuccessStatusCode)return [];
            using var doc=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
            var root=doc.RootElement;
            var pages=wiki?root.GetProperty("query").GetProperty("pages"):root.GetProperty("results");
            var output=new List<Reference>();
            foreach(var p in pages.EnumerateArray().Take(6))
            {
                if(!p.TryGetProperty("title",out var title) || !p.TryGetProperty(wiki?"extract":"description",out var body))continue;
                string url=wiki?"https://zh.wikipedia.org/wiki/Special:Redirect/page/"+p.GetProperty("pageid").GetInt64():
                    (p.GetProperty("url").GetString()??"").Split('?','#')[0];
                var heading=Plain(title.GetString(),75);
                var text=Plain(body.GetString(),500);
                var hit=text.IndexOf(term,StringComparison.OrdinalIgnoreCase);
                var start=hit>80?Math.Max(0,text.LastIndexOf('。',hit)+1):0;
                if(hit-start>80)start=hit-50;
                if(start<text.Length && char.IsLowSurrogate(text[start]))start++;
                var excerpt=(start>0?"…":"")+Plain(text[start..],150);
                if(!heading.Contains(term,StringComparison.OrdinalIgnoreCase) &&
                    !excerpt.Contains(term,StringComparison.OrdinalIgnoreCase))continue;
                if(Safe(url) && heading!="" && excerpt.Length>=12)output.Add(new(heading,url,excerpt));
            }
            return output;
        }
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException or
            JsonException or InvalidOperationException or KeyNotFoundException or FormatException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            return [];
        }
    }

    static readonly string[] Concepts=["动画","关键帧","插值","帧率","运动","曲线","时间","速度","物理","交互","声音","颜色","对比度","明度","光线",
        "空间","透视","像素","图像","视觉","人工智能","机器学习","神经网络","向量","检索","模型","数据","训练","游戏","反馈","设计"];
    public static bool CanFollow(string word)=>Concepts.Contains(word);

    // A clue is a literal overlap, never an inference of agreement between articles.
    public static string[] Clues(string term,List<Reference> sources)
    {
        var titles=sources.Select(s=>s.Title.Split(['（','(','·','|','-',' '])[0].Trim());
        return Concepts.Concat(titles)
            .Where(x=>x.Length is >=2 and <=16 && x.All(char.IsLetterOrDigit) && x.Any(char.IsLetter)
                && !term.Contains(x,StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(x=>(Word:x,Hits:sources.Count(r=>(r.Title+" "+r.Excerpt).Contains(x,StringComparison.OrdinalIgnoreCase))))
            .Where(x=>x.Hits>=2).OrderByDescending(x=>x.Hits).ThenByDescending(x=>x.Word.Length)
            .Select(x=>x.Word).Take(3).ToArray();
    }

    public static async Task<List<Reference>> Search(string term,CancellationToken ct,HttpClient? http=null)
    {
        ct.ThrowIfCancellationRequested();
        var query=Keyword(term);
        http??=client;
        var sources=await Task.WhenAll(Fetch(http,query,true,ct),Fetch(http,query,false,ct)).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        // Prefer direct matches, keeping a result from each source when possible.
        var ranked=sources.Select(group=>group.OrderByDescending(r=>r.Title.Contains(term,StringComparison.OrdinalIgnoreCase)?2:
            r.Excerpt.Contains(term,StringComparison.OrdinalIgnoreCase)?1:0).ToArray()).ToArray();
        return ranked.SelectMany(g=>g.Take(1)).Concat(ranked.SelectMany(g=>g.Skip(1)))
            .DistinctBy(r=>r.Url).Take(3).ToList();
    }
}
