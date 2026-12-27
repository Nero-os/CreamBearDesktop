namespace CreamBear;

internal record Trail(string Topic,string Term,string Question,string Note,string Try);
internal record Reference(string Title,string Url,string Excerpt);
internal record Discovery(string Id,DateTimeOffset At,Trail Trail,string Reason,List<Reference> Sources,
    bool Online,bool Star=false,string Parent="",string[]? Clues=null);
internal record CuriosityChange(string Action,string Id="",string Term="",string[]? Topics=null,
    bool Daily=false,bool Online=false,bool UseTags=false,int Hour=10);

internal record Curiosity
{
    public bool Daily {get;init;}=true;
    public bool Online {get;init;}
    public bool UseTags {get;init;}
    public int Hour {get;init;}=10;
    public string[] Topics {get;init;}=[..Areas];
    public List<Discovery> Findings {get;init;}=[];
    public DateOnly LastDaily {get;init;}
    public DateOnly BudgetDay {get;init;}
    public int Attempts {get;init;}
    public const int Limit=6;
    public static readonly string[] Areas=["桌宠动画","游戏设计","绘画","人工智能"];

    // Only curated terms can be selected by the background job. Prompts, diary
    // text and untrusted search results never become automatic search strings.
    static readonly Trail[] Library=[
        new("桌宠动画","关键帧","同样是点头，为什么有的动作像在认真听？","关键帧标出动作的几个关键姿势。即使起点和终点不变，在最低处多停一会儿，动作的节奏也会变。","做两个点头版本，只让第二版在最低处多停 100 毫秒，看看哪一版更像在回应。"),
        new("桌宠动画","缓动函数","小熊抬头时，怎样才不会突然刹住？","缓动函数把时间进度映射到动作进度。接近终点时让每一帧移动的距离逐渐变小，就能表现减速。","保持总时长不变，让一次抬头匀速，另一次在最后三分之一减速。"),
        new("桌宠动画","动画十二原则","脑袋停了，耳朵为什么还会动一下？","跟随动作让不同部位错开停止的时间。耳尖可以在头部停稳后继续走一小段，再回到静止姿态。","把耳尖的最高点推迟两帧，观察耳根有没有脱离头部。"),
        new("桌宠动画","视差","平面的窗景怎样看起来有远近？","从移动的视点看，近处物体的位置变化往往比远处明显。分层移动的背景能利用这种差别表现空间。","把窗框、树和云分成三层，拖动画面时让云移动得最慢。"),
        new("游戏设计","关卡设计","怎样让玩家自己发现跳跃的用法？","在安全区域安排一个需要跳过的小台阶，玩家就有机会在失败代价很低的地方练习。","拿掉跳跃教程里的文字，请第一次玩的朋友说说他准备怎么过。"),
        new("游戏设计","心流","同一关为什么会从紧张变成无聊？","挑战和熟练程度的关系会变化。固定难度的操作在玩家熟悉之后，可能很少再需要集中注意力。","比较第一次和第五次过关的用时，再问哪一段最想跳过。"),
        new("游戏设计","游戏机制","一条规则能改变探索路线吗？","移动成本会改变路线的吸引力。短路需要消耗体力，长路可以收集补给，两条路就有了不同的用途。","画两条等长的路，只改变沿途的奖励，观察选择会不会改变。"),
        new("游戏设计","音效","闭上眼也能分辨游戏里的成功和失败吗？","短音效可以承担反馈功能。把拾取、放下和操作失败设计成可分辨的声音，有助于减少对画面的依赖。","找三个不带音乐的操作音，打乱顺序试着猜它们各自表示什么。"),
        new("绘画","明度","彩色头像缩小后，怎样保住清楚的轮廓？","明度描述颜色看起来有多亮或多暗。角色和背景色相不同，但明度靠得太近时，小图里的边界仍可能模糊。","把头像缩到 48 像素并转成灰度，先检查耳朵和背景的分界。"),
        new("绘画","负空间","只看两只爪子之间的空白，能看出姿势吗？","物体之间的空白也能形成清晰的形状。画出这部分的轮廓，可以帮助检查肢体间距和遮挡关系。","把爪子之间的空白涂成单色，看看它更接近三角形还是月牙。"),
        new("绘画","透视法","地砖怎样把目光引向远处的小熊？","在一点透视里，沿纵深方向的平行线会向同一消失点汇聚。地砖边线可以成为引导目光的线索。","把消失点从小熊身后移到旁边，比较第一眼看到的地方。"),
        new("绘画","色彩对比","同一块奶油色，为什么一会儿暖一会儿冷？","相邻颜色会影响我们对颜色的感受。完全相同的色块放在不同的背景上，看起来也可能有差异。","复制同一个奶油色方块，分别放在浅蓝和橘色背景上并排看。"),
        new("人工智能","检索增强生成","回答问题时，怎样把依据一起找回来？","检索增强生成先从资料库找相关片段，再把它们作为回答时的参考。检索到的内容还需要检查是否真的支持结论。","给一段回答逐句标注资料出处，圈出找不到依据的那一句。"),
        new("人工智能","过拟合","为什么练习题全做对了，换个问法就答错？","模型可能学到练习样本中特有的细节。用没有参与训练的样本测试，可以帮助观察它能否处理新情况。","给一个意图写五种不同说法，留两种到最后再测。"),
        new("人工智能","余弦相似性","两个长度不同的句子怎样比较相似程度？","把句子表示成非零向量后，可以比较两个向量方向的接近程度。结果还取决于向量怎样表示句意。","把一句问候、一句改写和一句无关的话放在一起，先猜哪两句最近。"),
        new("人工智能","推荐系统","总是推荐我喜欢的东西，还能遇见新爱好吗？","推荐系统可以在熟悉的选项和信息较少的新选项之间分配机会。偶尔尝试新主题能收集新的反馈。","每五次推荐留一次给陌生方向，记下哪些意外收获值得继续。")
    ];

