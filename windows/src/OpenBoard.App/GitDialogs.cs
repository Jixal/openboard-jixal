using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenBoard.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace OpenBoard.App;

internal static class GitDialogs
{
    private static async Task<string?> PickFolder(MainWindow shell)
    {
        var picker = new Windows.Storage.Pickers.FolderPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, shell.Handle);
        return (await picker.PickSingleFolderAsync())?.Path;
    }

    public static async Task ImportProject(MainWindow shell)
    {
        var model = shell.Model;
        if (model.ProjectDraft is not null) return;
        var folder = new TextBox { PlaceholderText = @"C:\Projects\example" }.Id("import-project-path");
        var name = new TextBox { Header = "Project name", PlaceholderText = "Name in OpenBoard" }.Id("import-project-name");
        var key = new TextBox { Header = "Key", MaxLength = 5, CharacterCasing = CharacterCasing.Upper }.Id("import-project-key");
        var codex = new CheckBox { Content = "Codex", IsChecked = true }.Id("import-project-codex");
        var claude = new CheckBox { Content = "Claude Code", IsChecked = true }.Id("import-project-claude");
        var error = Ui.Text("", wrap: true).Id("import-project-error");
        var browse = Ui.Button("Browse…", async () =>
        {
            try
            {
                if (await PickFolder(shell) is { } path) folder.Text = path;
            }
            catch (Exception ex) { error.Text = ex.Message; }
        }).Id("import-project-browse");
        name.TextChanged += (_, _) =>
        {
            try { key.PlaceholderText = model.Store.SuggestProjectKey(name.Text.Trim()); }
            catch (CoreException) { key.PlaceholderText = "AUTO"; }
        };
        var dialog = new ContentDialog
        {
            Title = "Import Project",
            Content = Ui.Column(10,
                Ui.Text("Choose the folder you open in Codex or Claude Code. This creates one top-level project. Past chats and tasks are not imported.", wrap: true),
                Ui.BodyStrong("Project folder"), Ui.Columns("*,auto", folder, browse),
                Ui.Columns("*,12,96", name, null, key),
                Ui.BodyStrong("Set up AI tools"), Ui.Row(16, codex, claude),
                Ui.Text("Selected tools get MCP access to your board, instructions and progress hooks in this folder. Only connect trusted folders. Reopen each client to review its prompts.",
                    13, brush: Ui.TextSecondary, wrap: true), error),
            PrimaryButtonText = "Import Project", CloseButtonText = "Cancel", IsPrimaryButtonEnabled = false,
        };
        void Validate() => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(folder.Text) && !string.IsNullOrWhiteSpace(name.Text);
        folder.TextChanged += (_, _) => Validate();
        name.TextChanged += (_, _) => Validate();
        Project? created = null;
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            var selected = new ProjectFolder(folder.Text.Trim(), codex.IsChecked == true, claude.IsChecked == true);
            var title = name.Text.Trim();
            var prefix = key.Text.Trim();
            try
            {
                created = await Task.Run(() => model.Store.ImportProjectFolder(title, prefix, selected, CommandPath.Executable));
            }
            catch (CoreException ex) { error.Text = ex.UserMessage; e.Cancel = true; }
            finally { deferral.Complete(); }
        };
        await shell.ShowDialog(dialog);
        if (created is null) return;
        model.Pager.FinishPending(model);
        model.Reload();
        model.Destination = Destination.Project(created.Id);
        model.ProjectTab = ProjectTab.Overview;
    }

    public static async Task Repository(MainWindow shell, Project project)
    {
        var model = shell.Model;
        if (model.Attempt(() => model.Store.Folder(project.Id)) is not { } current) return;
        var path = new TextBox { Text = current.Path, PlaceholderText = @"C:\Projects\example" }.Id("repository-path");
        var error = Ui.Text("", wrap: true);
        var browse = Ui.Button("Browse…", async () =>
        {
            try
            {
                if (await PickFolder(shell) is { } folder) path.Text = folder;
            }
            catch (Exception ex) { error.Text = ex.Message; }
        }).Id("project-folder-browse");
        var codex = new CheckBox { Content = "Codex", IsChecked = current.Path.Length == 0 || current.Codex }.Id("folder-codex");
        var claude = new CheckBox { Content = "Claude Code", IsChecked = current.Path.Length == 0 || current.Claude }.Id("folder-claude");
        var info = Ui.Text("", 13, brush: Ui.TextSecondary, wrap: true);
        void Refresh()
        {
            var linked = !string.IsNullOrWhiteSpace(path.Text);
            codex.IsEnabled = claude.IsEnabled = linked;
            info.Text = !linked ? "Leave blank to unlink and remove OpenBoard’s setup from the previous folder."
                : codex.IsChecked == true || claude.IsChecked == true
                ? "Save adds MCP access to your board, project instructions and progress hooks in this folder. Files can include local paths. Reopen each client and review its trust prompts."
                : "Link the folder only. Saving removes any agent setup OpenBoard previously added.";
        }
        path.TextChanged += (_, _) => Refresh();
        codex.Click += (_, _) => Refresh();
        claude.Click += (_, _) => Refresh();
        Refresh();
        var dialog = new ContentDialog
        {
            Title = $"Project folder for {project.Name}",
            Content = Ui.Column(8, Ui.BodyStrong("Local folder"), Ui.Columns("*,auto", path, browse),
                Ui.Text("Choose the project root. Git repositories also support commit links.", 13, brush: Ui.TextSecondary, wrap: true),
                Ui.BodyStrong("Set up AI tools"), Ui.Row(16, codex, claude), info, error),
            PrimaryButtonText = "Save", CloseButtonText = "Cancel",
        };
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            var selected = new ProjectFolder(path.Text.Trim(), codex.IsChecked == true, claude.IsChecked == true);
            try
            {
                await Task.Run(() => model.Store.SetFolder(project.Id, selected.Path, selected.Codex, selected.Claude, CommandPath.Executable));
            }
            catch (CoreException ex) { error.Text = ex.UserMessage; e.Cancel = true; }
            finally { deferral.Complete(); }
        };
        await shell.ShowDialog(dialog);
    }

    public static void RenderCommit(MainWindow shell, StackPanel panel, TaskItem task)
    {
        panel.Children.Clear();
        var edit = Ui.Button(task.CommitId is null ? "Link commit…" : "Change…", () => _ = Edit(shell, task)).Id("panel-commit-edit");
        panel.Children.Add(Ui.Columns("*,auto", Ui.BodyStrong("Git commit"), edit));
        if (task.CommitId is not { } id) return;
        var copy = Ui.IconButton("", "Copy full commit ID", () =>
        {
            var data = new DataPackage();
            data.SetText(id);
            Clipboard.SetContent(data);
        });
        var details = Ui.Button(id[..Math.Min(7, id.Length)], () => _ = ShowDetails(shell, task.ProjectId, id)).Tip(id);
        panel.Children.Add(Ui.Row(6, details, copy));
        if (task.CommitDate is { } date) panel.Children.Add(Ui.Caption(date));
    }

    private static async Task Edit(MainWindow shell, TaskItem task)
    {
        var input = new TextBox { Header = "Commit ID", Text = task.CommitId ?? "", PlaceholderText = "Short or full hash" }.Id("commit-id");
        var error = Ui.Text("", wrap: true);
        var dialog = new ContentDialog
        {
            Title = "Link Git commit",
            Content = Ui.Column(8, input, Ui.Text("Choose a Git working tree from the Project Folder menu.", wrap: true), error),
            PrimaryButtonText = "Save", SecondaryButtonText = task.CommitId is null ? "" : "Unlink", CloseButtonText = "Cancel",
        };
        void Save(string? id, ContentDialogButtonClickEventArgs e)
        {
            try { shell.Model.Store.SetCommit(task, id); }
            catch (CoreException ex) { error.Text = ex.UserMessage; e.Cancel = true; }
        }
        dialog.PrimaryButtonClick += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(input.Text)) { error.Text = "Enter a commit ID."; e.Cancel = true; return; }
            Save(input.Text.Trim(), e);
        };
        dialog.SecondaryButtonClick += (_, e) => Save(null, e);
        if (await shell.ShowDialog(dialog) != ContentDialogResult.None) shell.Model.ReloadTasks();
    }

    private static async Task ShowDetails(MainWindow shell, string projectId, string id)
    {
        var model = shell.Model;
        CommitDetails details;
        try { details = await Task.Run(() => model.Store.CommitDetails(projectId, id)); }
        catch (CoreException ex) { model.ErrorMessage = ex.UserMessage; return; }
        var text = new TextBlock { Text = details.Text, IsTextSelectionEnabled = true, FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas") };
        var scroll = Ui.Scroll(text);
        scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        scroll.HorizontalScrollMode = ScrollMode.Enabled;
        scroll.MaxHeight = 480;
        var dialog = new ContentDialog { Title = id[..Math.Min(7, id.Length)], Content = scroll, CloseButtonText = "Close" };
        if (Uri.TryCreate(details.GithubUrl, UriKind.Absolute, out var url) && url.Scheme == "https" && url.Host == "github.com")
        {
            dialog.PrimaryButtonText = "Open on GitHub";
            if (await shell.ShowDialog(dialog) == ContentDialogResult.Primary) await Launcher.LaunchUriAsync(url);
        }
        else await shell.ShowDialog(dialog);
    }
}
