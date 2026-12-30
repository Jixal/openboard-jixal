using System.Diagnostics;
using Xunit;

namespace OpenBoard.Core.Tests;

public class ProjectChatTests
{
    private sealed class Client : IChatAgent
    {
        public bool SignedIn = true;
        public readonly List<string> Requests = [];
        public readonly List<Guid?> Resumes = [];
        public Guid? NextThread;
        public Func<CancellationToken, Task<string>> Answer = _ => Task.FromResult("Tests passed");
        public Task VerifyAsync(CancellationToken token) => SignedIn ? Task.CompletedTask
            : throw new InvalidOperationException("Sign in first");
        public Task<string> RunAsync(string prompt, Action<string> progress, CancellationToken token,
            Guid? resumeThread, Action<Guid> threadStarted)
        {
            Requests.Add(prompt);
            Resumes.Add(resumeThread);
            if ((resumeThread ?? NextThread) is { } thread) threadStarted(thread);
            return Answer(token);
        }
    }

    private static Project Linked(TempStore temp)
    {
        var project = temp.Store.CreateProject("Chat");
        var folder = Directory.CreateDirectory(Path.Combine(temp.Folder, "Project work")).FullName;
        temp.Store.SetFolder(project.Id, folder, true, true, Environment.ProcessPath!);
        return project;
    }

    [Fact]
    public async Task DiscussionKeepsBriefAndReviewsSeparateAndResumesTheSameTask()
    {
        using var temp = new TempStore();
        var project = Linked(temp);
        var store = temp.Store;
        var lane = store.Lanes(project.Id).First(l => l.Status == TaskStatus.Todo);
        var task = store.CreateTask(lane.Id, "Home page", false);
        store.UpdateTask(task with { Notes = "Preview only" });
        var client = new Client { NextThread = Guid.NewGuid(), Answer = _ => Task.FromResult("Which palette? [NEEDS INPUT]") };
        var chat = new ProjectChat(store, (_, _) => client);
        store.AddComment(task.Id, "comment", "Keep the margins even");
        store.AddComment(task.Id, "changes", "Remove the border");
        Assert.Empty(store.ProjectChat(project.Id));
        Assert.Equal(lane.Id, Assert.Single(store.Tasks(project.Id)).LaneId);
        Assert.Throws<CoreException>(() => store.AddComment(task.Id, "approved", "  "));
        Assert.Throws<CoreException>(() => store.AddComment(task.Id, "running", "Invalid"));
        await chat.SendAsync(project, ChatAgent.Codex, "Compare styles", task.Id, discussion: true);
        Assert.Contains("Preview only", Assert.Single(client.Requests));
        Assert.Contains("Remove the border", client.Requests[0]);
        Assert.Equal(task.Id, Assert.Single(store.InputNeeded(project.Id)));
        store.AddComment(task.Id, "approved", "Use blue");
        Assert.Empty(store.InputNeeded(null));
        client.Answer = _ => Task.FromResult("Ready");
        await chat.SendAsync(project, ChatAgent.Codex, "Proceed", task.Id, discussion: true);
        Assert.Equal(client.NextThread, client.Resumes.Last());
        Assert.Contains("Use blue", client.Requests.Last());
        using var reopened = ProjectStore.Open(temp.Path);
        var turns = reopened.Discussion(task.Id);
        Assert.Equal(5, turns.Count);
        Assert.NotNull(turns.Last().Finished);
        Assert.Equal("Preview only", Assert.Single(reopened.Tasks(project.Id)).Notes);
        Assert.Equal(2, reopened.ProjectChat(project.Id).Count);
        Assert.DoesNotContain("Use blue", reopened.ExportJson());
    }

