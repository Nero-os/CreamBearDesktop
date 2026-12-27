using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace CreamBear;

internal record Connection(string Url = "", string Agent = "default", string Token = "",
    string Provider = "openclaw", SshTarget? Ssh = null)
{
    public static Connection Validate(string address, string agent, string token,
        string provider = "openclaw", SshTarget? ssh = null, bool checkOnly = false)
    {
        if (provider is not ("hermes" or "openclaw")) throw new InvalidDataException("请选择云端类型。");
        if (ssh != null)
        {
            ssh.Validate();
            address = $"http://127.0.0.1:{ssh.ApiPort}";
        }
        if (provider == "hermes") agent = "hermes-agent";
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) ||
            !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)) ||
            uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "")
            throw new InvalidDataException("请填写私有 HTTPS 网关地址，HTTP 仅支持本机回环地址。");
        if (!Regex.IsMatch(agent, "^[a-zA-Z0-9_-]{1,64}$"))
            throw new InvalidDataException("请填写正确的智能体 ID。");
        if (!checkOnly && (string.IsNullOrWhiteSpace(token) || token.Any(char.IsControl)))
            throw new InvalidDataException("请填写网关令牌。");
        var url = uri.AbsoluteUri.TrimEnd('/');
        foreach (var suffix in new[]{ "/v1/chat/completions","/v1" })
            if (url.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { url = url[..^suffix.Length]; break; }
        return new(url,agent,checkOnly ? "" : token.Trim(),provider,ssh);
    }
}

internal sealed class Gateway(HttpClient http)
{
    public static readonly Gateway Instance = new(new HttpClient(new HttpClientHandler {
        AllowAutoRedirect = false, UseCookies = false }) {
        Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = 4 * 1024 * 1024 });

    public async Task<string> Request(Connection config, string thread, string? text, CancellationToken ct, string? image=null)
    {
        if (config.Url.Length == 0) throw new InvalidDataException("请先连接云端。");
        bool hermes = config.Provider == "hermes";
        bool probe = text == null;
        using var request = new HttpRequestMessage(probe ? HttpMethod.Get : HttpMethod.Post,
            config.Url + (probe ? "/v1/models" : "/v1/chat/completions"));
        if (config.Token.Length != 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.Token);
        else if (!probe) throw new InvalidDataException("请先验证并保存密钥。");
        if (!probe)
        {
            var session = "cream-bear-" + thread;
            object content = image == null ? text! : new object[] {
                new { type="text", text },
                new { type="image_url", image_url=new {url="data:image/jpeg;base64,"+image} }
            };
            var messages = new[] { new {role = "user", content} };
            if (hermes)
            {
                request.Headers.Add("X-Hermes-Session-Id",session);
                request.Content = JsonContent.Create(new { model = "hermes-agent", messages });
            }
            else request.Content = JsonContent.Create(new {model = "openclaw/" + config.Agent, user = session, messages});
        }
        using var tunnel = config.Ssh?.CreateClient();
        using var response = await (tunnel ?? http).SendAsync(request,ct);
        if (probe && config.Token.Length == 0 && (int)response.StatusCode is 401 or 403)
            return "服务可达，要求身份验证。请填入密钥后验证并保存。";
        if (!response.IsSuccessStatusCode)
            throw new InvalidDataException((int)response.StatusCode switch {
                401 or 403 => "认证失败，请检查网关令牌和访问权限。",
                404 or 405 => hermes ? "未找到 Hermes API，请核对 API 服务及端口。" : "未找到接口，请核对网关地址及 chatCompletions 配置。",
                409 => "会话可能已归档，请新建对话。",
                429 => "请求过于频繁，请稍后重试。",
                _ => $"网关返回 HTTP {(int)response.StatusCode}，请检查连接。"
            });
        using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        var json = result.RootElement;
        if (probe && json.TryGetProperty("data",out var data) && data.ValueKind == JsonValueKind.Array)
            return config.Token.Length == 0 ? "模型接口可达。请确认服务器已设置密钥，再验证并保存。" : "模型接口可达，发一条消息即可验证聊天。";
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
    public GrowthBook Growth { get; set; } = new();
    public Curiosity Curiosity {get;set;}=new();
    public InnerMind Mind {get;set;}=new();
    public string History { get; set; } = "[]";
    public bool Notify { get; set; }
    public string Watch { get; set; } = "";
    public bool Monitor { get; set; } = true;
    public bool ShareProgress { get; set; }
    public bool WeixinAlerts { get; set; }
    public bool DailyBrief { get; set; }
    public string LastBriefDay { get; set; } = "";
    public bool PetIdle { get; set; } = true;
    public CompanionOptions Companion { get; set; } = new();
    public bool PetGaze { get; set; } = true;
    public bool PetRoutine { get; set; } = true;
    public bool PetRoam { get; set; } = true;
    public string Weather { get; set; } = "clear";
    public List<MemoryNote> Memories { get; set; } = [];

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
