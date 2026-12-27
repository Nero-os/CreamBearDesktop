using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace CreamBear;

internal sealed class Pairing(string root)
{
    string Known => Path.Combine(root,"pair","known_hosts");
    string Key => Path.Combine(root,"pair","desktop_ed25519");
    public bool Available => File.Exists(Known) && File.Exists(Key);

    ProcessStartInfo StartInfo()
    {
        if (!Available) throw new InvalidDataException("未找到本机专用配对文件。");
        var host = File.ReadLines(Known).FirstOrDefault()?.Split(' ')[0];
        if (!IPAddress.TryParse(host,out var address) || address.AddressFamily!=AddressFamily.InterNetwork)
            throw new InvalidDataException("配对主机地址无效。");
        var exe = Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe");
        var info = new ProcessStartInfo(exe) {
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),
            StandardOutputEncoding=Encoding.UTF8
        };
        foreach (string arg in new[]{"-F","none","-T","-o","BatchMode=yes","-o","IdentitiesOnly=yes",
            "-o","StrictHostKeyChecking=yes","-o","UpdateHostKeys=no","-o","GlobalKnownHostsFile=none",
            "-o","HostKeyAlgorithms=ssh-ed25519","-o","UserKnownHostsFile=\""+Known.Replace('\\','/')+"\"",
            "-o","ConnectTimeout=10","-o","ForwardAgent=no","-o","ClearAllForwardings=yes",
            "-i",Key,"ubuntu@"+address,"creambear"}) info.ArgumentList.Add(arg);
        return info;
    }

    public static object Snapshot(Activity? item,bool active) => new {
        op="sync", state=active ? item?.State ?? "empty" : "paused",
        updated=active ? item?.Updated.ToUnixTimeSeconds() ?? 0 : 0
    };

    public async Task<string> Request(object data,CancellationToken ct,bool chat=false)
    {
        var msg=await Exchange(data,ct,chat);
        return chat ? msg.GetProperty("text").GetString()! : "已通过专用 SSH 配对连接 Hermes。";
    }

    public async Task Deliver(string kind,string eventId,object? counts,CancellationToken ct)
    {
        await Exchange(new {op="notify",@event=kind,eventId,counts},ct,false,45);
    }

    public async Task<List<MemoryNote>> Memories(MemoryChange change,CancellationToken ct)
    {
        var msg=await Exchange(new {op="memory",action=change.Action,id=change.Id,rev=change.Rev,
            kind=change.Kind,text=change.Text,source=change.Source,locked=change.Locked},ct,false);
        return msg.GetProperty("items").Deserialize<List<MemoryNote>>(JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("记忆列表不完整，请刷新。");
    }

    public async Task<JsonElement> Routine(JsonElement msg,CancellationToken ct)
    {
        var save=msg.GetProperty("action").GetString()=="save";
        return await Exchange(save
            ? new {op="life",action="save",rev=msg.GetProperty("rev").GetInt32(),options=msg.GetProperty("options")}
            : (object)new {op="life",action="list"},ct,false,routine:true);
    }

    public async Task<string> Vision(string text,string thread,string image,CancellationToken ct)
    {
        // Never send pixels to an older bridge that might silently ignore the image.
        var probe=await Exchange(new {op="probe"},ct,false);
        if (!probe.TryGetProperty("vision",out var flag) || flag.ValueKind!=JsonValueKind.True)
            throw new InvalidDataException("云端桥接需升级至 0.7 才能收图。图片未上传，可改选「仅发文字」。");
        return await Request(new {op="vision",thread,text,image},ct,true);
    }

    async Task<JsonElement> Exchange(object data,CancellationToken ct,bool chat,int timeout=22,bool routine=false)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(chat?175:timeout));
        using var client=Process.Start(StartInfo()) ?? throw new InvalidDataException("无法启动 OpenSSH。");
        using var cancel=deadline.Token.Register(()=>{
            try { if(!client.HasExited) client.Kill(); }
            catch(InvalidOperationException) { }
            catch(System.ComponentModel.Win32Exception) { }
        });
        var stdout=client.StandardOutput.ReadToEndAsync();
        var stderr=client.StandardError.ReadToEndAsync();
        await client.StandardInput.WriteLineAsync(JsonSerializer.Serialize(data));
        client.StandardInput.Close();
        await client.WaitForExitAsync(deadline.Token);
        var error=await stderr;
        var reply=await stdout;
        deadline.Token.ThrowIfCancellationRequested();
        if (client.ExitCode!=0)
            throw new InvalidDataException(error switch {
                var e when e.Contains("Permission denied") => "配对尚未授权，请确认云端配对脚本运行成功。",
                var e when e.Contains("Host key verification failed") || e.Contains("HOST IDENTIFICATION HAS CHANGED") =>
                    "主机身份不符，已停止连接。请核实云端公钥。",
                _ => "配对通道连接失败，请检查网络、SSH 和云端配对程序。"
            });
        using var json=JsonDocument.Parse(reply);
        var msg=json.RootElement;
        if (!msg.TryGetProperty("ok",out var ok) || ok.ValueKind!=JsonValueKind.True)
            throw new InvalidDataException(msg.TryGetProperty("code",out var code)?code.GetString() switch {
                "offline" => "SSH 已通，但 Hermes 接口暂不可用。",
                "http_401" or "http_403" => "Hermes 拒绝了服务器本机的认证。",
                "http_429" => "请求太频繁，请稍后重试。",
                "http_400" or "http_413" or "http_422" => "云端拒绝了消息，请核对模型是否支持图片或改用文字。",
                "conflict" => "云端记忆已变化，请刷新后重新编辑。",
                "life_conflict" => "生活日程已在其他地方修改，请刷新后再保存。",
                "duplicate" => "共享空间中已有相同的记忆，请刷新查看。",
                "full" => "共享空间已满，请先整理记忆。",
                "locked" => "记忆已锁定，请先解锁。",
                "invalid" when routine => "请确认云端已升级至 1.0，并检查活动设置。",
                "invalid" => "请求未被接受，请确认云端已升级至 0.5。",
                "delivery_failed" => "微信发送失败，请检查 Hermes 微信默认会话及登录状态。",
                "delivery_unknown" or "duplicate_alert" => "微信送达情况未知，请先检查手机，未自动重发。",
                "alert_limit" => "微信提醒过于频繁，已限流。",
                _ => "云端没有返回有效结果，请检查 Hermes 服务。"
            } : "云端接口检查失败。");
        return msg.Clone();
    }
}
