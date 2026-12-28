using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace OpenBoard.Core;

public enum ChatAgent { Codex, Claude }

public interface IChatAgent
{
    Task VerifyAsync(CancellationToken token);
    Task<string> RunAsync(string prompt, Action<string> progress, CancellationToken token,
        Guid? resumeThread, Action<Guid> threadStarted);
}

/// Start the installed native CLI directly. No shell, API client, retries, or provider fallback.
/// Both calls use the same resolved executable, environment and working directory.
public sealed class SubscriptionAgent : IChatAgent
{
    private readonly ChatAgent agent;
    private readonly ProcessStartInfo check;

    public SubscriptionAgent(ChatAgent agent, string folder, string? packagedCodex = null)
    {
        this.agent = agent;
        var exe = FindExecutable(agent, packagedCodex);
        check = Command(agent, exe, folder, true);
    }

    private static string FindExecutable(ChatAgent agent, string? packagedCodex)
    {
        var name = agent == ChatAgent.Codex ? "codex.exe" : "claude.exe";
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Prepend(Path.Combine(home, ".local", "bin"));
        foreach (var entry in dirs)
        {
            var dir = entry.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(dir) || dir.StartsWith(@"\\", StringComparison.Ordinal)) continue;
            var path = Path.Combine(dir, name);
            if (File.Exists(path)) return path;
        }
        if (agent == ChatAgent.Codex && File.Exists(packagedCodex)) return packagedCodex;
        throw new InvalidOperationException($"Install the native {name} command on PATH and restart OpenBoard.");
    }

    internal static ProcessStartInfo Command(ChatAgent agent, string exe, string folder, bool verify, Guid? resumeThread = null)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        StripCredentials(info);
        string[] args = (agent, verify) switch
        {
            (ChatAgent.Codex, true) => ["login", "status"],
            (ChatAgent.Codex, false) => ["exec", "--ignore-user-config", "-c", "forced_login_method=\"chatgpt\"",
                "-c", "model_provider=\"openai\"", "--sandbox", "workspace-write", "--skip-git-repo-check", "--json"],
            (ChatAgent.Claude, true) => ["auth", "status"],
            (ChatAgent.Claude, false) => ["-p", "--output-format", "json", "--permission-mode", "acceptEdits",
                "--setting-sources", "", "--settings", "{\"forceLoginMethod\":\"claudeai\"}", "--strict-mcp-config"],
            _ => throw new ArgumentOutOfRangeException(nameof(agent)),
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        if (!verify && agent == ChatAgent.Codex)
        {
            if (resumeThread is { } thread)
            {
                if (thread == Guid.Empty) throw new InvalidOperationException("Invalid Codex thread ID.");
                info.ArgumentList.Add("resume");
                info.ArgumentList.Add(thread.ToString("D"));
            }
            info.ArgumentList.Add("-");
        }
        return info;
    }

    internal static void StripCredentials(ProcessStartInfo info)
    {
        string[] prefixes = ["OPENAI_", "CODEX_", "ANTHROPIC_", "CLAUDE_", "AZURE_OPENAI_", "AWS_", "GOOGLE_", "CLOUD_ML_", "BEDROCK_"];
        foreach (var key in info.Environment.Keys.ToArray())
        {
            if (key.Equals("CODEX_HOME", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("CLAUDE_CONFIG_DIR", StringComparison.OrdinalIgnoreCase)) continue;
            if (prefixes.Any(prefix => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ||
                key.Equals("CLAUDECODE", StringComparison.OrdinalIgnoreCase))
                info.Environment.Remove(key);
        }
    }

    internal static bool SubscriptionLogin(ChatAgent agent, string stdout, string stderr)
    {
        if (agent == ChatAgent.Codex)
        {
            var lines = (stdout + "\n" + stderr).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return lines.Any(line => line.Equals("Logged in using ChatGPT", StringComparison.OrdinalIgnoreCase))
                && !lines.Any(line => line.Contains("API key", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("token", StringComparison.OrdinalIgnoreCase));
        }
        try
        {
            using var doc = JsonDocument.Parse(stdout);
            var auth = doc.RootElement;
            return auth.ValueKind == JsonValueKind.Object
                && auth.TryGetProperty("loggedIn", out var logged) && logged.ValueKind == JsonValueKind.True
                && Field(auth, "authMethod") == "claude.ai" && Field(auth, "apiProvider") == "firstParty"
                && Field(auth, "subscriptionType") is "pro" or "max" or "team" or "ultra" or "enterprise"
                && (!auth.TryGetProperty("apiKeySource", out var source) || source.ValueKind == JsonValueKind.Null
                    || Field(auth, "apiKeySource") == "none");
        }
        catch (JsonException) { return false; }
    }

    public async Task VerifyAsync(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        int code;
        try
        {
            code = await Execute(check, null, s => AppendLimited(stdout, s), s => AppendLimited(stderr, s), timeout.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvalidOperationException("Sign-in check timed out. No task was sent.");
        }
        if (code != 0 || !SubscriptionLogin(agent, stdout.ToString(), stderr.ToString()))
        {
            var login = agent == ChatAgent.Codex ? "codex login with ChatGPT" : "claude auth login with your Claude plan";
            throw new InvalidOperationException($"Subscription sign-in could not be verified. Run {login}. No task was sent.");
        }
    }

    private static void AppendLimited(StringBuilder builder, string line)
    {
        if (builder.Length + line.Length > 65536) throw new InvalidOperationException("Unexpected sign-in response.");
        builder.AppendLine(line);
    }

    private static string? Field(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var f) && f.ValueKind == JsonValueKind.String
            ? f.GetString() : null;

    internal static string? ReadEvent(ChatAgent agent, string line, Action<string> progress, Action<Guid>? threadStarted = null)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        if (agent == ChatAgent.Claude)
        {
            if (Field(root, "type") != "result" || Field(root, "subtype") != "success"
                || !root.TryGetProperty("is_error", out var error) || error.ValueKind != JsonValueKind.False)
                throw new InvalidOperationException("Claude Code stopped without a result. Check your plan limits and permissions.");
            return Field(root, "result");
        }
        if (Field(root, "type") == "thread.started")
        {
            if (!Guid.TryParseExact(Field(root, "thread_id"), "D", out var id) || id == Guid.Empty)
                throw new InvalidOperationException("Codex returned an invalid thread ID.");
            threadStarted?.Invoke(id);
            return null;
        }
        if (Field(root, "type") == "turn.failed")
            throw new InvalidOperationException("Codex stopped. Check your plan limits and permissions.");
        if (!root.TryGetProperty("item", out var item)) return null;
        var kind = Field(item, "type");
        if (Field(root, "type") == "item.completed" && kind == "agent_message") return Field(item, "text");
        if (Field(root, "type") == "item.started")
            progress(kind switch
            {
                "command_execution" => "Running a command…",
                "file_change" => "Editing files…",
                "mcp_tool_call" => "Using a project tool…",
                _ => "Working…",
            });
        return null;
    }

    public async Task<string> RunAsync(string prompt, Action<string> progress, CancellationToken token,
        Guid? resumeThread, Action<Guid> threadStarted)
    {
        var run = Command(agent, check.FileName, check.WorkingDirectory, false, resumeThread);
        Guid? observed = null;
        void Started(Guid id)
        {
            if ((resumeThread ?? observed) is { } expected && expected != id)
                throw new InvalidOperationException("Codex returned a different thread. The original link was kept.");
            if (observed is null) threadStarted(id);
            observed = id;
        }
        string? reply = null;
        // Never write raw command output, login diagnostics, or tool payloads into the board.
        var code = await Execute(run, prompt, line => reply = ReadEvent(agent, line, progress, Started) ?? reply, _ => { }, token);
        if (resumeThread.HasValue && (code != 0 || observed is null))
            throw new InvalidOperationException("Codex could not resume this thread. Check it in Codex or choose New task.");
        if (code != 0 || string.IsNullOrWhiteSpace(reply))
            throw new InvalidOperationException($"Agent exited without a response (exit {code}). Check the CLI, sign-in and usage limits.");
        return reply;
    }

    private static async Task<int> Execute(ProcessStartInfo info, string? input, Action<string> stdout,
        Action<string> stderr, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start the agent.");
        void Stop()
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        using var registration = token.Register(Stop);
        async Task Read(StreamReader reader, Action<string> handle)
        {
            try
            {
                while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line) handle(line);
            }
            catch { Stop(); throw; }
        }
        try
        {
            var output = Read(process.StandardOutput, stdout);
            var errors = Read(process.StandardError, stderr);
            if (input is not null) await process.StandardInput.WriteAsync(input.AsMemory(), token).ConfigureAwait(false);
            process.StandardInput.Close();
            await Task.WhenAll(output, errors, process.WaitForExitAsync(token)).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return process.ExitCode;
        }
        finally { Stop(); }
    }
}
