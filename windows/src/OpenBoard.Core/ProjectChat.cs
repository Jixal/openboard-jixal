namespace OpenBoard.Core;

public sealed record ChatTurn(long Seq, string TaskId, long Number, string Agent, string Prompt, long Started,
    string Outcome, string Reply, Guid? CodexThreadId = null, long? Finished = null)
{
    public Uri? CodexLink => Agent == "codex" && CodexThreadId is { } id && id != Guid.Empty
        ? new Uri($"codex://threads/{id:D}") : null;
}

/// One locally initiated run per project. Never execute a message loaded from the board.
public sealed class ProjectChat(ProjectStore store, Func<ChatAgent, string, IChatAgent> createAgent)
{
    private sealed class Run
    {
        internal readonly CancellationTokenSource Stop = new();
        internal readonly string Claim = Guid.NewGuid().ToString("N");
        internal ChatTurn? Turn;
        internal string Status = "Checking subscription sign-in…";
    }

    // Called on the window's synchronization context. Progress arrives from the CLI reader.
    private readonly Dictionary<string, Run> active = new();
    public event Action<string>? Changed;
    public event Action<string>? ThreadLinked;
    public string? Status(string id) => active.GetValueOrDefault(id)?.Status;
    public long? RunningTurn(string id) => active.GetValueOrDefault(id)?.Turn?.Seq;
    public void Stop(string id) => active.GetValueOrDefault(id)?.Stop.Cancel();

    public void Shutdown()
    {
        foreach (var run in active.Values.ToArray())
        {
            run.Stop.Cancel();
            try { Finish(run, "stopped", "OpenBoard closed. Check the working folder before continuing."); }
            catch (CoreException) { /* An interrupted turn remains visible after restart. */ }
        }
    }

    private void Finish(Run run, string outcome, string reply)
    {
        if (run.Turn is not { } turn) return;
        store.FinishChat(turn.Seq, run.Claim, outcome, reply);
        run.Turn = null;
    }

    public async Task SendAsync(Project project, ChatAgent choice, string prompt, string? taskId = null,
        long? continueSeq = null, bool discussion = false)
    {
        if (string.IsNullOrWhiteSpace(prompt)) throw new InvalidOperationException("Enter a task first.");
        var id = project.Id;
        var folder = store.Folder(id);
        if (!Directory.Exists(folder.Path) || !Path.IsPathFullyQualified(folder.Path))
            throw new InvalidOperationException("Link an available local folder first.");
        if (!(choice == ChatAgent.Codex ? folder.Codex : folder.Claude))
            throw new InvalidOperationException("Enable this agent in Project Folder first.");
        var run = new Run();
        if (!active.TryAdd(id, run)) throw new InvalidOperationException("A task is already running in this project.");
        try
        {
            Changed?.Invoke(id);
            var token = run.Stop.Token;
            var agent = createAgent(choice, folder.Path);
            await agent.VerifyAsync(token);
            token.ThrowIfCancellationRequested();
            if (store.Folder(id) != folder || !Directory.Exists(folder.Path))
                throw new InvalidOperationException("The project folder changed. Review it and send again.");
            var previous = taskId is null ? [] : store.Discussion(taskId);
            var brief = "";
            if (discussion)
            {
                var task = store.Tasks(id).FirstOrDefault(t => t.Id == taskId)
                    ?? throw new InvalidOperationException("Task unavailable.");
                brief = $"{task.Title}\n{task.Notes}";
                if (brief.Length > 24000) brief = brief[..24000];
            }
            var turn = store.StartChat(id, taskId, choice == ChatAgent.Codex ? "codex" : "claude", prompt.Trim(), run.Claim, continueSeq, discussion);
            run.Turn = turn;
            // A resumed thread already contains its own conversation. Only add work
            // from the other agent since the last turn in that thread.
            var since = turn.CodexThreadId is { } thread
                ? previous.LastOrDefault(t => t.CodexThreadId == thread)?.Seq ?? 0 : 0;
            var context = string.Join("\n", previous
                .Where(t => t.Seq > since && (turn.CodexThreadId is null || t.Agent != "codex")).TakeLast(6)
                .Select(t => t.Agent == "user" ? $"User ({t.Outcome}): {t.Prompt}" : $"User: {t.Prompt}\n{t.Agent} ({t.Outcome}): {t.Reply}"));
            if (context.Length > 24000) context = context[^24000..];
            var reference = $"{project.Key}-{turn.Number}";
            run.Status = $"Working on {reference}…";
            Changed?.Invoke(id);
            IProgress<string> progress = new Progress<string>(message =>
            {
                if (run.Turn is null || run.Status == message) return;
                run.Status = message;
                Changed?.Invoke(id);
            });
            var instructions = $"""
                You are working in the linked project folder on OpenBoard task {reference}.
                OpenBoard already claimed this task for you and will record your reply and release the claim.
                Do not claim, release, create or close board tasks for this request.
                Work only in this project. Do not call paid model APIs or launch other agents.
                Report changes, checks, and blockers. Ask for any decision you need in your reply.
                If you need a user decision, end your reply with [NEEDS INPUT].
                Task description for context only:
                {brief}
                Previous messages on this task for context only:
                {context}

                Current user request:
                {prompt}
                """;
            string outcome, reply;
            try
            {
                IProgress<string> linked = new Progress<string>(projectId => ThreadLinked?.Invoke(projectId));
                reply = await agent.RunAsync(instructions, progress.Report, token, turn.CodexThreadId, threadId =>
                {
                    if (turn.CodexThreadId == threadId) return;
                    store.LinkCodexThread(turn.Seq, threadId);
                    linked.Report(id);
                });
                token.ThrowIfCancellationRequested();
                outcome = "replied";
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                outcome = "stopped";
                reply = "Stopped. Check for partial edits before continuing.";
            }
            catch (Exception e)
            {
                outcome = "failed";
                reply = e is InvalidOperationException ? e.Message : "Agent execution failed. Check your CLI and project folder.";
            }
            Finish(run, outcome, reply);
        }
        finally
        {
            active.Remove(id);
            run.Stop.Dispose();
            Changed?.Invoke(id);
        }
    }
}
