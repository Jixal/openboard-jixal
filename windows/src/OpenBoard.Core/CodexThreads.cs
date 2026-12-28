using System.Globalization;
using System.Text.Json;

namespace OpenBoard.Core;

/// Earlier builds kept the exact request and start time but discarded thread.started.
/// Only inspect the short launch window for a missing link. Never pick the latest session.
public static class CodexThreads
{
    public static async Task<bool> RecoverAsync(ProjectStore store, Project project, string folder, ChatTurn turn)
    {
        var home = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrEmpty(home))
            home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        var id = await Task.Run(() => Find(Path.Combine(home, "sessions"), folder, project.Key, turn));
        if (id is null || store.Folder(project.Id).Path != folder) return false;
        store.LinkCodexThread(turn.Seq, id.Value);
        return true;
    }

    internal static Guid? Find(string sessions, string folder, string key, ChatTurn turn)
    {
        if (turn.Agent != "codex" || turn.CodexThreadId.HasValue || !Path.IsPathFullyQualified(sessions)) return null;
        Guid? match = null;
        try
        {
            var start = DateTimeOffset.FromUnixTimeMilliseconds(turn.Started);
            for (int offset = 0; offset <= 1; offset++)
            {
                var minute = start.AddMinutes(offset).ToLocalTime();
                var directory = Path.Combine(sessions, minute.ToString("yyyy'/'MM'/'dd", CultureInfo.InvariantCulture));
                if (!Directory.Exists(directory)) continue;
                var prefix = minute.ToString("'rollout-'yyyy-MM-dd'T'HH-mm", CultureInfo.InvariantCulture);
                foreach (var path in Directory.EnumerateFiles(directory, prefix + "-*.jsonl"))
                {
                    using var input = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete));
                    if (input.ReadLine() is not { } header) continue;
                    using var doc = JsonDocument.Parse(header);
                    if (Field(doc.RootElement, "type") != "session_meta" ||
                        !doc.RootElement.TryGetProperty("payload", out var meta) ||
                        Field(meta, "source") != "exec" ||
                        !string.Equals(Field(meta, "cwd"), folder, StringComparison.OrdinalIgnoreCase) ||
                        !Guid.TryParseExact(Field(meta, "id"), "D", out var id) || id == Guid.Empty ||
                        !path.EndsWith($"-{id:D}.jsonl", StringComparison.OrdinalIgnoreCase) ||
                        !DateTimeOffset.TryParse(Field(meta, "timestamp"), CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind, out var time) ||
                        (time - start).TotalSeconds is < 0 or > 60 ||
                        !MatchesRequest(input, $"{key}-{turn.Number}", turn.Prompt)) continue;
                    if (match.HasValue) return null;
                    match = id;
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            return null;
        }
        return match;
    }

    private static string? Field(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) &&
        item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    private static bool MatchesRequest(StreamReader input, string task, string prompt)
    {
        var first = $"You are working in the linked project folder on OpenBoard task {task}.\n";
        var last = "\nCurrent user request:\n" + prompt.ReplaceLineEndings("\n").Trim();
        for (int i = 0; i < 48 && input.ReadLine() is { } line; i++)
        {
            if (!line.Contains("Current user request:", StringComparison.Ordinal)) continue;
            using var doc = JsonDocument.Parse(line);
            if (Field(doc.RootElement, "type") != "response_item" ||
                !doc.RootElement.TryGetProperty("payload", out var message) ||
                Field(message, "role") != "user" || !message.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.Array) continue;
            foreach (var part in content.EnumerateArray())
            {
                var text = Field(part, "text")?.ReplaceLineEndings("\n").Trim();
                if (text is not null && text.StartsWith(first, StringComparison.Ordinal) &&
                    text.EndsWith(last, StringComparison.Ordinal)) return true;
            }
        }
        return false;
    }
}