    [Fact]
    public async Task ContinueResumesOnlyTheSelectedThreadAfterReopenAndFailure()
    {
        using var temp = new TempStore();
        var project = Linked(temp);
        var client = new Client { NextThread = Guid.NewGuid() };
        var chat = new ProjectChat(temp.Store, (_, _) => client);
        await chat.SendAsync(project, ChatAgent.Codex, "Original task");
        var first = Assert.Single(temp.Store.ProjectChat(project.Id));
        Assert.Equal(client.NextThread, first.CodexThreadId);
        Assert.Equal($"codex://threads/{client.NextThread:D}", first.CodexLink?.AbsoluteUri);
        client.NextThread = Guid.NewGuid();
        await chat.SendAsync(project, ChatAgent.Codex, "Other task");
        using var reopened = ProjectStore.Open(temp.Path);
        chat = new ProjectChat(reopened, (_, _) => client);
        client.Answer = _ => throw new InvalidOperationException("Cannot resume");
        await chat.SendAsync(project, ChatAgent.Codex, "Continue here", first.TaskId, first.Seq);
        var failed = reopened.ProjectChat(project.Id).Last();
        Assert.Equal("failed", failed.Outcome);
        Assert.Equal(first.CodexThreadId, failed.CodexThreadId);
        Assert.DoesNotContain("Original task", client.Requests.Last());
        Assert.DoesNotContain("Other task", client.Requests.Last());
        Assert.Equal(new Guid?[] { null, null, first.CodexThreadId }, client.Resumes);
        Assert.Equal(2, reopened.Tasks(project.Id).Count);
        Assert.DoesNotContain(first.CodexThreadId!.Value.ToString(), reopened.ExportJson());
    }

    [Fact]
    public void ThreadEventAndCommandUseExactIdAndKeepSubscriptionRestrictions()
    {
        var id = Guid.NewGuid();
        Guid? received = null;
        SubscriptionAgent.ReadEvent(ChatAgent.Codex, Json.Write(new { type = "thread.started", thread_id = id }),
            _ => { }, value => received = value);
        Assert.Equal(id, received);
        Assert.Throws<InvalidOperationException>(() => SubscriptionAgent.ReadEvent(ChatAgent.Codex,
            """{"type":"thread.started","thread_id":"--last"}""", _ => { }));
        var args = SubscriptionAgent.Command(ChatAgent.Codex, "codex.exe", "folder", false, received).ArgumentList;
        Assert.Equal(new[] { "resume", id.ToString("D"), "-" }, args.TakeLast(3));
        Assert.Contains("forced_login_method=\"chatgpt\"", args);
        Assert.Contains("workspace-write", args);
        Assert.DoesNotContain("--last", args);
        Assert.DoesNotContain("resume", SubscriptionAgent.Command(ChatAgent.Codex, "codex.exe", "folder", false).ArgumentList);
    }

    [Fact]
    public void LegacyRecoveryRequiresAnUnambiguousLocalMatch()
    {
        using var temp = new TempStore();
        var start = DateTimeOffset.Now;
        var turn = new ChatTurn(1, "task", 3, "codex", "Test this", start.ToUnixTimeMilliseconds(), "replied", "OK");
        var folder = Directory.CreateDirectory(Path.Combine(temp.Folder, start.ToString("yyyy'/'MM'/'dd"))).FullName;
        Guid WriteSession()
        {
            var id = Guid.NewGuid();
            var meta = new { type = "session_meta", payload = new { source = "exec", cwd = temp.Folder, id, timestamp = start } };
            var text = "You are working in the linked project folder on OpenBoard task WEB-3.\nCurrent user request:\nTest this";
            var message = new { type = "response_item", payload = new { role = "user", content = new[] { new { text } } } };
            File.WriteAllLines(Path.Combine(folder, $"rollout-{start:yyyy-MM-ddTHH-mm-ss}-{id:D}.jsonl"),
                [Json.Write(meta), Json.Write(message)]);
            return id;
        }
        var match = WriteSession();
        Assert.Equal(match, CodexThreads.Find(temp.Folder, temp.Folder, "WEB", turn));
        Assert.Null(CodexThreads.Find(temp.Folder, "different folder", "WEB", turn));
        Assert.Null(CodexThreads.Find(temp.Folder, temp.Folder, "WEB", turn with { Prompt = "different" }));
        Assert.Null(CodexThreads.Find(temp.Folder, temp.Folder, "OTHER", turn));
        WriteSession();
        Assert.Null(CodexThreads.Find(temp.Folder, temp.Folder, "WEB", turn));
    }

