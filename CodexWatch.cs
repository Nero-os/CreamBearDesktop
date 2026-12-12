using System.Text.RegularExpressions;

namespace CreamBear;

internal record Activity(string Id, string Project, string Title, string State, DateTimeOffset Updated,
    DateTimeOffset? Transition);

/// Only session metadata and lifecycle events leave the parser. No prompt, tool output or answer is returned.
internal sealed class CodexWatch
{
    record Entry(long Length, DateTime Written, Activity? Data);
    readonly Dictionary<string, Entry> entries = new();
    readonly string home;
    string? lastProject;
    static readonly Regex IdPattern = new(@"[0-9a-fA-F-]{36}$");
    public CodexWatch(string home) => this.home = home;

    public List<Activity> Read(string project)
    {
        if (lastProject != project) { entries.Clear(); lastProject = project; }
        var sessions = Path.Combine(home, "sessions");
        if (!Directory.Exists(sessions)) return [];
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3,
            AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        var files = new DirectoryInfo(sessions).EnumerateFiles("rollout-*.jsonl", options)
            .OrderByDescending(x => x.LastWriteTimeUtc).Take(80).ToArray();
        var live = files.Select(x => x.FullName).ToHashSet();
        foreach (var old in entries.Keys.Where(k => !live.Contains(k)).ToList()) entries.Remove(old);
        var titles = Titles();
        List<Activity> result = [];
        foreach (var f in files)
        {
            try
            {
                if (!entries.TryGetValue(f.FullName, out var cached) || f.Length != cached.Length ||
                    f.LastWriteTimeUtc != cached.Written)
                {
                    var current = Parse(f, cached != null && f.Length > cached.Length ? cached : null, project);
                    entries[f.FullName] = cached = new(f.Length, f.LastWriteTimeUtc, current);
                }
                if (cached.Data is not { } item || !SameDirectory(item.Project, project)) continue;
                var label = titles.GetValueOrDefault(item.Id, "");
                if (label.Length == 0) label = "会话 " + item.Id[^6..];
                result.Add(item with { Title = label });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
        }
        return result.OrderByDescending(x => x.Updated).Take(30).ToList();
    }

    static bool SameDirectory(string path, string project) =>
        string.Equals(Path.TrimEndingDirectorySeparator(path.Replace(@"\\?\", "")),
            Path.TrimEndingDirectorySeparator(project.Replace(@"\\?\", "")), StringComparison.OrdinalIgnoreCase);

    static FileStream Open(string file) => new(file, FileMode.Open, FileAccess.Read,
        FileShare.ReadWrite | FileShare.Delete);
    static string Get(JsonElement e, string field) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(field, out var v) &&
        v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    Dictionary<string,string> Titles()
    {
        Dictionary<string,string> titles = new();
        try
        {
            using var f = Open(Path.Combine(home, "session_index.jsonl"));
            f.Position = Math.Max(0, f.Length - 512 * 1024);
            using var reader = new StreamReader(f);
            while (reader.ReadLine() is {} row)
            {
                try
                {
                    using var doc = JsonDocument.Parse(row);
                    var title = Get(doc.RootElement,"thread_name");
                    titles[Get(doc.RootElement,"id")] = title[..Math.Min(90,title.Length)];
                }
                catch (JsonException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return titles;
    }

    static Activity? Parse(FileInfo f, Entry? prev, string selected)
    {
        var id = IdPattern.Match(Path.GetFileNameWithoutExtension(f.Name)).Value;
        if (id == "") return null;
        using var file = Open(f.FullName);
        var project = prev?.Data?.Project;
        if (project == null)
        {
            var header = new byte[Math.Min(file.Length, 1024 * 1024)];
            file.ReadExactly(header);
            var nl = Array.IndexOf(header, (byte)10);
            if (nl < 0) return null;
            using var meta = JsonDocument.Parse(header.AsMemory(0,nl));
            if (!meta.RootElement.TryGetProperty("payload", out var p)) return null;
            project = Get(p, "cwd");
            if (!SameDirectory(project, selected)) return null;
        }

        // Large and concurrently written rollouts can have a truncated first or last row.
        const int maxScan = 16 * 1024 * 1024;
        var since = prev?.Length ?? 0;
        var length = file.Length;
        file.Position = Math.Max(Math.Max(0, since - 8192), length - maxScan);
        var buffer = new byte[length - file.Position];
        file.ReadExactly(buffer);
        var state = length - since > maxScan ? "unknown" : prev?.Data?.State ?? "unknown";
        var transition = prev?.Data?.Transition;
        DateTimeOffset updated = prev?.Data?.Updated ?? f.LastWriteTimeUtc;
        bool foundTime = false;
        for (int end = buffer.Length; end > 0;)
        {
            int start = Array.LastIndexOf(buffer, (byte)10, end - 1) + 1;
            var row = buffer.AsMemory(start, end - start);
            end = start - 1;
            if (row.Length < 8 || row.Span[0] != '{') continue;
            if (foundTime && (row.Span.IndexOf("\"event_msg\""u8) < 0 ||
                (row.Span.IndexOf("\"task_started\""u8) < 0 && row.Span.IndexOf("\"task_complete\""u8) < 0 &&
                 row.Span.IndexOf("\"turn_aborted\""u8) < 0))) continue;
            try
            {
                using var doc = JsonDocument.Parse(row);
                var root = doc.RootElement;
                if (!foundTime && DateTimeOffset.TryParse(Get(root,"timestamp"), out var ts))
                {
                    foundTime = true;
                    updated = ts;
                }
                if (Get(root,"type") != "event_msg" || !root.TryGetProperty("payload",out var p)) continue;
                var next = Get(p,"type") switch {
                    "task_started" => "started", "task_complete" => "complete",
                    "turn_aborted" => "stopped", _ => null };
                if (next != null) {
                    state = next;
                    transition = DateTimeOffset.TryParse(Get(root,"timestamp"), out var at) ? at : null;
                    break;
                }
            }
            catch (JsonException) { }
        }
        return new(id, project, "", state, updated, transition);
    }
}
