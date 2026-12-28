using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenBoard.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace OpenBoard.App;

internal static class GitDialogs
{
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
                var picker = new Windows.Storage.Pickers.FolderPicker();
                picker.FileTypeFilter.Add("*");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, shell.Handle);
                if (await picker.PickSingleFolderAsync() is { } folder) path.Text = folder.Path;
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
                shell.Sidebar.RefreshFolders();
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
