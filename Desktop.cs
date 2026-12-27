using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;
using System.Net.Http;

namespace CreamBear;

internal sealed partial class Desktop : Window
{
    readonly WebView2CompositionControl browser = new() { DefaultBackgroundColor = System.Drawing.Color.Transparent };
    readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CreamBearDesktop");
    readonly CodexWatch codex = new(Environment.GetEnvironmentVariable("CODEX_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"));
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(12) };
    readonly DispatcherTimer presenceTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    readonly Companion companion = new();
    bool hiddenForApp;
    string alertPage="tasks";
    string? attachmentPermission;
    readonly Forms.NotifyIcon tray = new();
    readonly string? preview;
    readonly LoginShortcut startup;
    Profile profile = new();
    readonly Voice voice;
    Attachment? attachment;
    readonly Pairing pair;
    readonly CancellationTokenSource lifetime = new();
    DateTimeOffset nextPush;
    string lastState = "";
    bool pushing, memoryBusy, routineBusy;
    string FileName => Path.Combine(root, "user.dat");
    bool pet, scanning, closed;
    Rect bounds;
    Point? petPosition;
    bool perched;
    PetRoute? route;
    readonly System.Diagnostics.Stopwatch walkTime=new();
    CancellationTokenSource? sending, exploring;
    Dictionary<string,Activity> previous = new();
    DateTimeOffset? lastPoll;
    const string Origin = "https://creambear.local/";
    CoreWebView2 Core => browser.CoreWebView2;

    [STAThread]
    static void Main(string[] args)
    {
        var preview = args.Contains("--preview") ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","preview")) : null;
        using var mutex = new Mutex(true, @"Local\CreamBearDesktop.Main", out var first);
        if (!first && preview == null)
        {
            if(!args.Contains("--startup"))MessageBox.Show("奶油小熊已在运行，请从任务栏或托盘打开。");
            return;
        }
        var app = new Application();
        app.Run(new Desktop(preview));
    }

    Desktop(string? preview)
    {
        this.preview = preview;
        voice=new Voice(Post,Dispatcher);
        Deactivated+=(_,_)=>{
            voice.Stop();
            if(browser.CoreWebView2!=null)Post(new {type="micOff"});
        };
        Title = "奶油小熊";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = Math.Min(1110, SystemParameters.WorkArea.Width - 24);
        Height = Math.Min(730, SystemParameters.WorkArea.Height - 24);
        Content = browser;
        if (preview != null)
        {
            root = preview;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -5000; Top = 0;
        }
        startup=new(preview==null ? Environment.GetFolderPath(Environment.SpecialFolder.Startup)
            : Directory.CreateDirectory(Path.Combine(root,"startup-test")).FullName,Environment.ProcessPath!);
        pair = new Pairing(root);
        Loaded += Start;
        Closed += (_,_) => {
            StopWalk();
            closed = true; lifetime.Cancel(); timer.Stop(); presenceTimer.Stop(); sending?.Cancel(); tray.Dispose(); browser.Dispose();
            voice.Stop();
        };
        PreviewKeyDown += (_,e) => { if (pet && e.Key == Key.Escape) TogglePet(); };
        timer.Tick += async (_,_) => { MindTick(); DailyDiscovery(); await Scan(); };
        presenceTimer.Tick += (_,_) => UpdateCompanion();
    }

    async void Start(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(root);
            if (preview == null)
            {
                profile = Profile.Load(FileName);
                tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
                tray.Text = "奶油小熊";
                tray.ContextMenuStrip = new Forms.ContextMenuStrip();
                tray.ContextMenuStrip.Items.Add("打开奶油小熊",null,(_,_) => Restore());
                tray.ContextMenuStrip.Items.Add("切换桌宠",null,(_,_) => TogglePet());
                tray.ContextMenuStrip.Items.Add("打开陪伴中心",null,(_,_) => { Restore(); Post(new {type="navigate",tab="companion"}); });
                tray.ContextMenuStrip.Items.Add("专注 25 分钟",null,(_,_) => SetFocus(25));
                tray.ContextMenuStrip.Items.Add("结束手动专注",null,(_,_) => SetFocus(0));
                tray.ContextMenuStrip.Items.Add("退出",null,(_,_) => Close());
                tray.DoubleClick += (_,_) => Restore();
                tray.BalloonTipClicked += (_,_) => { Restore(); Post(new {type="navigate", tab=alertPage}); };
                tray.Visible = true;
            }
            var env = await CoreWebView2Environment.CreateAsync(null,Path.Combine(root,"WebView"));
            await browser.EnsureCoreWebView2Async(env);
            Core.Settings.AreDefaultContextMenusEnabled = false;
            Core.Settings.AreDevToolsEnabled = false;
            Core.Settings.IsZoomControlEnabled = false;
            Core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            Core.Settings.IsPasswordAutosaveEnabled = false;
            Core.Settings.IsGeneralAutofillEnabled = false;
            Core.Settings.IsStatusBarEnabled = false;
            Core.NavigationStarting += (_, ev) => ev.Cancel = ev.Uri != Origin + "index.html";
            Core.NewWindowRequested += (_, ev) => ev.Handled = true;
            Core.PermissionRequested += (_, ev) => ev.State = CoreWebView2PermissionState.Deny;
            Core.SetVirtualHostNameToFolderMapping("creambear.local",Path.Combine(AppContext.BaseDirectory,"web"),
                CoreWebView2HostResourceAccessKind.Deny);
            Core.WebMessageReceived += Receive;
            LoadLooks();
            Core.ProcessFailed+=(_,_)=>voice.Stop();
            Core.Navigate(Origin + "index.html");
        }
        catch (Exception ex)
        {
            if (preview == null) MessageBox.Show("奶油小熊启动失败，请检查本机数据及 WebView2 运行时。\n" + ex.Message);
            else File.WriteAllText(Path.Combine(root,"error.log"),ex.ToString());
            Close();
        }
    }

    void Post(object value)
    {
        if (!closed && browser.CoreWebView2 != null)
            Core.PostWebMessageAsJson(JsonSerializer.Serialize(value,JsonSerializerOptions.Web));
    }

    void Restore()
    {
        if (pet) TogglePet();
        WindowState = WindowState.Normal; Show(); Activate();
    }

    void TogglePet()
    {
        StopWalk();
        if(hiddenForApp){hiddenForApp=false;Show();}
        WindowState = WindowState.Normal;
        if (!pet)
        {
            bounds = new Rect(Left,Top,Width,Height);
            var area=WorkArea();
            Width = 245; Height = 368;
            Left = preview != null ? -5000 : petPosition?.X ?? area.Right - Width - 28;
            Top = petPosition?.Y ?? area.Bottom - Height;
            PlacePet();
        }
        else
        {
            petPosition = new(Left,perched ? Top+Height-368 : Top);
            perched=false;
            Left = bounds.X; Top = bounds.Y; Width = bounds.Width; Height = bounds.Height;
        }
        pet = !pet;
        Topmost = pet;
        Post(new {type="pet", pet});
        if(preview==null)UpdateCompanion(force:true);
    }

    Rect WorkArea()
    {
        var screen=Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        var a=screen.WorkingArea;
        var origin=PointFromScreen(new Point(a.Left,a.Top));
        var end=PointFromScreen(new Point(a.Right,a.Bottom));
        return new(Left+origin.X,Top+origin.Y,end.X-origin.X,end.Y-origin.Y);
    }

    void PlacePet(bool snap=false,bool bottom=false)
    {
        if(preview!=null)return;
        var a=WorkArea();
        double right=Math.Max(a.Left,a.Right-Width),floor=Math.Max(a.Top,a.Bottom-Height);
        Left=Math.Clamp(Left,a.Left,right);
        Top=bottom || perched ? floor : Math.Clamp(Top,a.Top,floor);
        if(!snap)return;
        if(Left-a.Left<32)Left=a.Left;
        else if(right-Left<32)Left=right;
        if(floor-Top<36)Top=floor;
    }

    void StopWalk()
    {
        if(route==null)return;
        CompositionTarget.Rendering-=WalkFrame;
        route=null;
        walkTime.Stop();
        Post(new {type="walk",walking=false});
    }

    void BeginWalk(bool automatic)
    {
        if(!pet || hiddenForApp || perched || route!=null || WindowState!=WindowState.Normal ||
            (automatic && companion.Status.Quiet) ||
            (automatic && (!profile.PetRoam || !profile.PetIdle || IsMouseOver)))return;
        var a=preview==null?WorkArea():new Rect(-5010,Top,800,Height);
        if(automatic && Math.Abs(a.Bottom-Height-Top)>30)return;
        PlacePet(bottom:true);
        route=PetRoute.Plan(Left,a.Left,a.Right-Width,Random.Shared.Next(2)==0?-1:1,Random.Shared.Next(7,13));
        if(route==null)return;
        walkTime.Restart();
        CompositionTarget.Rendering+=WalkFrame;
    }

    void WalkFrame(object? sender,EventArgs args)
    {
        if(route==null)return;
        if(!pet || WindowState!=WindowState.Normal){StopWalk();return;}
        var step=route.Step(walkTime.Elapsed.TotalSeconds);
        Left=route.LeftAt(step);
        Post(new {type="walk",walking=true,step,dir=route.Direction});
        if(step>=route.Steps)StopWalk();
    }

    void Sync() => Post(new {type="config", profile.Cloud.Url,profile.Cloud.Agent,profile.Cloud.Provider,profile.Cloud.Ssh,profile.Monitor,
        profile.Companion,
        profile.Notify,profile.Project,profile.Watch,profile.ShareProgress,profile.WeixinAlerts,profile.DailyBrief,
        profile.PetIdle,profile.PetGaze,profile.PetRoutine,profile.PetRoam,profile.Weather,
        canPair=pair.Available || preview!=null});

    void SetFocus(int minutes)
    {
        companion.Focus(DateTimeOffset.Now,minutes);
        UpdateCompanion(force:true);
    }

    void ShowReminder(string title,string text,string page,string? brief=null)
    {
        if(preview!=null || closed)return;
        alertPage=page;
        tray.ShowBalloonTip(5000,title,text,Forms.ToolTipIcon.Info);
        Post(new {type="alert",text=brief??text});
    }

    void Inbox() => Post(new {type="inbox",companion.Deferred,items=companion.Inbox});

    void UpdateCompanion(bool force=false, Presence? demo=null)
    {
        if(closed)return;
        var previousStatus=companion.Status;
        var sample=preview!=null ? demo??new Presence() : WindowsPresence.Read(profile.Companion);
        bool rest=companion.Tick(profile.Companion,sample,DateTimeOffset.Now);
        var status=companion.Status;
        if(status.Quiet && route!=null)StopWalk();
        if(pet && status.Tuck!=hiddenForApp)
        {
            hiddenForApp=status.Tuck;
            if(hiddenForApp)Hide();
            else
            {
                ShowActivated=false;
                Show();
                ShowActivated=preview==null;
            }
        }
        if(force || status!=previousStatus)Post(new {type="presence",status});
        var count=companion.TakeDigest();
        if(count>0)
        {
            Inbox();
            ShowReminder("奶油小熊 · 陪伴",$"刚才有 {count} 条 Codex 动态，点这里查看汇总。","companion");
        }
        else if(rest)ShowReminder("奶油小熊 · 休息一下","陪你忙了一阵，伸个懒腰、看看远处吧。","companion");
        else if(!status.Quiet && !force && preview==null)
        {
            if(previousStatus.FocusMinutes>0 && status.FocusMinutes==0)
                Post(new {type="greeting",text="专注结束啦，伸个懒腰吧。",act="stretch"});
            else if(previousStatus.IdleMinutes>=5 && status.IdleMinutes==0)
                Post(new {type="greeting",text="欢迎回来，我还在这儿。",act="smile"});
        }
    }

    void UpdateOptions(CompanionOptions options)
    {
        options.Validate();
        var old=profile.Companion;
        profile.Companion=options;
        try {profile.Save(FileName);}
        catch {profile.Companion=old;throw;}
        if(!options.Mic){voice.Stop();Post(new {type="micOff"});}
        if(attachmentPermission!=null && !options.Allows(attachmentPermission))
        {
            attachment=null;attachmentPermission=null;
            Post(new {type="discardAttachment"});
        }
        Sync();
        UpdateCompanion(force:true);
    }

    async Task Deliver(string kind,object? counts=null)
    {
        if (closed || preview!=null || profile.Cloud.Provider!="paired")return;
        try
        {
            await pair.Deliver(kind,Guid.NewGuid().ToString("N"),counts,lifetime.Token);
            Post(new {type="delivery",test=kind=="test",text=$"{DateTime.Now:HH:mm:ss} · Hermes 已提交微信消息"});
        }
        catch(Exception ex)
        {
            var message=ex is InvalidDataException ? ex.Message : "微信发送未确认，请检查网络和服务。";
            Post(new {type="delivery",test=kind=="test",text=message});
        }
    }

    void Brief(List<Activity> rows)
    {
        var now=DateTime.Now;
        var day=now.ToString("yyyy-MM-dd");
        if(!profile.Monitor || !profile.DailyBrief || profile.Cloud.Provider!="paired" ||
            now.Hour<20 || profile.LastBriefDay==day)return;
        var counts=WatchReport.Digest(rows,now);
        if(counts==null)return;
        profile.LastBriefDay=day;
        profile.Save(FileName);
        _=Deliver("daily",counts);
    }

    async Task Share(List<Activity> rows)
    {
        if (pushing || profile.Cloud.Provider!="paired" || !profile.ShareProgress || closed) return;
        var row = profile.Watch == "" ? rows.FirstOrDefault() : rows.Find(r=>r.Id==profile.Watch);
        var now = DateTimeOffset.UtcNow;
        string state = profile.Monitor ? row?.State ?? "empty" : "paused";
        if (nextPush>now && state==lastState) return;
        if (state=="paused" && state==lastState && nextPush==DateTimeOffset.MaxValue) return;
        pushing=true;
        lastState=state;
        try
        {
            await pair.Request(Pairing.Snapshot(row,profile.Monitor),lifetime.Token);
            nextPush=state=="paused" ? DateTimeOffset.MaxValue : now.AddSeconds(55);
            Post(new {type="shared",text=state=="paused"?"已暂停":$"最近同步 {DateTime.Now:HH:mm:ss}"});
        }
        catch
        {
            nextPush=now.AddSeconds(45);
            Post(new {type="shared",text="同步暂不可用，稍后自动重试"});
        }
        finally { pushing=false; }
    }

    async Task Scan()
    {
        if (scanning || closed || preview != null) return;
        var project = profile.Project;
        scanning = true;
        try
        {
            var pollTime = DateTimeOffset.UtcNow;
            var rows = profile.Monitor ? await Task.Run(() => codex.Read(project,pollTime)) : [];
            if (closed || project != profile.Project) return;
            if (!profile.Monitor) rows = [];
            if(profile.Notify)UpdateCompanion();
            bool changed=false;
            foreach (var r in rows)
            {
                if (profile.Watch!="" && profile.Watch!=r.Id) continue;
                foreach(var state in WatchReport.Alerts(r,previous.GetValueOrDefault(r.Id),lastPoll))
                {
                    if(profile.WeixinAlerts)_=Deliver(state);
                    if(!profile.Notify)continue;
                    var note=state switch {
                        "complete"=>"本轮已结束","stopped"=>"本轮中断","error"=>"本轮报错",
                        "waiting"=>"可能有待回复的问题",_=>"已 10 分钟没有新记录"
                    };
                    companion.Remember(DateTimeOffset.Now,r.Title,note);
                    changed=true;
                    if(!companion.Status.Quiet)ShowReminder("奶油小熊 · Codex",r.Title + " · " + note,"tasks",note);
                }
            }
            lastPoll = profile.Monitor ? pollTime : null;
            if(changed)Inbox();
            previous = rows.ToDictionary(r => r.Id);
            Post(new {type="tasks",rows});
            _ = Share(rows);
            Brief(rows);
            var observed=profile.Growth.Observe(rows,DateTimeOffset.Now);
            if(observed!=profile.Growth)
            {
                try { SaveGrowth(observed); }
                catch { Post(new {type="notice",text="无法保存小熊日记，请检查本机存储。"}); }
            }
        }
        catch { Post(new {type="notice",text="无法读取本地 Codex 记录。"}); }
        finally { scanning = false; }
    }

    void ShowDiscovery(string notice="",string operation="")
    {
        var state=profile.Curiosity;
        var day=DateOnly.FromDateTime(DateTime.Today);
        var next=state.Next(profile.Growth,day);
        var link=state.FollowUp(day);
        Post(new {type="exploration",state,next=next.Trail,reason=next.Reason,areas=Curiosity.Areas,
            linked=link?.Trail,from=link?.Parent.Id,
            remaining=state.Remaining(day),busy=exploring!=null,notice,operation});
    }

    void SaveDiscovery(Curiosity value)
    {
        var before=profile.Curiosity;
        profile.Curiosity=value;
        try {profile.Save(FileName);}
        catch {profile.Curiosity=before;throw;}
    }

    DateTimeOffset retryDiscovery;
    async void DailyDiscovery()
    {
        var now=DateTimeOffset.Now;
        if(closed || preview!=null || exploring!=null || now<retryDiscovery || !profile.Curiosity.Due(now))return;
        try {await Explore(new("daily"));}
        catch
        {
            retryDiscovery=now.AddMinutes(15);
            if(!closed)ShowDiscovery("今天的探索未能保存，请检查本机存储。");
        }
    }

    async Task Explore(CuriosityChange change)
    {
        var state=profile.Curiosity;
        if(change.Action=="list"){ShowDiscovery();return;}
        if(change.Action=="cancel"){exploring?.Cancel();return;}
        if(change.Action=="open")
        {
            var page=state.Findings.FirstOrDefault(f=>f.Id==change.Id)?.Sources.FirstOrDefault(r=>r.Url==change.Term);
            if(preview==null && page!=null && PublicReading.Safe(page.Url))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page.Url){UseShellExecute=true});
            return;
        }
        if(exploring!=null)throw new InvalidDataException("请先停止当前探索。");
        if(change.Action is not ("daily" or "read" or "search" or "follow"))
        {
            SaveDiscovery(state.Edit(change));
            ShowDiscovery(operation:change.Action);
            return;
        }
        var now=DateTimeOffset.Now;
        var day=DateOnly.FromDateTime(now.Date);
        var daily=change.Action=="daily";
        if(daily && (!state.Due(now) || preview!=null))return;
        var online=daily ? state.Online && state.Remaining(day)>0 : change.Action=="search";
        if(preview!=null && online)throw new InvalidDataException("预览模式不会联网。");
        var parent=state.Findings.FirstOrDefault(f=>f.Id==change.Id);
        var (trail,reason)=state.Next(profile.Growth,day,change.Action=="follow"?parent?.Trail.Topic??"":"");
        var fallback=(trail,reason);
        if(daily && state.FollowUp(day) is {} link)
        {
            parent=link.Parent;trail=link.Trail;reason="上次有多篇资料提到这个词，我想再查一查。";
        }
        if(change.Action=="follow" && parent==null)throw new InvalidDataException("请重新选择一条发现。");
        if(online && !daily)
        {
            var term=PublicReading.Keyword(change.Term);
            if(parent!=null && term==parent.Trail.Term)trail=parent.Trail;
            else if(term!=trail.Term)
                trail=new("自由探索",term,$"「{term}」有哪些值得追问的线索？","","");
            reason=parent==null?"你给了我一个新关键词。":"从「"+parent.Trail.Term+"」继续追问。";
        }
        // Reserve before I/O so shutdown, cancellation and failures can't multiply traffic.
        state=state.Reserve(day,daily,online);
        if(daily || online)SaveDiscovery(state);
        using var token=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        exploring=token;
        var notice="";
        try
        {
            if(online)ShowDiscovery("正在查阅中文维基百科和 Microsoft Learn…");
            List<Reference> sources=online?await PublicReading.Search(trail.Term,token.Token):[];
            token.Token.ThrowIfCancellationRequested();
            if(online && sources.Count==0)
            {
                if(!daily){notice="没有读到可用资料。请检查网络或换个关键词，未生成发现。";return;}
                (trail,reason)=fallback;parent=null;
                notice="没有读到在线资料，今天先看离线笔记。";
            }
            SaveDiscovery(state.Record(trail,reason,now,sources,online,parent?.Id??""));
            Think("read");
        }
        catch(OperationCanceledException){notice="已停止探索。";}
        finally
        {
            exploring=null;
            if(!closed)ShowDiscovery(notice,change.Action);
        }
    }

    bool mindResting;
    DateTimeOffset nextThoughtCheck;
    void ShowMind(string action="")
    {
        var mind=profile.Mind;
        Post(new {type="mind",mind,action,mood=mind.Mood(mindResting),wishText=mind.WishText(),
            trait=mind.Trait(),chats=profile.Growth.Chats,
            canReflect=!mindResting && mind.CanReflect(DateTimeOffset.Now,profile.Growth.Chats)});
    }

    void MindTick()
    {
        var now=DateTimeOffset.Now;
        if(closed || profile.Mind.Paused || (now<nextThoughtCheck && nextThoughtCheck-now<=TimeSpan.FromMinutes(5)))return;
        nextThoughtCheck=now.AddMinutes(5);
        Think("tick");
    }

    void Think(string action)
    {
        if(action=="sleep")mindResting=true;
        if(action=="wake")mindResting=false;
        var before=profile.Mind;
        var next=before.Advance(action,DateTimeOffset.Now,mindResting,profile.Growth.Chats);
        profile.Mind=next;
        // Meter refreshes need no disk write. Save new thoughts and explicit changes.
        if(next!=before && (action!="tick" || next.Thoughts!=before.Thoughts))
        {
            try {profile.Save(FileName);}
            catch
            {
                profile.Mind=before;
                ShowMind();
                Post(new {type="alert",text="这次心声未能保存，请检查本机存储空间。"});
                return;
            }
        }
        ShowMind(action);
    }

    void ShowGrowth()=>Post(new {type="growth",book=profile.Growth});

    void SaveGrowth(GrowthBook book)
    {
        var old=profile.Growth;
        profile.Growth=book;
        try {profile.Save(FileName);}
        catch {profile.Growth=old;throw;}
        if(book!=old)ShowGrowth();
    }

    void StartupState(bool? change=null)
    {
        string error="";
        bool enabled=false,otherVersion=false,available=false;
        try
        {
            if(change.HasValue)startup.Set(change.Value);
        }
        catch(Exception ex)
        {
            error=ex is InvalidDataException ? ex.Message : "保存失败，请检查 Windows 启动文件夹权限。";
        }
        try
        {
            (enabled,otherVersion)=startup.Read();
            available=true;
            if(change.HasValue && (change!=enabled || otherVersion) && error=="")
                error="未能应用开机自启设置，请重试。";
        }
        catch(Exception ex)
        {
            error=ex is InvalidDataException ? ex.Message : "无法读取开机自启设置，请检查 Windows 启动文件夹。";
        }
        Post(new {type="startup",enabled,otherVersion,available,error,changed=change.HasValue});
    }

    async void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs ev)
    {
        if (ev.Source != Origin + "index.html") return;
        using var doc = JsonDocument.Parse(ev.WebMessageAsJson);
        var msg = doc.RootElement;
        string Get(string k) => msg.TryGetProperty(k,out var v) ? v.GetString() ?? "" : "";
        bool Flag(string k) => msg.GetProperty(k).GetBoolean();
        string action = Get("type");
        try
        {
            switch (action)
            {
                case "ready":
                    voice.Stop();
                    attachment=null;attachmentPermission=null;
                    voice.List();
                    Sync();
                    ShowLooks();
                    Post(new {type="init",profile.Journal,profile.History,profile.Memories});
                    ShowGrowth();
                    ShowDiscovery();
                    mindResting=false;
                    ShowMind();
                    UpdateCompanion(force:true);
                    Inbox();
                    if (preview != null) { await Preview(); break; }
                    presenceTimer.Start();
                    timer.Start();
                    MindTick();
                    DailyDiscovery();
                    if (Environment.GetCommandLineArgs().Contains("--pair") && pair.Available &&
                        profile.Cloud.Url=="" && !File.Exists(Path.Combine(root,"pair","activated")))
                    {
                        try {
                            await pair.Request(new {op="probe"},lifetime.Token);
                            profile.Cloud=new("paired://hermes","hermes-agent","","paired");
                            profile.ShareProgress=true;
                            profile.Thread=Guid.NewGuid().ToString("N");
                            profile.Save(FileName); Sync();
                            File.WriteAllText(Path.Combine(root,"pair","activated"),"0.3");
                            Post(new {type="notice",text="已连接腾讯云 Hermes，监工同步已开启"});
                        }
                        catch { Post(new {type="notice",text="配对未完成，请打开设置重新验证。"}); }
                    }
                    await Scan(); break;
                case "companion":
                    UpdateOptions(msg.GetProperty("options").Deserialize<CompanionOptions>(JsonSerializerOptions.Web)
                        ?? throw new InvalidDataException("请检查陪伴设置。"));
                    break;
                case "focus": SetFocus(msg.GetProperty("minutes").GetInt32());break;
                case "clearInbox": companion.Clear();Inbox();break;
                case "min": WindowState = WindowState.Minimized; break;
                case "quit": Close(); break;
                case "drag": if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove(); break;
                case "petDrag":
                    if(!pet)break;
                    StopWalk();
                    try { if(Mouse.LeftButton==MouseButtonState.Pressed)DragMove(); }
                    finally { if(pet)PlacePet(snap:true); Post(new {type="dropped"}); }
                    break;
                case "walk": BeginWalk(Flag("automatic")); break;
                case "halt": StopWalk();break;
                case "perch":
                    if(!pet)break;
                    StopWalk();perched=!perched;Height=perched?168:368;
                    PlacePet(bottom:true);
                    Post(new {type="perch",perched});break;
                case "lifePrefs":
                    profile.PetIdle=Flag("idle");profile.PetRoam=Flag("roam");
                    profile.PetGaze=Flag("gaze");profile.PetRoutine=Flag("routine");
                    profile.Weather=Get("weather") is "rain" or "snow" ? Get("weather") : "clear";
                    if(!profile.PetRoam || !profile.PetIdle)StopWalk();
                    profile.Save(FileName);Sync();break;
                case "pet": TogglePet(); break;
                case "choose":
                    var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "选择 Codex 项目目录" };
                    if (dialog.ShowDialog(this) == true)
                    {
                        companion.Clear();Inbox();
                        profile.Project = dialog.FolderName;
                        profile.Watch = ""; previous.Clear(); lastPoll = null; profile.Save(FileName); Sync(); await Scan();
                    }
                    break;
                case "refresh": await Scan(); break;
                case "watch": profile.Watch = Get("id"); profile.Save(FileName); Sync(); nextPush=default; await Scan(); break;
                case "share":
                    profile.ShareProgress = Flag("enabled") && profile.Cloud.Provider=="paired";
                    profile.Save(FileName); Sync(); nextPush=default; await Scan(); break;
                case "look": await ChangeLook(msg); break;
                case "rig": await SendRig(Get("id"),Get("request")); break;
                case "startup":
                    StartupState(msg.TryGetProperty("enabled",out var enabled) ? enabled.GetBoolean() : null);
                    break;
                case "preferences":
                    if(profile.Monitor!=Flag("monitor"))profile.Growth=profile.Growth with {Since=DateTimeOffset.Now};
                    profile.Notify = Flag("notify"); profile.Monitor = Flag("monitor");
                    if(!profile.Notify || !profile.Monitor){companion.Clear();Inbox();}
                    profile.Save(FileName); Sync(); await Scan(); break;
                case "reports":
                    if(profile.Cloud.Provider!="paired" || preview!=null)break;
                    profile.WeixinAlerts=Flag("alerts");profile.DailyBrief=Flag("daily");
                    profile.Save(FileName); Sync(); break;
                case "testWeixin":
                    await Deliver("test");break;
                case "memory":
                    if (memoryBusy) break;
                    memoryBusy=true;
                    try
                    {
                        bool shared=Flag("shared");
                        var change=(msg.GetProperty("change").Deserialize<MemoryChange>(JsonSerializerOptions.Web)
                            ?? throw new InvalidDataException("缺少记忆操作。")).Validate(shared);
                        List<MemoryNote> items;
                        if (shared)
                        {
                            if (profile.Cloud.Provider!="paired" || preview!=null)
                                throw new InvalidDataException("请先连接已配对的 Hermes。");
                            items=await pair.Memories(change,lifetime.Token);
                            if (profile.Cloud.Provider!="paired") items=[];
                        }
                        else
                        {
                            var before=profile.Memories;
                            items=change.Apply(before);
                            profile.Memories=items;
                            try { profile.Save(FileName); }
                            catch { profile.Memories=before; throw; }
                        }
                        Post(new {type="memory",shared,items,operation=change.Action});
                    }
                    finally { memoryBusy=false; }
                    break;
                case "explore":
                    await Explore(msg.GetProperty("change").Deserialize<CuriosityChange>(JsonSerializerOptions.Web)
                        ?? throw new InvalidDataException("请检查探索设置。"));
                    break;
                case "routine":
                    if(preview!=null || profile.Cloud.Provider!="paired")throw new InvalidDataException("请先连接已配对的 Hermes。");
                    if(routineBusy)throw new InvalidDataException("正在同步生活日程。");
                    routineBusy=true;
                    try
                    {
                        var state=await pair.Routine(msg,lifetime.Token);
                        if(profile.Cloud.Provider!="paired")throw new InvalidDataException("已断开配对。");
                        Post(new {type="routine",state});
                    }
                    finally {routineBusy=false;}
                    break;
                case "mind":
                    var signal=Get("action");
                    if(signal is "pat" or "sleep" or "wake" or "pause" or "resume" or "swap" or "clear" or "reflect")
                        Think(signal);
                    break;
                case "growth":
                    var bookChange=msg.GetProperty("change").Deserialize<GrowthChange>(JsonSerializerOptions.Web);
                    if(bookChange!=null)
                    {
                        var previous=profile.Growth;
                        SaveGrowth(previous.Change(bookChange,DateTimeOffset.Now));
                        if(bookChange.Action=="step" && previous!=profile.Growth)Think("step");
                        if(bookChange.Action=="chats")
                        {
                            if(!profile.Growth.Chats && profile.Mind.Wish=="chat")Think("swap");
                            else ShowMind();
                        }
                    }
                    break;
                case "save":
                    profile.Journal = Get("journal"); profile.History = Get("history");
                    SaveGrowth(profile.Growth.Answer(Get("answered"),Get("prompt"),DateTimeOffset.Now));
                    if(profile.Growth.Chats && Get("answered") is "local" or "cloud")Think("chat");
                    if(msg.TryGetProperty("jotted",out var jot) && jot.ValueKind==JsonValueKind.True)Think("jot");
                    break;
                case "clear":
                    profile.Thread = Guid.NewGuid().ToString("N");
                    profile.History = "[]"; profile.Save(FileName); Post(new {type="clear"}); break;
                case "disconnect":
                    profile.WeixinAlerts=profile.DailyBrief=false;
                    profile.ShareProgress = false;
                    profile.Cloud = new(); profile.Thread = Guid.NewGuid().ToString("N");
                    profile.Save(FileName); Sync(); break;
                case "identity":
                    var keyPicker = new Microsoft.Win32.OpenFileDialog { Title = "选择本机 SSH 私钥（不会上传）", CheckFileExists = true };
                    if (keyPicker.ShowDialog(this) == true) Post(new {type="identity",path=keyPicker.FileName});
                    break;
                case "pair":
                    if (preview!=null || sending!=null) break;
                    var verified = await pair.Request(new {op="probe"},lifetime.Token);
                    if (profile.Cloud.Provider!="paired") profile.Thread=Guid.NewGuid().ToString("N");
                    profile.Cloud = new("paired://hermes","hermes-agent","","paired");
                    profile.ShareProgress = Flag("share");
                    profile.Save(FileName); Sync(); nextPush=default;
                    Post(new {type="connected",text=verified}); await Scan();
                    break;
                case "probe":
                case "connect":
                    SshTarget? target = null;
                    if (Flag("tunnel"))
                    {
                        if (!int.TryParse(Get("port"), out int port) || !int.TryParse(Get("apiPort"), out int apiPort))
                            throw new InvalidDataException("请输入有效端口。");
                        target = new(Get("host"),Get("user"),port,apiPort,Get("identity"));
                    }
                    var cfg = Connection.Validate(Get("url"),Get("agent"),Get("token"),Get("provider"),target,action=="probe");
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
                    {
                        var info = await Gateway.Instance.Request(cfg,"",null,cts.Token);
                        if (action=="probe") { Post(new {type="probed",text=info}); break; }
                        if (cfg.Url != profile.Cloud.Url || cfg.Agent != profile.Cloud.Agent ||
                            cfg.Provider != profile.Cloud.Provider || cfg.Ssh != profile.Cloud.Ssh)
                            profile.Thread = Guid.NewGuid().ToString("N");
                        profile.ShareProgress=false;
                        profile.WeixinAlerts=profile.DailyBrief=false;
                        profile.Cloud = cfg; profile.Save(FileName); Sync();
                        Post(new {type="connected",text=info});
                    }
                    break;
                case "listen":
                    if(!profile.Companion.Mic)throw new InvalidDataException("麦克风已在权限中心关闭。");
                    if(preview!=null || pet || !IsActive || WindowState==WindowState.Minimized)
                        throw new InvalidDataException("请在聊天窗口前台开启麦克风。");
                    voice.Listen(Get("ticket"),Flag("wake"));break;
                case "mute":voice.Stop();break;
                case "say":
                    if(Get("text").Length is 0 or >180)throw new InvalidDataException("请检查朗读长度。");
                    var audio=await Voice.Render(Get("text"),Get("voice"),Get("style"),msg.GetProperty("speed").GetInt32());
                    Post(new {type="audio",ticket=Get("ticket"),audio=Convert.ToBase64String(audio)});
                    break;
                case "release":attachment=null;attachmentPermission=null;break;
                case "attach":
                case "screen":
                    if(!profile.Companion.Allows(action))throw new InvalidDataException("此功能已在权限中心关闭。");
                    if(preview!=null || sending!=null || pet || !IsActive)break;
                    Attachment picked;
                    if(action=="attach")
                    {
                        var chooser=new Microsoft.Win32.OpenFileDialog {
                            Filter="图片和文本|*.jpg;*.jpeg;*.png;*.bmp;*.txt;*.md;*.json;*.csv;*.log;*.cs;*.js;*.ts;*.py;*.html;*.xml;*.css;*.yaml;*.yml",
                            Title="添加图片或文本文件"
                        };
                        if(chooser.ShowDialog(this)!=true)break;
                        var path=chooser.FileName;
                        picked=await Task.Run(()=>Attachment.Read(path));
                    }
                    else
                    {
                        var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
                        var bounds=Forms.Screen.FromHandle(handle).Bounds;
                        Opacity=0;
                        try
                        {
                            await Task.Delay(300,lifetime.Token);
                            if(!IsActive || !profile.Companion.Screen)throw new InvalidDataException("截图已取消。");
                            picked=Attachment.Screen(bounds);
                        }
                        finally {Opacity=1;}
                    }
                    if(!profile.Companion.Allows(action))break;
                    attachment=picked;attachmentPermission=action;
                    Post(new {type="attachment",picked.Id,picked.Name,picked.Text,picked.Image});
                    break;
                case "extract":
                    if(attachment is {Image:not null} picture && picture.Id==Get("id"))
                        Post(new {type="extracted",picture.Id,text=await picture.Extract()});
                    break;
                case "cancel": sending?.Cancel(); break;
                case "chat":
                    if (sending != null) return;
                    sending = new();
                    try
                    {
                        string? image=null;
                        if(Get("imageId")!="")
                        {
                            if(attachment?.Id!=Get("imageId")||attachment.Image==null)
                                throw new InvalidDataException("图片已失效，请重新添加。");
                            image=attachment.Image;
                        }
                        var query=Get("text");
                        if(query.Length is 0 or >12000)throw new InvalidDataException("每条消息最多 12000 字符。");
                        var text = profile.Cloud.Provider=="paired"
                            ? image!=null ? await pair.Vision(query,profile.Thread,image,sending.Token)
                                : await pair.Request(new {op="chat",text=query,thread=profile.Thread},sending.Token,true)
                            : await Gateway.Instance.Request(profile.Cloud,profile.Thread,query,sending.Token,image);
                        Post(new {type="reply",text});
                    }
                    finally { sending.Dispose(); sending = null; }
                    break;
            }
        }
        catch (Exception ex)
        {
            var reason = ex switch {
                InvalidDataException => ex.Message,
                _ when action=="listen" => "无法启动听写，请检查默认麦克风、Windows 麦克风权限和简体中文语音包。",
                _ when action=="say" => "无法合成语音，请检查 Windows 中文语音包。",
                _ when action=="attach" => "文件无法读取，请选择有效图片或 UTF-8 文本。",
                _ when action=="extract" => "无法识别文字，请检查 Windows OCR 语言包。",
                OperationCanceledException => "已取消或等待超时，远端任务可能仍在运行。",
                HttpRequestException failed when failed.GetBaseException() is InvalidDataException cause => cause.Message,
                HttpRequestException => "无法连接网关，请检查服务、端口、证书和网络。",
                JsonException => "返回内容不是预期的 JSON，请检查接口路径。",
                _ => "操作失败，请检查本地文件权限或设置。"
            };
            Post(new {type="error",action,text=reason,ticket=Get("ticket")});
        }
    }

    async Task Preview()
    {
        await Task.Delay(2400);
        var log = Path.Combine(root,"status.log");
        File.WriteAllText(log,await Core.ExecuteScriptAsync("document.body.dataset.model || 'missing'"));
        var time=DateTimeOffset.Now;
        Post(new {type="tasks",rows=new Activity[]{
            new("preview-001","preview","奶油小熊 · 调整日报排版","waiting",time,time,
                [new(time.AddMinutes(-9),time.AddMinutes(-1),"started",6,1,2)]),
            new("preview-002","preview","检查记忆空间的搜索与分类","started",time,time,
                [new(time.AddMinutes(-3),time,"started",3,0,1)]),
            new("preview-003","preview","修复小熊点头时的重影","complete",time,time,
                [new(time.AddMinutes(-15),time,"complete",12,0,4,"已调整下巴和衣领的联动，补充连续点头和唤醒测试。")])
        }});
        try
        {
            var voiceBytes=await Voice.Render("你好呀，我是奶油小熊！","","cream",100);
            var picture=Attachment.Read(Path.Combine(AppContext.BaseDirectory,"web","avatar.png"));
            var ocr=await picture.Extract();
            File.AppendAllText(log,$"\nvoice WAV: {voiceBytes.Length} bytes, attachment JPEG: {picture.Image!.Length}, OCR available");
            var wake=await Voice.Render("小熊小熊","","natural",100);
            var sample=await Voice.Render("今天天气很好","","natural",100);
            var recognized=await Task.Run(()=>Voice.CheckWave(wake,true)+" / "+Voice.CheckWave(sample,false));
            File.AppendAllText(log,"\nsynthetic wake and dictation: "+recognized);
        }
        catch(Exception e){File.AppendAllText(log,"\nmedia check: "+e);}
        foreach (string name in new[]{"chat","attachment","companion","permissions","mind","mindHistory","explore","interests","routine","routinePrefs","tasks","daily","memory","diary","week","growth","settings","looks","customPet","liveModel","livePet","life","pet","perched","perchMenu"})
        {
            if (name == "pet")
            {
                TogglePet();
                profile.Companion=new(){Apps=true};
                UpdateCompanion(true,new("demo",true,0));
                var tucked=hiddenForApp&&!IsVisible;
                profile.Companion=new();
                UpdateCompanion(true);
                File.AppendAllText(log,"\n"+JsonSerializer.Serialize(new {tucked,returned=IsVisible&&!hiddenForApp&&pet}));
            }
            else if(name=="companion")
            {
                profile.Notify=true;
                profile.Companion=new(){Apps=true,Idle=true,BreakMinutes=45,Slots=[new("午间休息",750,810,true)]};
                Sync();
                companion.Focus(time,25);
                UpdateCompanion(true,new("Code",false,15));
                companion.Remember(time,"奶油小熊 · 调整日报排版","可能有待回复的问题");
                Inbox();
                Post(new {type="navigate",tab=name});
            }
            else if(name=="permissions")await Core.ExecuteScriptAsync("$('#privacy').click()");
            else if(name=="mind")
            {
                var sample=new InnerMind();
                int offset=-100;
                foreach(var action in new[]{"tick","pat","read","read","jot","read"})
                {
                    sample=sample.Advance(action,time.AddMinutes(offset));
                    offset+=18;
                }
                profile.Mind=sample with {Wish="pat"};
                ShowMind();
                await Task.Delay(150);
                await Core.ExecuteScriptAsync("go('companion');$('#showMind').click()");
            }
            else if(name=="mindHistory")
            {
                var before=profile.Mind.Completed;
                var meters=await Core.ExecuteScriptAsync("document.querySelectorAll('.mindLevels progress').length===3 && $('#mind').scrollWidth<=$('#mind').clientWidth");
                await Core.ExecuteScriptAsync("$('.mindWish .primary').click()");
                await Task.Delay(300);
                await Core.ExecuteScriptAsync("$('[data-mind=past]').click()");
                var history=await Core.ExecuteScriptAsync("!!$('.mindNote .mindDone') && !!window.bearMood?.actions");
                File.AppendAllText(log,$"\nmind meters: {meters}, fulfilled: {profile.Mind.Completed==before+1}, history: {history}");
            }
            else if(name=="explore")
            {
                var sample=new Curiosity();
                for(int i=4;i>=0;i--)
                {
                    var at=time.AddDays(-i);
                    var next=sample.Next(new(),DateOnly.FromDateTime(at.Date));
                    sample=sample.Record(next.Trail,next.Reason,at,[],false);
                }
                profile.Curiosity=sample;
                ShowDiscovery();
                Post(new {type="navigate",tab=name});
            }
            else if(name=="interests")
            {
                await Core.ExecuteScriptAsync("$('.expStory .row button').click()");
                await Task.Delay(300);
                File.AppendAllText(log,"\n"+await Core.ExecuteScriptAsync("""
                    (()=>{
                      const favorite=$('.expStory .row button').getAttribute('aria-pressed')==='true';
                      $('[data-explore=library]').click();
                      const count=document.querySelectorAll('.expView').length===5;
                      $('.expFilters input').value='关键帧';$('.expFilters input').oninput();
                      const match=document.querySelectorAll('.expView').length===1;
                      $('.expView').click();$('.expChips button:nth-child(2)').click();
                      const ask=$('#exploreDialog').open && $('#expTerm').value==='关键帧';
                      $('#askClose').click();
                      $('[data-explore=interests]').click();
                      const [tags,auto,online]=document.querySelectorAll('.expPrefs input');
                      const privacy=!tags.checked && auto.checked && !online.checked;
                      return {favorite,count,match,ask,privacy};
                    })()
                    """));
            }
            else if(name=="routine")
            {
                var labels=new[]{"晨间计划","项目晨报","兴趣学习","任务巡检","知识整理","晚间分享","小熊夜记"};
                var day=time.ToString("yyyy-MM-dd");
                var topics=new[]{"绘画","游戏设计","人工智能","桌宠动画"};
                var lesson="让耳朵比头部晚一点回到原位，可以表现柔软的质感。";
                Post(new {type="navigate",tab=name});
                Post(new {type="routine",state=new {day,now="13:25",healthy=true,topics,rev=1,
                    options=new {enabled=true,tasks=true,memory=false,weixin=false,limit=7,topics},
                    plan=new[]{8,9,11,14,16,20,23}.Select((hour,i)=>new {hour,name=labels[i],scheduled=true,due=hour>=14}),
                    cards=new[]{new {topic="桌宠动画",title="跟随动作",body=lesson,stamp=day,count=1}},
                    events=new[]{new {day,hour=11,stamp="11:00",body=lesson,delivery="仅云端"},
                        new {day,hour=9,stamp="09:00",body="Codex 快照 · 近期有活动。",delivery="仅云端"},
                        new {day,hour=8,stamp="08:00",body="昨天留下了 5 条活动记录。今天想学「桌宠动画 · 跟随动作」。",delivery="仅云端"}}
                }});
            }
            else if(name=="routinePrefs")
                File.AppendAllText(log,"\n"+await Core.ExecuteScriptAsync("""
                    (()=>{
                      const timeline=document.querySelectorAll('.planRow.done').length===3 && $('#nextPlan').textContent.includes('14:00');
                      $('[data-routine=cards]').click();
                      const cards=$('.cloudLesson').textContent.includes('跟随动作');
                      $('[data-routine=archive]').click();
                      const history=$('.cloudEntry').textContent.includes('3 条');
                      $('[data-routine=prefs]').click();
                      const optIn=!$('.cloudPrefs input[name=weixin]').checked;
                      return {timeline,cards,history,optIn};
                    })()
                    """));
            else if(name=="attachment")
            {
                var image=Attachment.Read(Path.Combine(AppContext.BaseDirectory,"web","avatar.png"));
                Post(new {type="attachment",image.Id,image.Name,image.Image,image.Text});
            }
            else if(name=="looks")
            {
                await Core.ExecuteScriptAsync("$('#editLooks').click();$('#pickLook').click()");
                await AwaitLook();
                await Core.ExecuteScriptAsync("""
                    $('#lookZoom').value=144;$('#lookZoom').oninput();
                    $('#lookY').value=18;$('#lookY').oninput();
                    $('#lookName').value='星空小熊';$('#lookName').oninput({target:$('#lookName')});
                    $('[data-view-look=pet]').click();$('#lookZoom').value=108;$('#lookZoom').oninput();
                    $('[data-view-look=main]').click();$('#looks').scrollTop=0;
                    """);
            }
            else if(name=="customPet")
            {
                var shown=await Core.ExecuteScriptAsync("$('#portrait img').naturalWidth>0 && $('.avatar').naturalWidth>0 && document.body.classList.contains('customLook')");
                await Core.ExecuteScriptAsync("$('#applyLook').click()");
                await AwaitLook();
                var savedLooks=Wardrobe.Load(LooksFile);
                var chosen=savedLooks.Find(savedLooks.Active)?.Info;
                File.AppendAllText(log,$"\ncustom image: {shown}, saved: {chosen?.Main.Zoom==144 && chosen.Pet.Zoom==108}");
                await Core.ExecuteScriptAsync("$('#lookList button').click();$('#leaveLooks').click()");
                var undo=await Core.ExecuteScriptAsync("document.body.classList.contains('customLook')");
                File.AppendAllText(log,$", undo: {undo}");
                TogglePet();
            }
            else if(name=="liveModel")
            {
                await Core.ExecuteScriptAsync("$('#editLooks').click();$('#pickFolder').click()");
                await AwaitLook();
                await AwaitRig();
                await Core.ExecuteScriptAsync("""
                    $('#toast').classList.remove('show');
                    $('#lookZoom').value=141;$('#lookZoom').oninput();
                    $('#lookY').value=23;$('#lookY').oninput();
                    $('#rigClip').value='clip5';$('#rigClip').onchange();$('#rigPlay').click();
                    $('#looks').scrollTop=0;
                    """);
                File.AppendAllText(log,"\nLive2D: "+await Core.ExecuteScriptAsync("[$('#rigReport').textContent,$('#rigBadges').innerText,$('#applyLook').disabled]"));
            }
            else if(name=="livePet")
            {
                await Core.ExecuteScriptAsync("$('#applyLook').click()");
                await AwaitLook();
                var state=Wardrobe.Load(LooksFile);
                var live=state.Find(state.Active);
                File.AppendAllText(log,$"\nLive2D saved: {live?.Info.Rig?.Actions.GetValueOrDefault("smile")=="clip5" && live.Png.Length>1000}");
                await Core.ExecuteScriptAsync("$('#lookList button').click();$('#leaveLooks').click()");
                await AwaitRig();
                TogglePet();
            }
            else if(name=="life")
                await Core.ExecuteScriptAsync("$('#weatherMode').value='snow';$('#weatherMode').onchange();$('#lifeBadge').click()");
            else if(name=="perchMenu")await Core.ExecuteScriptAsync("$('#lifeBadge').click()");
            else if(name=="perched")
            {
                await Core.ExecuteScriptAsync("$('#perch').click()");
                await Task.Delay(300);
                await Core.ExecuteScriptAsync("motion('proud')");
                await Task.Delay(620);
            }
            else if(name=="diary")
            {
                var demo=new GrowthBook {Since=time.AddDays(-10)};
                for(int i=7;i>=0;i--)
                {
                    var when=time.AddDays(-i);
                    for(int j=0;j<1+(i+1)%3;j++)demo=demo.Answer("local",i%2==0?"桌宠动画":"语音",when);
                    if(i%3==0)demo=demo.Observe([new Activity("demo","","Live2D 动画","complete",when,when,
                        [new Round(when,when,"complete")])],time);
                }
                demo=demo.Change(new("goal",Label:"一起学做桌宠动画",Target:5),time);
                profile.Growth=demo.Change(new("step",demo.Goals[0].Id,"练习眨眼"),time)
                    .Change(new("date",Label:"第一次见面",Date:time.AddDays(-7).ToString("yyyy-MM-dd")),time);
                ShowGrowth();
                Post(new {type="navigate",tab=name});
            }
            else if(name=="week" || name=="growth")
            {
                var view=name=="week"?"week":"grow";
                await Core.ExecuteScriptAsync($"$('[data-book={view}]').click()");
            }
            else if(name=="daily")await Core.ExecuteScriptAsync("document.querySelector('[data-view=daily]').click()");
            else Post(new {type="navigate",tab=name});
            await Task.Delay(500);
            using var stream = File.Create(Path.Combine(root,name+".png"));
            await Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
            if(name=="livePet")
            {
                var active=wardrobe.Active;
                var live=await Core.ExecuteScriptAsync("document.body.classList.contains('rigReady') && $('#rigCanvas').clientHeight>0");
                TogglePet();
                await Core.ExecuteScriptAsync("$('#editLooks').click();$('#removeLook').click();$('#yes').click()");
                await AwaitLook();
                File.AppendAllText(log,$", reloaded: {live}, removed: {wardrobe.Items.Count==0 && active!="" && !File.Exists(RigFile(active))}");
                await Core.ExecuteScriptAsync("$('#leaveLooks').click()");
            }
            if(name=="customPet")
            {
                TogglePet();
                await Core.ExecuteScriptAsync("$('#editLooks').click();$('#lookList button').click();$('#applyLook').click()");
                await AwaitLook();
                var restored=await Core.ExecuteScriptAsync("!document.body.classList.contains('customLook') && $('.avatar').getAttribute('src')==='avatar.png'");
                await Core.ExecuteScriptAsync("$('#lookList button:last-child').click();$('#removeLook').click();$('#yes').click()");
                await AwaitLook();
                File.AppendAllText(log,$", restored: {restored}, removed: {wardrobe.Items.Count==0}");
                await Core.ExecuteScriptAsync("$('#leaveLooks').click()");
            }
            if(name=="settings")
            {
                var off=await Core.ExecuteScriptAsync("!$('#autoStart').disabled && !$('#autoStart').checked");
                await Core.ExecuteScriptAsync("$('#autoStart').click()");
                await Task.Delay(250);
                var on=await Core.ExecuteScriptAsync("!$('#autoStart').disabled && $('#autoStart').checked");
                bool created=startup.Read()==(true,false);
                await Core.ExecuteScriptAsync("$('#autoStart').click()");
                await Task.Delay(250);
                var reset=await Core.ExecuteScriptAsync("!$('#autoStart').disabled && !$('#autoStart').checked");
                File.AppendAllText(log,$"\nstartup default: {off}, enabled: {on}, created: {created}, disabled: {reset}, removed: {!File.Exists(startup.LinkPath)}");
            }
            if(name=="mindHistory")
            {
                await Core.ExecuteScriptAsync("$('[data-mind=now]').click();$('.reflectNow').click()");
                await Task.Delay(250);
                var reflected=await Core.ExecuteScriptAsync("!$('.reflectNow') && !!$('.mindSky p').textContent");
                await Core.ExecuteScriptAsync("$('#mindSettings').click();$('#mindBody .row button').click()");
                await Task.Delay(250);
                var paused=profile.Mind.Paused;
                await Core.ExecuteScriptAsync("$('#mindBody .row button').click()");
                await Task.Delay(250);
                File.AppendAllText(log,$"\nreflection: {reflected}, paused: {paused}, resumed: {!profile.Mind.Paused}");
            }
            if(name=="pet")
            {
                File.AppendAllText(log,"\n"+await Core.ExecuteScriptAsync("""
                    (()=>{
                      if($('#lifeMenu').hidden)$('#lifeBadge').click();
                      const r=$('#hearBear').getBoundingClientRect();
                      const fits=r.height>0 && r.bottom<=innerHeight;
                      $('#hearBear').click();
                      return {fits,thought:$('#petLabel').classList.contains('show') && $('#lifeMenu').hidden};
                    })()
                    """));
                await Core.ExecuteScriptAsync("clearTimeout(petTimeout);$('#petLabel').classList.remove('show');$('#petLabel').textContent='双击我回到小屋'");
            }
            if(name=="routinePrefs")
            {
                File.AppendAllText(log,"\n"+await Core.ExecuteScriptAsync("""
                    (()=>{
                      $('[data-routine=cards]').click();
                      $('.cloudLesson button').click();
                      const transfer=$('#exploreDialog').open && $('#expTerm').value==='跟随动作';
                      $('#askClose').click();
                      return {transfer,closed:!$('#exploreDialog').open};
                    })()
                    """));
                await Task.Delay(250);
                File.AppendAllText(log,"\nlookup unspent: "+(profile.Curiosity.Attempts==0));
            }
            if(name=="growth")
            {
                File.AppendAllText(log,"\n"+await Core.ExecuteScriptAsync("""
                    (()=>{
                      const goals=$('.bookItem progress').value===1 && $('#bookBody').innerText.includes('第一次见面');
                      $('.bookTags button').click();
                      const tags=$('.bookNav').innerText.includes('天') && $('.bookEvidence').innerText.includes('来源');
                      $('.bookCard .bookLink').click();
                      const story=$('#noteBody').value;
                      const onlyFacts=$('#noteDialog').open && !story.includes('创作') && !$('#publish').checked;
                      const mixed=story.includes('回复') && story.includes('Codex') && story.includes('Live2D');
                      $('#closeNote').click();$('[data-book=week]').click();
                      const chart=document.querySelectorAll('.bookChart button').length===7;
                      $('.bookChart button:not(:disabled)').click();
                      const jump=!!$('.bookIdea');
                      $('#bookOptions').click();
                      const settings=$('#bookBody').innerText.includes('加密保存');
                      $('[data-book=grow]').click();$('.bookItem button').click();
                      $('#bookForm input').value='第二步';$('#bookForm').requestSubmit();
                      return {goals,tags,onlyFacts,mixed,chart,jump,settings};
                    })()
                    """));
                await Task.Delay(300);
                File.AppendAllText(log,"\ngrowth step: "+await Core.ExecuteScriptAsync(
                    "$('.bookItem progress').value===2 && $('.bookItem details').textContent.includes('第二步')"));
            }
            if(name=="permissions")
            {
                var controls=await Core.ExecuteScriptAsync("""
                    (()=>{
                      const center=$('#privacyDialog').open && $('#allowApps').checked && $('#breakMinutes').value==='45';
                      const focused=!$('#focusEnd').hidden && $('#feedList').children.length===1;
                      const context=$('#appSense b').textContent==='Code' && $('#taskSense b').textContent.includes('待回复');
                      $('#allowMic').click();$('#privacyDone').click();
                      return {center,focused,context};
                    })()
                    """);
                await Task.Delay(250);
                var blocked=await Core.ExecuteScriptAsync("""
                    (()=>{
                      $('#mic').click();
                      const blocked=$('#privacyDialog').open && !$('#allowMic').checked;
                      $('#privacyDone').click();
                      $('#focusEnd').click();
                      $('#newSlot').click();$('#slotName').value='晚间测试';
                      $('#slotStart').value='23:30';$('#slotEnd').value='06:00';$('#slotEditor').requestSubmit();
                      return blocked;
                    })()
                    """);
                await Task.Delay(300);
                var added=await Core.ExecuteScriptAsync("$('#slotList').textContent.includes('次日 06:00') && !$('#focusStart').hidden");
                File.AppendAllText(log,"\n"+controls+"\nmic blocked: "+blocked+", overnight: "+added);
                profile.Companion=new();
                profile.Notify=false;
                companion.Clear();Inbox();Sync();UpdateCompanion(true);
            }
            if(name=="attachment")
            {
                var result=await Core.ExecuteScriptAsync("""
                    (()=>{
                      const preview=$('#fileDialog').open && $('#filePreview').naturalWidth>0;
                      $('#keepFile').click();
                      const added=!$('#attached').hidden && $('#review span').textContent.includes('avatar.png');
                      $('#removeFile').click();
                      return {preview,added,removed:$('#attached').hidden,voice:$('#speaker').value!==''};
                    })()
                    """);
                File.AppendAllText(log,"\n"+result);
            }
        }
        var peek=perched && Height==168;
        await Core.ExecuteScriptAsync("$('#perch').click()");
        await Task.Delay(300);
        var startLeft=Left;
        BeginWalk(false);
        await Task.Delay(850);
        var moved=Left>startLeft && Left<=startLeft+144;
        StopWalk();
        File.AppendAllText(log,"\n"+JsonSerializer.Serialize(new {peek,moved}));
        TogglePet();
        await Task.Delay(250);
        var check = await Core.ExecuteScriptAsync("""
            (()=>{
              const el = s=>document.querySelector(s);
              const weather=el('#weather').children.length===38;
              el('#lifeBadge').click();
              const menu=!el('#lifeMenu').hidden;
              el('[data-act=puzzled]').click();
              const emotion=el('#lifeText').innerText==='咦？' && el('#lifeMenu').hidden;
              const tomorrow=new Date();tomorrow.setDate(tomorrow.getDate()+1);tomorrow.setHours(12,35,0,0);
              life.tick(tomorrow.getTime());
              const nap=sleeping;
              tomorrow.setHours(13,5,0,0);life.tick(tomorrow.getTime());
              const awake=!sleeping;
              const current=Date.now;
              const midnight=new Date();midnight.setDate(midnight.getDate()+2);midnight.setHours(1,0,0,0);
              Date.now=()=>midnight.getTime();
              try {
                life.tick();motion('wake');
              } finally { Date.now=current }
              life.tick(midnight.getTime()+180000);
              const snooze=!sleeping;
              const routine=cfg.petRoutine,idle=cfg.petIdle;
              cfg.petRoutine=false;cfg.petIdle=false;
              motion('smile');life.tick(midnight.getTime()+3600000);
              const disabled=!sleeping && el('#lifeText').innerText==='好耶';
              cfg.petRoutine=routine;cfg.petIdle=idle;
              const canvas=el('#model'),rect=canvas.getBoundingClientRect();
              canvas.onmousemove({clientX:rect.right-1,clientY:rect.top+1});
              const gaze=window.bearSignals.x>.9 && window.bearSignals.y>0;
              canvas.onmouseleave();
              const t=tasks[0],state=t.state;
              tasks[0]={...t,state:'started'};life.tasks();
              const working=window.bearSignals.busy;
              tasks[0]={...t,state:'complete'};life.tasks();
              const proud=el('#lifeText').innerText==='得意一下';
              tasks[0]={...t,state};life.tasks();
              const daily=el('.dailyText')?.innerText.includes('命令 12 次');
              el('[data-view=history]').click();
              const archive=el('.task .excerpt')?.innerText.includes('下巴');
              el('[data-view=board]').click();
              el('#taskFilter').value='attention';el('#taskFilter').onchange();
              const board=!!el('.state.waiting') && document.querySelectorAll('.task').length===1;
              const hermes=el('#provider').value==='hermes' && el('#apiPort').value==='8642';
              el('#provider').value='openclaw'; el('#provider').onchange();
              const openclaw=el('#apiPort').value==='18789' && !el('#agent').disabled;
              el('#transport').value='url'; el('#transport').onchange();
              const direct=!el('#url').disabled && el('#sshFields').disabled;
              el('[data-tab=chat]').click();
              el('#text').value='Codex 进度';el('#composer').requestSubmit();
              let chat=el('#messages').children.length===2;
              el('#sleep').click();
              const sleep=document.body.classList.contains('sleeping');
              el('#pat').click();
              el('#jot').click();el('#note').value='test';el('#journal').requestSubmit();
              const diary=el('.entry').innerText.includes('test');
              el('.entry button').click();
              const excerpt=el('#noteDialog').open && el('#noteBody').value==='test' && !el('#publish').checked;
              el('#closeNote').click();
              el('.entry .editEntry').click();el('#note').value='edited';el('#journal').requestSubmit();
              const edit=el('.entry').innerText.includes('edited');
              el('.entry button:last-child').click();el('#yes').click();
              const remove=!el('.entry');
              el('[data-tab=tasks]').click();
              return {menu,emotion,weather,nap,awake,snooze,disabled,gaze,working,proud,board,daily,archive,hermes,openclaw,direct,chat,sleep,diary,excerpt,edit,remove,petReturn:!document.body.classList.contains('pet'),
                tasks:el('#tasks').classList.contains('active')};
            })()
            """);
        await Core.ExecuteScriptAsync("go('memory'); $('#personaEdit').click(); $('#noteEditor').requestSubmit()");
        await Task.Delay(350);
        var notes=await Core.ExecuteScriptAsync("""
            (()=>{
              const saved=!$('#noteDialog').open && $('.thought')?.textContent.includes('奶油小熊');
              $('#findNote').value='not-found'; $('#findNote').oninput();
              const filtered=!$('.thought');
              $('#findNote').value=''; $('#findNote').oninput();
              return {saved,filtered,private:$('#privateNotes').textContent.includes('1')};
            })()
            """);
        using (var stream=File.Create(Path.Combine(root,"persona.png")))
            await Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
        File.AppendAllText(log,"\n"+notes);
        File.AppendAllText(log,"\n"+check+"\nprofile saved: "+File.Exists(FileName));
        var saved=Profile.Load(FileName).Growth;
        File.AppendAllText(log,"\nnew local reply: "+(saved.Days.Values.SelectMany(d=>d).Count(x=>x.Topics.Contains("Codex"))==1));
        Close();
    }
}
