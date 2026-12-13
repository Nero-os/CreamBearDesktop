using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;
using System.Net.Http;

namespace CreamBear;

internal sealed class Desktop : Window
{
    readonly WebView2CompositionControl browser = new() { DefaultBackgroundColor = System.Drawing.Color.Transparent };
    readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CreamBearDesktop");
    readonly CodexWatch codex = new(Environment.GetEnvironmentVariable("CODEX_HOME") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"));
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(12) };
    readonly Forms.NotifyIcon tray = new();
    readonly string? preview;
    Profile profile = new();
    readonly Pairing pair;
    readonly CancellationTokenSource lifetime = new();
    DateTimeOffset nextPush;
    string lastState = "";
    bool pushing, memoryBusy;
    string FileName => Path.Combine(root, "user.dat");
    bool pet, scanning, closed;
    Rect bounds;
    Point? petPosition;
    CancellationTokenSource? sending;
    Dictionary<string,Activity> previous = new();
    DateTimeOffset? lastPoll;
    const string Origin = "https://creambear.local/";
    CoreWebView2 Core => browser.CoreWebView2;

    [STAThread]
    static void Main(string[] args)
    {
        var preview = args.Contains("--preview") ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","preview")) : null;
        using var mutex = new Mutex(true, @"Local\CreamBearDesktop.Main", out var first);
        if (!first && preview == null) { MessageBox.Show("奶油小熊已在运行，请从任务栏或托盘打开。"); return; }
        var app = new Application();
        app.Run(new Desktop(preview));
    }

    Desktop(string? preview)
    {
        this.preview = preview;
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
        pair = new Pairing(root);
        Loaded += Start;
        Closed += (_,_) => {
            closed = true; lifetime.Cancel(); timer.Stop(); sending?.Cancel(); tray.Dispose(); browser.Dispose();
        };
        PreviewKeyDown += (_,e) => { if (pet && e.Key == Key.Escape) TogglePet(); };
        timer.Tick += async (_,_) => await Scan();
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
                tray.ContextMenuStrip.Items.Add("退出",null,(_,_) => Close());
                tray.DoubleClick += (_,_) => Restore();
                tray.BalloonTipClicked += (_,_) => { Restore(); Post(new {type="navigate", tab="tasks"}); };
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
        WindowState = WindowState.Normal;
        if (!pet)
        {
            bounds = new Rect(Left,Top,Width,Height);
            Width = 245; Height = 368;
            Left = preview != null ? -5000 : petPosition?.X ?? SystemParameters.WorkArea.Right - Width - 28;
            Top = petPosition?.Y ?? SystemParameters.WorkArea.Bottom - Height - 10;
        }
        else
        {
            petPosition = new(Left,Top);
            Left = bounds.X; Top = bounds.Y; Width = bounds.Width; Height = bounds.Height;
        }
        pet = !pet;
        Topmost = pet;
        Post(new {type="pet", pet});
    }

    void Sync() => Post(new {type="config", profile.Cloud.Url,profile.Cloud.Agent,profile.Cloud.Provider,profile.Cloud.Ssh,profile.Monitor,
        profile.Notify,profile.Project,profile.Watch,profile.ShareProgress,profile.WeixinAlerts,profile.DailyBrief,
        canPair=pair.Available || preview!=null});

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
                    tray.ShowBalloonTip(5000,"奶油小熊 · Codex",r.Title + " · " + note,Forms.ToolTipIcon.Info);
                    Post(new {type="alert", text=note});
                }
            }
            lastPoll = profile.Monitor ? pollTime : null;
            previous = rows.ToDictionary(r => r.Id);
            Post(new {type="tasks",rows});
            _ = Share(rows);
            Brief(rows);
        }
        catch { Post(new {type="notice",text="无法读取本地 Codex 记录。"}); }
        finally { scanning = false; }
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
                    Sync();
                    Post(new {type="init",profile.Journal,profile.History,profile.Memories});
                    if (preview != null) { await Preview(); break; }
                    timer.Start();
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
                case "min": WindowState = WindowState.Minimized; break;
                case "quit": Close(); break;
                case "drag": if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove(); break;
                case "pet": TogglePet(); break;
                case "choose":
                    var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "选择 Codex 项目目录" };
                    if (dialog.ShowDialog(this) == true)
                    {
                        profile.Project = dialog.FolderName;
                        profile.Watch = ""; previous.Clear(); lastPoll = null; profile.Save(FileName); Sync(); await Scan();
                    }
                    break;
                case "refresh": await Scan(); break;
                case "watch": profile.Watch = Get("id"); profile.Save(FileName); Sync(); nextPush=default; await Scan(); break;
                case "share":
                    profile.ShareProgress = Flag("enabled") && profile.Cloud.Provider=="paired";
                    profile.Save(FileName); Sync(); nextPush=default; await Scan(); break;
                case "preferences":
                    profile.Notify = Flag("notify"); profile.Monitor = Flag("monitor");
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
                case "save":
                    profile.Journal = Get("journal"); profile.History = Get("history"); profile.Save(FileName); break;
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
                case "cancel": sending?.Cancel(); break;
                case "chat":
                    if (sending != null) return;
                    sending = new();
                    try
                    {
                        var text = profile.Cloud.Provider=="paired"
                            ? await pair.Request(new {op="chat",text=Get("text"),thread=profile.Thread},sending.Token,true)
                            : await Gateway.Instance.Request(profile.Cloud,profile.Thread,Get("text"),sending.Token);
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
                OperationCanceledException => "已取消或等待超时，远端任务可能仍在运行。",
                HttpRequestException failed when failed.GetBaseException() is InvalidDataException cause => cause.Message,
                HttpRequestException => "无法连接网关，请检查服务、端口、证书和网络。",
                JsonException => "返回内容不是预期的 JSON，请检查接口路径。",
                _ => "操作失败，请检查本地文件权限或设置。"
            };
            Post(new {type="error",action,text=reason});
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
        foreach (string name in new[]{"chat","tasks","daily","memory","diary","settings","pet"})
        {
            if (name == "pet") TogglePet();
            else if(name=="daily")await Core.ExecuteScriptAsync("document.querySelector('[data-view=daily]').click()");
            else Post(new {type="navigate",tab=name});
            await Task.Delay(500);
            using var stream = File.Create(Path.Combine(root,name+".png"));
            await Core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,stream);
        }
        TogglePet();
        await Task.Delay(250);
        var check = await Core.ExecuteScriptAsync("""
            (()=>{
              const el = s=>document.querySelector(s);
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
              return {board,daily,archive,hermes,openclaw,direct,chat,sleep,diary,excerpt,edit,remove,petReturn:!document.body.classList.contains('pet'),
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
        Close();
    }
}
