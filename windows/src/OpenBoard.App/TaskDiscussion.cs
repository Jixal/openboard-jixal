using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenBoard.Core;

namespace OpenBoard.App;

internal sealed class TaskDiscussion
{
    private readonly MainWindow shell;
    private readonly StackPanel messages = new() { Spacing = 10, Padding = new Thickness(0, 8, 8, 12) };
    private readonly ScrollViewer scroll;
    private readonly TextBox input = new()
    {
        PlaceholderText = "Write a comment or instructions for Codex",
        TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 76, MaxHeight = 148,
    };
    private readonly TextBlock status = Ui.Text("", 12, wrap: true);
    private readonly Dictionary<string, string> drafts = new();
    private readonly Button comment, send, stop, changes;
    private TaskItem? current;
    private readonly HashSet<string> sending = new();
    private string? error;
    internal Grid Element { get; } = new();

    internal TaskDiscussion(MainWindow shell)
    {
        this.shell = shell;
        scroll = Ui.Scroll(messages);
        scroll.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        input.Id("discussion-input");
        input.TextChanged += (_, _) => Update();
        comment = Ui.Button("Add comment", () => Post("comment")).Id("discussion-comment");
        var approve = Ui.Button("Approve", () => Post("approved")).Id("discussion-approve");
        changes = Ui.Button("Request changes", () => Post("changes")).Id("discussion-changes")
            .Tip("Describe the changes in the box first.");
        send = Ui.Button("Reply to Codex", Send, accent: true).Id("discussion-send");
        stop = Ui.Button("Stop", () => { if (current is { } task) shell.Chat.Stop(task.ProjectId); });
        var actions = new FlowPanel { Spacing = 6 };
        foreach (var button in new[] { comment, send, stop, approve, changes }) actions.Children.Add(button);
        var composer = Ui.Column(8, input, actions, status);
        composer.Padding = new Thickness(0, 8, 0, 12);
        Element.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Element.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(composer, 1);
        Element.Children.Add(scroll);
        Element.Children.Add(composer);
        shell.Chat.Changed += id =>
        {
            if (shell.IsClosing || current?.ProjectId != id) return;
            Update();
        };
    }

    internal void Show(TaskItem task)
    {
        var switched = task.Id != current?.Id;
        if (switched && current is { } prior)
        {
            if (input.Text.Length > 0) drafts[prior.Id] = input.Text;
            else drafts.Remove(prior.Id);
        }
        current = task;
        if (switched)
        {
            error = null;
            input.Text = drafts.GetValueOrDefault(task.Id, "");
        }
        var turns = shell.Model.Attempt(() => shell.Model.Store.Discussion(task.Id)) ?? [];
        messages.Children.Clear();
        messages.Children.Add(Ui.Text(task.Title, 15, wrap: true));
        if (turns.Count == 0) messages.Children.Add(Ui.Text("No discussion yet.", 13, wrap: true));
        foreach (var turn in turns)
        {
            var label = turn.Outcome switch
            {
                "approved" => "You · Approved",
                "changes" => "You · Changes requested",
                _ => "You",
            };
            Add(label, turn.Started, turn.Prompt);
            if (turn.Agent == "user") continue;
            var name = turn.Agent == "codex" ? "Codex" : "Claude";
            if (turn.Outcome != "replied") name += " · " + turn.Outcome;
            var reply = turn.Reply.Replace("[NEEDS INPUT]", "").TrimEnd();
            if (reply != turn.Reply.TrimEnd()) name += " · Needs input";
            Add(name, turn.Finished, turn.Reply.Length > 0 ? reply :
                shell.Chat.RunningTurn(task.ProjectId) == turn.Seq ? "Working…" : "No reply recorded.");
        }
        Update();
        if (switched || scroll.ScrollableHeight - scroll.VerticalOffset < 40)
            scroll.DispatcherQueue.TryEnqueue(() =>
            {
                if (current?.Id != task.Id) return;
                scroll.UpdateLayout();
                scroll.ChangeView(null, scroll.ScrollableHeight, null, true);
            });
    }

    private void Add(string author, long? time, string body)
    {
        var stamp = time is long at ? " · " + DateTimeOffset.FromUnixTimeMilliseconds(at).ToLocalTime().ToString("g") : "";
        var text = Ui.Text(body, 14, wrap: true);
        text.IsTextSelectionEnabled = true;
        messages.Children.Add(Ui.Card(Ui.Column(5, Ui.Caption(author + stamp), text)));
    }

    private void Update()
    {
        if (current is not { } task) return;
        var progress = shell.Chat.Status(task.ProjectId);
        var hasText = !string.IsNullOrWhiteSpace(input.Text);
        comment.IsEnabled = changes.IsEnabled = hasText;
        send.IsEnabled = hasText && task.Status != TaskStatus.Done && progress is null && !task.AgentSession.Holds();
        stop.Visibility = sending.Contains(task.Id) && progress is not null ? Visibility.Visible : Visibility.Collapsed;
        status.Text = progress ?? error ?? (task.Status == TaskStatus.Done ? "Reopen this task to reply to Codex."
            : "Reply to Codex sends task details and recent discussion. Other actions only record feedback.");
    }

    private void Post(string kind)
    {
        if (current is not { } task || shell.Model.SelectedTaskId != task.Id) return;
        var message = input.Text.Trim();
        if (message.Length == 0 && kind == "approved") message = "Approved";
        if (!shell.Model.Attempt(() => shell.Model.Store.AddComment(task.Id, kind, message))) return;
        error = null;
        input.Text = "";
        shell.Model.ReloadTasks();
        Show(task);
        scroll.UpdateLayout();
        scroll.ChangeView(null, scroll.ScrollableHeight, null, true);
    }

    private async void Send()
    {
        if (!send.IsEnabled || current is not { } task || shell.Model.SelectedTaskId != task.Id ||
            shell.Model.ProjectOf(task) is not { } project) return;
        var text = input.Text;
        sending.Add(task.Id);
        error = null;
        void Started(string id)
        {
            if (id != project.Id || shell.Chat.RunningTurn(id) is null) return;
            shell.Chat.Changed -= Started;
            if (current?.Id == task.Id && input.Text == text) input.Text = "";
            if (drafts.GetValueOrDefault(task.Id) == text) drafts.Remove(task.Id);
            shell.Model.ReloadTasks();
        }
        shell.Chat.Changed += Started;
        try { await shell.Chat.SendAsync(project, ChatAgent.Codex, text, task.Id, discussion: true); }
        catch (CoreException e) { if (current?.Id == task.Id) error = e.UserMessage; }
        catch (OperationCanceledException) { if (current?.Id == task.Id) error = "Sign-in check stopped."; }
        catch (Exception e) { if (current?.Id == task.Id) error = e.Message; }
        finally
        {
            shell.Chat.Changed -= Started;
            sending.Remove(task.Id);
            if (!shell.IsClosing)
            {
                shell.Model.ReloadTasks();
                Update();
            }
        }
    }
}