    [Fact]
    public async Task SignInRequiredBeforeCreatingAnything()
    {
        using var temp = new TempStore();
        var project = Linked(temp);
        var client = new Client { SignedIn = false };
        var chat = new ProjectChat(temp.Store, (_, _) => client);
        await Assert.ThrowsAsync<InvalidOperationException>(() => chat.SendAsync(project, ChatAgent.Codex, "Request"));
        Assert.Empty(client.Requests);
        Assert.Empty(temp.Store.Tasks(project.Id));
        Assert.Empty(temp.Store.ProjectChat(project.Id));
        Assert.Null(chat.Status(project.Id));
    }

    [Fact]
    public async Task FollowUpUsesOnlyTheChosenTaskAcrossAgentsAndSurvivesReopen()
    {
        using var temp = new TempStore();
        var project = Linked(temp);
        var client = new Client();
        var providers = new List<ChatAgent>();
        var chat = new ProjectChat(temp.Store, (agent, path) =>
        {
            Assert.Equal(temp.Store.Folder(project.Id).Path, path);
            providers.Add(agent);
            return client;
        });
        await chat.SendAsync(project, ChatAgent.Codex, "First question");
        var task = Assert.Single(temp.Store.Tasks(project.Id));
        Assert.Equal(AgentSession.Idle, task.AgentSession);
        Assert.Equal(TaskStatus.Doing, task.Status);
        Assert.Contains("Tests passed", task.Notes);
        await chat.SendAsync(project, ChatAgent.Claude, "Second request");
        Assert.DoesNotContain("First question", client.Requests[1]);
        await chat.SendAsync(project, ChatAgent.Claude, "Review it", task.Id);
        Assert.Contains("First question", client.Requests[2]);
        Assert.Contains("Tests passed", client.Requests[2]);
        Assert.DoesNotContain("Second request", client.Requests[2]);
        Assert.Equal([ChatAgent.Codex, ChatAgent.Claude, ChatAgent.Claude], providers);
        using var reopened = ProjectStore.Open(temp.Path);
        Assert.Equal(2, reopened.Tasks(project.Id).Count);
        var turns = reopened.ProjectChat(project.Id);
        Assert.Equal(3, turns.Count);
        Assert.Equal(task.Id, turns[^1].TaskId);
        Assert.All(turns, t => Assert.Equal("replied", t.Outcome));
        Assert.DoesNotContain("claim", Json.Write(turns));
        var other = reopened.CreateProject("Other");
        Assert.Empty(reopened.ProjectChat(other.Id));
        Assert.Throws<CoreException>(() => reopened.StartChat(other.Id, task.Id, "codex", "wrong", "other"));
        reopened.DeleteTask(task.Id);
        Assert.Single(reopened.ProjectChat(project.Id));
    }

    [Fact]
    public async Task StopAndQuotaFailureReleaseClaimsAndNeverRetry()
    {
        using var temp = new TempStore();
        var project = Linked(temp);
        var client = new Client
        {
            NextThread = Guid.NewGuid(),
            Answer = async token => { await Task.Delay(Timeout.Infinite, token); return ""; },
        };
        var chat = new ProjectChat(temp.Store, (_, _) => client);
        var running = chat.SendAsync(project, ChatAgent.Codex, "First");
        var item = Assert.Single(temp.Store.Tasks(project.Id));
        Assert.Equal(AgentSession.Working, item.AgentSession);
        Assert.Equal(client.NextThread, Assert.Single(temp.Store.ProjectChat(project.Id)).CodexThreadId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => chat.SendAsync(project, ChatAgent.Claude, "Duplicate"));
        chat.Stop(project.Id);
        await running;
        Assert.Equal("stopped", Assert.Single(temp.Store.ProjectChat(project.Id)).Outcome);
        client.Answer = _ => throw new InvalidOperationException("Usage limit");
        client.NextThread = null;
        await chat.SendAsync(project, ChatAgent.Claude, "Continue", item.Id);
        Assert.Equal(2, client.Requests.Count);
        Assert.Equal("failed", temp.Store.ProjectChat(project.Id).Last().Outcome);
        Assert.Equal(AgentSession.Idle, Assert.Single(temp.Store.Tasks(project.Id)).AgentSession);
    }

