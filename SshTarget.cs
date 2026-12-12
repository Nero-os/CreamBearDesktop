using System.Diagnostics;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace CreamBear;

// OpenSSH carries one HTTP connection through its standard streams. No listening port
// and no application token in the command line, SSH configuration or error messages.
internal record SshTarget(string Host, string User, int Port, int ApiPort, string Identity)
{
    public void Validate()
    {
        if (!Regex.IsMatch(Host, @"\A[a-zA-Z0-9][a-zA-Z0-9.-]{0,252}\z") ||
            Uri.CheckHostName(Host) is not (UriHostNameType.Dns or UriHostNameType.IPv4))
            throw new InvalidDataException("请填写服务器的 IPv4 地址或主机名。");
        if (!Regex.IsMatch(User, @"\A[a-zA-Z_][a-zA-Z0-9_-]{0,63}\z") ||
            Port is < 1 or > 65535 || ApiPort is < 1 or > 65535)
            throw new InvalidDataException("请检查 SSH 用户名及端口。");
        if (Identity.Length > 0 && (!Path.IsPathFullyQualified(Identity) ||
            Identity.StartsWith(@"\\") || !File.Exists(Identity) || Identity.EndsWith(".pub",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("请选择本机私钥文件，或留空使用默认密钥。");
    }

    internal ProcessStartInfo StartInfo()
    {
        Validate();
        var exe = Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe");
        var info = new ProcessStartInfo(exe) {
            UseShellExecute=false, CreateNoWindow=true,
            RedirectStandardInput=true, RedirectStandardOutput=true, RedirectStandardError=true
        };
        foreach (var value in new[]{"-F","none","-T","-o","BatchMode=yes","-o","StrictHostKeyChecking=yes",
            "-o","ConnectTimeout=10","-o","ServerAliveInterval=20","-o","ServerAliveCountMax=2",
            "-o","ForwardAgent=no","-o","UpdateHostKeys=no","-p",Port.ToString(),"-l",User})
            info.ArgumentList.Add(value);
        if (Identity.Length != 0)
            foreach (var value in new[]{"-o","IdentitiesOnly=yes","-i",Identity}) info.ArgumentList.Add(value);
        info.ArgumentList.Add("-W");
        info.ArgumentList.Add("127.0.0.1:"+ApiPort);
        info.ArgumentList.Add(Host);
        return info;
    }

    public HttpClient CreateClient()
    {
        var info=StartInfo();
        if (!File.Exists(info.FileName)) throw new InvalidDataException("请先安装 Windows OpenSSH 客户端。");
        var handler = new SocketsHttpHandler {
            UseProxy=false, UseCookies=false, AllowAutoRedirect=false,
            ConnectCallback = (_,ct) => {
                ct.ThrowIfCancellationRequested();
                var process = Process.Start(info) ?? throw new IOException("无法启动 OpenSSH。");
                return ValueTask.FromResult<Stream>(new SshStream(process));
            }
        };
        return new HttpClient(handler){ Timeout=TimeSpan.FromMinutes(3), MaxResponseContentBufferSize=4194304 };
    }
}

internal sealed class SshStream(Process process) : Stream
{
    readonly Stream input = process.StandardOutput.BaseStream;
    readonly Stream output = process.StandardInput.BaseStream;
    readonly Task<string> errors = process.StandardError.ReadToEndAsync();
    int disposed;
    bool received;
    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position {get => throw new NotSupportedException(); set=>throw new NotSupportedException();}
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override int Read(byte[] b,int offset,int count) => input.Read(b,offset,count);
    public override void Write(byte[] b,int offset,int count) => output.Write(b,offset,count);
    public override void Flush() => output.Flush();
    public override Task FlushAsync(CancellationToken ct) => output.FlushAsync(ct);
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken ct=default) => output.WriteAsync(b,ct);
    public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken ct=default)
    {
        var result=await input.ReadAsync(b,ct);
        if (result>0) received=true;
        if (result==0 && !received && b.Length>0)
        {
            var detail = await errors.WaitAsync(TimeSpan.FromSeconds(2),ct);
            string message = detail switch {
                var s when s.Contains("Host key verification failed") || s.Contains("HOST IDENTIFICATION HAS CHANGED")
                    => "SSH 主机身份未确认或已变化。请先在 PowerShell 核验服务器指纹。",
                var s when s.Contains("Permission denied") => "SSH 认证失败，请核对用户名和本机密钥。加密私钥请先加载到 ssh-agent。",
                var s when s.Contains("open failed") || s.Contains("stdio forwarding failed")
                    => "SSH 已连接，但无法转发到服务。请核对远端 API 端口、服务和转发权限。",
                _ => "SSH 连接失败，请检查主机、端口和密钥权限。"
            };
            throw new InvalidDataException(message);
        }
        return result;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref disposed,1)==0)
        {
            try { if(!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            input.Dispose(); output.Dispose(); process.Dispose();
        }
        base.Dispose(disposing);
    }
}