    static string Area(string tag)=>tag switch {
        "Live2D" or "动画" or "桌宠"=>"桌宠动画","绘画" or "设计" or "摄影"=>"绘画",
        "游戏" or "音乐"=>"游戏设计","Codex" or "MCP" or "OpenClaw" or "Hermes" or "记忆"=>"人工智能",_=>""};

    public bool Due(DateTimeOffset now)=>Daily && now.Hour>=Hour && LastDaily<DateOnly.FromDateTime(now.Date);
    public int Remaining(DateOnly day)=>day>BudgetDay ? Limit : Math.Max(0,Limit-Attempts);

    // Alternate a new direction with a question derived from actual reading.
    // Never promote free search text or arbitrary article titles to background traffic.
    public (Trail Trail,Discovery Parent)? FollowUp(DateOnly day)
    {
        if(!Daily || !Online || Remaining(day)==0 || Findings.FirstOrDefault()?.Parent.Length>0)return null;
        foreach(var source in Findings.Take(8).Where(x=>Topics.Contains(x.Trail.Topic) && x.Sources.Count>=2)
                    .OrderByDescending(x=>x.Star))
        {
            var word=source.Clues?.FirstOrDefault(w=>PublicReading.CanFollow(w) && !Findings.Any(x=>x.Trail.Term==w));
            if(word!=null)
                return (new(source.Trail.Topic,word,$"为什么读「{source.Trail.Term}」时总会碰到「{word}」？","",
                    $"对照前后两次的资料，找一个同时用到「{source.Trail.Term}」和「{word}」的例子。"),source);
        }
        return null;
    }

    public (Trail Trail,string Reason) Next(GrowthBook growth,DateOnly day,string topic="")
    {
        var candidates=Library.Where(x=>Topics.Contains(x.Topic) && (topic==""||x.Topic==topic)).ToArray();
        if(candidates.Length==0)throw new InvalidDataException("请先选择一个兴趣方向。");
        var recent=UseTags ? growth.Days.Where(p=>p.Key<=day && p.Key>day.AddDays(-14))
            .SelectMany(p=>p.Value).SelectMany(e=>e.Topics).Select(Area).ToList() : [];
        var fresh=candidates.Where(t=>Findings.All(f=>f.Trail.Term!=t.Term)).ToArray();
        if(fresh.Length==0)
        {
            var oldest=candidates.MaxBy(t=>Findings.FindIndex(f=>f.Trail.Term==t.Term))!;
            return (oldest,"这个方向的问题都看过了，回头复习最久没碰的一个。");
        }
        int Likes(string t)=>Findings.Count(f=>f.Star && f.Trail.Topic==t);
        int Score(string t)=>Math.Min(4,Likes(t)*2)+Math.Min(3,recent.Count(a=>a==t))
            -Findings.Take(4).Count(f=>f.Trail.Topic==t)*2;
        var pick=fresh.OrderByDescending(t=>Score(t.Topic)).First();
        var reason=topic!=""?"沿着你选的方向再走一步。":
            Likes(pick.Topic)>0?"你收藏过这个方向的发现。":
            recent.Contains(pick.Topic)?"最近两周的手账里有相关主题。":"换个角度，试试还没探索过的问题。";
        return (pick,reason);
    }

    public Curiosity Reserve(DateOnly day,bool daily,bool online)
    {
        if(online && Remaining(day)==0)throw new InvalidDataException("今天的联网次数已用完，明天再查吧。");
        return this with {LastDaily=daily?day:LastDaily,
            BudgetDay=online && day>BudgetDay?day:BudgetDay,Attempts=online?Limit-Remaining(day)+1:Attempts};
    }

    public Curiosity Record(Trail trail,string reason,DateTimeOffset now,List<Reference> sources,bool online,string parent="")
    {
        var clues=PublicReading.Clues(trail.Term,sources);
        var entry=new Discovery(Guid.NewGuid().ToString("N"),now,trail,reason,sources,online,Parent:parent,Clues:clues);
        var list=new List<Discovery>{entry};
        list.AddRange(Findings);
        if(list.Count>150)list.RemoveAt(list.FindLastIndex(f=>!f.Star));
        return this with {Findings=list};
    }

    public Curiosity Edit(CuriosityChange c)
    {
        if(c.Action=="settings")
        {
            if(c.Hour is <0 or >23 || c.Topics is not {Length:>=1 and <=4} topics ||
                topics.Distinct().Count()!=topics.Length || !topics.All(Areas.Contains))
                throw new InvalidDataException("请检查时间和兴趣方向。");
            return this with {Topics=topics,Daily=c.Daily,Online=c.Online,UseTags=c.UseTags,Hour=c.Hour};
        }
        if(c.Action=="clear")return this with {Findings=[]};
        var item=Findings.FirstOrDefault(f=>f.Id==c.Id)??throw new InvalidDataException("记录已变化，请重新打开。");
        if(c.Action=="delete")return this with {Findings=Findings.Where(f=>f!=item).ToList()};
        if(c.Action!="star")throw new InvalidDataException("未知的探索操作。");
        if(!item.Star && Findings.Count(f=>f.Star)>=100)throw new InvalidDataException("最多收藏 100 条，请先整理收藏。");
        return this with {Findings=Findings.Select(f=>f==item?f with {Star=!f.Star}:f).ToList()};
    }
}