    [Fact]
    public void OnlyVerifiedPersonalLoginsPass()
    {
        const string valid = """{"loggedIn":true,"authMethod":"claude.ai","apiProvider":"firstParty","subscriptionType":"max"}""";
        Assert.True(SubscriptionAgent.SubscriptionLogin(ChatAgent.Claude, valid, ""));
        foreach (var invalid in new[] { "", "not JSON", "{}", valid.Replace("true", "false"),
            valid.Replace("claude.ai", "api_key"), valid.Replace("firstParty", "bedrock"),
            valid.Replace("max", "unknown"), valid.Replace("}", ",\"apiKeySource\":\"apiKeyHelper\"}") })
            Assert.False(SubscriptionAgent.SubscriptionLogin(ChatAgent.Claude, invalid, ""));
        Assert.True(SubscriptionAgent.SubscriptionLogin(ChatAgent.Codex, "", "Logged in using ChatGPT\r\n"));
        Assert.False(SubscriptionAgent.SubscriptionLogin(ChatAgent.Codex, "Logged in using an API key", ""));
        Assert.False(SubscriptionAgent.SubscriptionLogin(ChatAgent.Codex, "", "Not logged in"));
    }

    [Fact]
    public void CredentialsAreRemovedAndSubscriptionModeIsPinned()
    {
        var info = new ProcessStartInfo();
        string[] vars = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_USE_BEDROCK",
            "OPENAI_API_KEY", "CODEX_API_KEY", "OPENAI_BASE_URL", "AWS_PROFILE", "CLAUDE_CODE_OAUTH_TOKEN"];
        foreach (var key in vars) info.Environment[key] = "secret";
        SubscriptionAgent.StripCredentials(info);
        Assert.All(vars, key => Assert.False(info.Environment.ContainsKey(key)));
        var codex = SubscriptionAgent.Command(ChatAgent.Codex, "codex.exe", "work", false);
        Assert.Contains("forced_login_method=\"chatgpt\"", codex.ArgumentList);
        Assert.Contains("--ignore-user-config", codex.ArgumentList);
        Assert.Equal("-", codex.ArgumentList.Last());
        var claude = SubscriptionAgent.Command(ChatAgent.Claude, "claude.exe", "work", false);
        Assert.Contains("{\"forceLoginMethod\":\"claudeai\"}", claude.ArgumentList);
        Assert.Contains("--setting-sources", claude.ArgumentList);
        foreach (var command in new[] { codex, claude })
        {
            Assert.True(command.RedirectStandardInput);
            Assert.False(command.UseShellExecute);
            Assert.DoesNotContain(command.ArgumentList, arg => arg.Contains("bypass"));
        }
    }

    [Fact]
    public void ToolOutputAndFailureDetailsAreNotReplies()
    {
        Assert.Null(SubscriptionAgent.ReadEvent(ChatAgent.Codex,
            """{"type":"item.completed","item":{"type":"command_execution","text":"not for chat"}}""", _ => { }));
        Assert.Equal("Hello", SubscriptionAgent.ReadEvent(ChatAgent.Codex,
            """{"type":"item.completed","item":{"type":"agent_message","text":"Hello"}}""", _ => { }));
        Assert.Equal("Hi", SubscriptionAgent.ReadEvent(ChatAgent.Claude,
            """{"type":"result","subtype":"success","is_error":false,"result":"Hi"}""", _ => { }));
        Assert.Throws<InvalidOperationException>(() => SubscriptionAgent.ReadEvent(ChatAgent.Claude,
            """{"type":"result","subtype":"success","is_error":true,"result":"quota error"}""", _ => { }));
    }
}
