using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenBoard.Core;
using Windows.System;

namespace OpenBoard.App;

internal sealed class ProjectChatView
{
    private sealed class Draft
    {
        public string Text = "";
        public string? TaskId;
        public long? CodexTurn;
        public string Error = "";
        public ChatAgent? Agent;
    }

    private readonly Dictionary<string, Draft> drafts = new();
    private readonly HashSet<long> recoveryTried = [];
    private readonly MainWindow shell;
    private readonly ProjectChat chat;
    private readonly StackPanel messages = Ui.Column(14);
    private readonly ScrollViewer scroll;
    private readonly ComboBox provider = new ComboBox { MinWidth = 136 }.Id("chat-agent", "Agent");
    private readonly TextBlock status = Ui.Text("", 13, wrap: true).Id("chat-status");
    private readonly TextBlock destination = Ui.BodyStrong("");
    private readonly TextBlock location = Ui.Caption("");
    private readonly Button reset;
    private readonly Button send;
    private readonly Button stop;
    private readonly ProgressRing busy = new() { Width = 18, Height = 18 };
    private readonly TextBox input = new TextBox
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 72, MaxHeight = 160,
        PlaceholderText = "Describe a task for this project…",
        MaxLength = 16000,
    }.Id("chat-message", "Task instructions");

    public FrameworkElement Element { get; }
    private Project? project;
    private Draft draft = new();
    private bool changing;

    public ProjectChatView(MainWindow shell)
    {
        this.shell = shell;
        chat = new ProjectChat(shell.Model.Store, (agent, path) =>
            new SubscriptionAgent(agent, path, agent == ChatAgent.Codex ? PackagedCodex() : null));
        shell.Closed += (_, _) => chat.Shutdown();
        chat.ThreadLinked += RefreshLinks;
        chat.Changed += id =>
        {
            if (shell.IsClosing || project?.Id != id) return;
            UpdateStatus();
        };
        scroll = Ui.Scroll(messages);
        scroll.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        messages.Margin = new Thickness(0, 16, 12, 16);
        reset = Ui.Button("New task", () => Select(null)).Id("chat-new");
        send = Ui.Button("Send task", async () => await Send(), accent: true, glyph: "\uE724")
            .Id("chat-send").Tip("Send to the selected agent (Ctrl+Enter)");
        stop = Ui.Button("Stop", () => { if (project is { } p) chat.Stop(p.Id); }).Id("chat-stop");
        provider.SelectionChanged += (_, _) =>
        {
            if (!changing && provider.SelectedItem is ComboBoxItem { Tag: ChatAgent choice }) draft.Agent = choice;
            UpdateStatus();
        };
        input.TextChanged += (_, _) =>
        {
            if (!changing) draft.Text = input.Text;
            UpdateStatus();
        };
        input.KeyDown += async (_, e) =>
        {
            if (e.Key != VirtualKey.Enter ||
                !Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                    .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)) return;
            e.Handled = true;
            if (send.IsEnabled) await Send();
        };
        destination.VerticalAlignment = VerticalAlignment.Center;
        status.VerticalAlignment = VerticalAlignment.Center;
        var tools = Ui.Columns("auto,*,auto", provider, null, Ui.Row(8, stop, send));
        var notice = Ui.Text("Subscription only  ·  No API fallback  ·  Account overage settings still apply",
            12, brush: Ui.TextSecondary, wrap: true);
        var composer = Ui.Card(Ui.Column(10, Ui.Columns("*,auto", Ui.Column(3, destination, location), reset), input, tools,
            notice, Ui.Columns("auto,*", busy.Margin(0, 0, 8, 0), status)), 14);
        var panel = Ui.Rows("*,auto", scroll, composer).Margin(20, 0, 16, 16);
        panel.MaxWidth = 920;
        Element = panel.Id("project-chat");
    }

    private void RefreshLinks(string id)
    {
        if (!shell.IsClosing && shell.Model.ProjectTab == ProjectTab.Chat &&
            shell.Model.SelectedProject is { } current && current.Id == id && project?.Id == id)
            Show(current);
    }

    private async Task RecoverLinks(Project current, string folder, List<ChatTurn> turns)
    {
        var changed = false;
        foreach (var turn in turns)
        {
            if (shell.IsClosing || project?.Id != current.Id) break;
            if (turn.Agent != "codex" || turn.CodexThreadId.HasValue || turn.Outcome == "running" ||
                !recoveryTried.Add(turn.Seq)) continue;
            try { changed |= await CodexThreads.RecoverAsync(shell.Model.Store, current, folder, turn); }
            catch (CoreException ex) { shell.Model.ErrorMessage = ex.UserMessage; break; }
        }
        if (changed) RefreshLinks(current.Id);
    }

    private async Task OpenCodex(Uri uri)
    {
        try
        {
            if (await Launcher.LaunchUriAsync(uri)) return;
            shell.Model.ErrorMessage = "Windows could not open this thread. Check that Codex Desktop is installed.";
        }
        catch (Exception ex) { shell.Model.ErrorMessage = ex.Message; }
    }

    private static string? PackagedCodex()
    {
        try
        {
            var manager = new Windows.Management.Deployment.PackageManager();
            var package = manager.FindPackagesForUser("", "OpenAI.Codex_2p2nqsd0c76g0").FirstOrDefault();
            return package is null ? null : Path.Combine(package.InstalledPath, "app", "resources", "codex.exe");
        }
        catch (Exception) { return null; } // PATH and standalone CLI installs still work.
    }

    public void Show(Project current)
    {
        var switched = project?.Id != current.Id;
        project = current;
        if (!drafts.TryGetValue(current.Id, out var state)) drafts[current.Id] = state = new Draft();
        draft = state;
        var model = shell.Model;
        var folder = model.Attempt(() => model.Store.Folder(current.Id));
        changing = true;
        if (switched) input.Text = draft.Text;
        provider.Items.Clear();
        void Add(ChatAgent agent, string title)
        {
            var item = new ComboBoxItem { Content = title, Tag = agent };
            provider.Items.Add(item);
            if (draft.Agent == agent) provider.SelectedItem = item;
        }
        if (folder?.Codex == true) Add(ChatAgent.Codex, "Codex");
        if (folder?.Claude == true) Add(ChatAgent.Claude, "Claude Code");
        location.Text = folder is { Path.Length: > 0 } ? $"Can edit files in {folder.Path}" : "No local folder linked";
        location.Tip(location.Text);
        if (provider.SelectedIndex < 0 && provider.Items.Count > 0) provider.SelectedIndex = 0;
        provider.PlaceholderText = "Select agent";
        draft.Agent = (provider.SelectedItem as ComboBoxItem)?.Tag as ChatAgent?;
        changing = false;
        messages.Children.Clear();
        var turns = model.Attempt(() => model.Store.ProjectChat(current.Id)) ?? [];
        if (turns.Count == 0)
        {
            var intro = Ui.Column(10, Ui.Subtitle("Start a project task"),
                Ui.Text("Choose an agent and send instructions. OpenBoard creates a board item, saves the reply and leaves the task open for review.", wrap: true),
                Ui.Text("Continue resumes the linked Codex conversation. A new task starts a fresh conversation.", 13, brush: Ui.TextSecondary, wrap: true));
            messages.Children.Add(intro.Margin(6, 18, 6, 0));
        }
        foreach (var turn in turns)
        {
            var task = model.Tasks.FirstOrDefault(t => t.Id == turn.TaskId && t.ProjectId == current.Id);
            var when = DateTimeOffset.FromUnixTimeMilliseconds(turn.Started).ToLocalTime().ToString("g");
            var who = turn.Agent == "codex" ? "Codex" : "Claude Code";
            var running = chat.RunningTurn(current.Id) == turn.Seq;
            var heading = Ui.Caption($"You   ·   {when}");
            heading.VerticalAlignment = VerticalAlignment.Center;
            var link = Ui.Button($"{current.Key}-{turn.Number}", () => { if (task is not null) model.Open(task); });
            link.IsEnabled = task is not null;
            var result = turn.Outcome switch
            {
                "running" => running ? "Working…" : "No final reply recorded. Check the task before resuming.",
                "replied" => "Reply",
                "failed" => "Failed",
                _ => "Stopped",
            };
            var next = Ui.Button("Continue", () => Select(turn)).Id($"chat-continue-{turn.Seq}");
            next.IsEnabled = task is { Status: not TaskStatus.Done } && chat.Status(current.Id) is null;
            var open = turn.CodexLink is { } uri
                ? Ui.Button("Open in Codex", async () => await OpenCodex(uri), glyph: "\uE8A7")
                    .Id($"chat-open-codex-{turn.Seq}").Tip("Open this thread in Codex Desktop")
                : null;
            var prompt = Ui.Text(turn.Prompt, wrap: true);
            prompt.IsTextSelectionEnabled = true;
            var reply = Ui.Text(turn.Reply, wrap: true);
            reply.IsTextSelectionEnabled = true;
            var author = Ui.BodyStrong($"{who}  ·  {result}");
            author.VerticalAlignment = VerticalAlignment.Center;
            messages.Children.Add(Ui.Card(Ui.Column(8, Ui.Columns("*,auto", heading, link), prompt,
                Ui.Columns("*,auto", author, Ui.Row(8, open, next)), turn.Reply.Length == 0 ? null : reply)));
        }
        UpdateStatus();
        if (switched) Bottom();
        if (folder?.Codex == true) _ = RecoverLinks(current, folder.Path, turns);
    }

    private void Select(ChatTurn? turn)
    {
        draft.TaskId = turn?.TaskId;
        draft.CodexTurn = turn?.Agent == "codex" ? turn.Seq : null;
        if (turn is not null)
        {
            var original = turn.Agent == "codex" ? ChatAgent.Codex : ChatAgent.Claude;
            var item = provider.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is ChatAgent a && a == original);
            provider.SelectedItem = item;
            draft.Agent = item is null ? null : original;
        }
        draft.Error = "";
        UpdateStatus();
        input.Focus(FocusState.Programmatic);
    }

    private void Bottom() => scroll.DispatcherQueue.TryEnqueue(() =>
    {
        scroll.UpdateLayout();
        scroll.ChangeView(null, scroll.ScrollableHeight, null, true);
    });

    private void UpdateStatus()
    {
        if (project is null || changing) return;
        var progress = chat.Status(project.Id);
        var active = progress is not null;
        var target = shell.Model.Tasks.FirstOrDefault(t => t.Id == draft.TaskId);
        destination.Text = draft.TaskId is null ? "New task" : target is null ? "Task unavailable" : $"Continue {project.Key}-{target.Number}";
        reset.Visibility = draft.TaskId is null ? Visibility.Collapsed : Visibility.Visible;
        reset.IsEnabled = !active;
        stop.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        send.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        send.IsEnabled = !active && draft.Agent is not null && !string.IsNullOrWhiteSpace(input.Text)
            && (draft.TaskId is null || target is { Status: not TaskStatus.Done });
        input.IsReadOnly = active;
        provider.IsEnabled = !active;
        busy.IsActive = active;
        busy.Visibility = stop.Visibility;
        status.Text = progress ?? (draft.Agent is null ? "Choose Project folder… and enable Codex or Claude Code."
            : draft.Error.Length > 0 ? draft.Error : "Ctrl+Enter to send  ·  Enter for a new line");
    }

    private async Task Send()
    {
        if (project is not { } current || draft.Agent is not { } agent || !send.IsEnabled) return;
        var sent = draft;
        sent.Error = "";
        void Started(string id)
        {
            if (id != current.Id || chat.RunningTurn(id) is null || sent.Text.Length == 0) return;
            sent.Text = "";
            if (draft == sent) input.Text = "";
            shell.Model.ReloadTasks();
            if (project?.Id == current.Id) { Show(current); Bottom(); }
        }
        chat.Changed += Started;
        try
        {
            await chat.SendAsync(current, agent, sent.Text, sent.TaskId, sent.CodexTurn);
            sent.TaskId = null;
            sent.CodexTurn = null;
        }
        catch (OperationCanceledException) { sent.Error = "Sign-in check stopped."; }
        catch (Exception e) { sent.Error = e.Message; }
        finally
        {
            chat.Changed -= Started;
            if (!shell.IsClosing)
            {
                shell.Model.ReloadTasks();
                if (shell.Model.SelectedProject is { } selected && selected.Id == current.Id && project?.Id == current.Id)
                {
                    Show(selected);
                    Bottom();
                }
            }
        }
    }
}
