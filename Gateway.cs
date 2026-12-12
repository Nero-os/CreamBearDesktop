using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace CreamBear;

internal record Connection(string Url = "", string Agent = "default", string Token = "")
{
    public static Connection Validate(string address, string agent, string token)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) ||
            !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "")
            throw new InvalidDataException("请填写 HTTPS 网关地址。本机隧道可用 http://127.0.0.1:18789。");
        if (!Regex.IsMatch(agent, "^[a-zA-Z0-9_-]{1,64}$"))
            throw new InvalidDataException("请填写正确的智能体 ID。");
        if (string.IsNullOrWhiteSpace(token) || token.Any(char.IsControl))
            throw new InvalidDataException("请填写网关令牌。");
        var url = uri.AbsoluteUri.TrimEnd('/');
        foreach (var suffix in new[]{ "/v1/chat/completions","/v1" })
            if (url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { url = url[..^suffix.Length]; break; }
        return new(url,agent,token.Trim());
    }
}

internal sealed class Gateway(HttpClient http)
{
    public static readonly Gateway Instance = new(new HttpClient(new HttpClientHandler {
        AllowAutoRedirect = false, UseCookies = false }) {
        Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = 4 * 1024 * 1024 });

    public async Task<string> Request(Connection config, string thread, string? text, CancellationToken ct)
    {
        if (config.Url.Length == 0) throw new InvalidDataException("请先连接 OpenClaw。");
        bool probe = text == null;
        using var request = new HttpRequestMessage(probe ? HttpMethod.Get : HttpMethod.Post,
            config.Url + (probe ? "/v1/models" : "/v1/chat/completions"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.Token);
        if (!probe)
            request.Content = JsonContent.Create(new {
                model = "openclaw/" + config.Agent, user = "cream-bear-" + thread,
                messages = new[] { new {role = "user", content = text} }
            });
        using var response = await http.SendAsync(request,ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidDataException((int)response.StatusCode switch {
                401 or 403 => "认证失败，请检查网关令牌和访问权限。",
                404 or 405 => "未找到接口，请核对网关地址及 chatCompletions 配置。",
                409 => "会话可能已归档，请新建对话。",
                429 => "请求过于频繁，请稍后重试。",
                _ => $"网关返回 HTTP {(int)response.StatusCode}，请检查连接。"
            });
        using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var json = result.RootElement;
        if (probe && json.TryGetProperty("data",out var data) && data.ValueKind == JsonValueKind.Array)
            return "已通过模型列表检查，首次发消息时验证聊天接口。";
        if (!probe && json.TryGetProperty("choices",out var choices) && choices.GetArrayLength() > 0 &&
            choices[0].TryGetProperty("message",out var msg) && msg.TryGetProperty("content",out var body) &&
            body.GetString() is { Length: >0 } answer) return answer;
        throw new InvalidDataException("接口返回格式不符，请检查网关路径。");
    }
}

internal sealed class Profile
{
    public Connection Cloud { get; set; } = new();
    public string Thread { get; set; } = Guid.NewGuid().ToString("N");
    public string Project { get; set; } = Directory.Exists(@"E:\MineAI") ? @"E:\MineAI" : Environment.CurrentDirectory;
    public string Journal { get; set; } = "[]";
    public string History { get; set; } = "[]";
    public bool Notify { get; set; }
    public string Watch { get; set; } = "";
    public bool Monitor { get; set; } = true;

    public void Save(string path)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this);
        var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(path + ".tmp", encrypted);
        File.Move(path + ".tmp", path, true);
    }
    public static Profile Load(string path) => File.Exists(path) ?
        JsonSerializer.Deserialize<Profile>(ProtectedData.Unprotect(File.ReadAllBytes(path), null,
            DataProtectionScope.CurrentUser)) ?? throw new InvalidDataException() : new();
}
