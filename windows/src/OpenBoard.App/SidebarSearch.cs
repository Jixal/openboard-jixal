using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using OpenBoard.Core;
using Windows.System;

namespace OpenBoard.App;

public sealed partial class SidebarView
{
    private sealed record ProjectRow(Project Project, Button Button, TextBlock Count);

    private readonly TextBox projectSearch = new() { PlaceholderText = "Search projects" };
    private readonly List<ProjectRow> projectRows = [];
    private TextBlock projectHeading = null!;
    private Button projectImport = null!;
    private string projectQuery = "";
    private string? highlightedProject;
    private IReadOnlyList<TaskItem>? countedTasks;
    private Dictionary<string, int> openCounts = new();
    private bool FilteringProjects => projectQuery.Length > 0;

    private void SetupProjectSearch()
    {
        // The field stays mounted while rows are filtered or refreshed by agent writes.
        projectArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        projectArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        projectArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        projectHeading = Ui.Text("Projects", 13, FontWeights.SemiBold, secondaryInk);
        var add = Ui.IconButton("\uE710", "New project (Ctrl+Shift+N)", Model.BeginNewProject, 15).Id("spacebar-new-project");
        projectImport = Ui.IconButton("\uE8B5", "Import Project…", () => _ = GitDialogs.ImportProject(shell), 15).Id("sidebar-import-project");
        var category = Ui.IconButton("\uE8F4", "New category (Ctrl+Alt+G)", () => _ = EditCategory(), 15).Id("sidebar-new-category");
        add.Foreground = category.Foreground = projectImport.Foreground = secondaryInk;
        projectArea.Children.Add(Ui.Columns("*,auto,auto,auto", projectHeading, category, projectImport, add).Margin(12, 4, 6, 2));
        projectSearch.Id("project-list-filter", "Search projects").Tip("Search project names, keys and groups (Ctrl+P)");
        projectSearch.Margin = new Thickness(10, 0, 10, 8);
        Grid.SetRow(projectSearch, 1);
        projectArea.Children.Add(projectSearch);
        Grid.SetRow(treeScroll, 2);
        projectArea.Children.Add(treeScroll);

        Model.ProjectSearchRequested += () => projectSearch.DispatcherQueue.TryEnqueue(() =>
        {
            projectSearch.Focus(FocusState.Keyboard);
            projectSearch.SelectAll();
        });

        var composing = Ui.TrackComposition(projectSearch, FilterProjects);
        projectSearch.TextChanged += (_, _) => { if (!composing()) FilterProjects(); };
        projectSearch.LostFocus += (_, _) => { highlightedProject = null; HighlightProject(); };
        projectSearch.KeyDown += (_, e) =>
        {
            if (composing()) return;
            if (e.Key == VirtualKey.Escape)
            {
                projectSearch.Text = "";
                FilterProjects();
                e.Handled = true;
                return;
            }
            if (e.Key is not (VirtualKey.Up or VirtualKey.Down or VirtualKey.Enter)) return;
            e.Handled = true;
            FilterProjects();
            if (treeSource is null) Render();
            var visible = projectRows.Where(r => IsVisible(r.Button)).ToList();
            if (visible.Count == 0) return;
            var index = visible.FindIndex(r => r.Project.Id == highlightedProject);
            if (e.Key == VirtualKey.Enter)
            {
                OpenProject(visible[Math.Max(0, index)].Project.Id);
                return;
            }
            var step = e.Key == VirtualKey.Down ? 1 : -1;
            var next = visible[Math.Clamp(index + step, 0, visible.Count - 1)];
            highlightedProject = next.Project.Id;
            HighlightProject();
            next.Button.StartBringIntoView();
        };
    }

    private void FilterProjects()
    {
        var next = projectSearch.Text.Trim();
        if (next == projectQuery) return;
        projectQuery = next;
        highlightedProject = null;
        RefreshFolders();
    }

    private static bool IsVisible(FrameworkElement button)
    {
        for (FrameworkElement? item = button; item is not null; item = item.Parent as FrameworkElement)
            if (item.Visibility == Visibility.Collapsed) return false;
        return true;
    }

    private void HighlightProject()
    {
        foreach (var item in projectRows)
            item.Button.Background = item.Project.Id == highlightedProject
                ? Ui.Solid(Ui.AccentColor with { A = 0x38 })
                : item.Project.Id == Model.Destination.ProjectId && Model.ProjectDraft is null ? subtleFill : Ui.Transparent;
    }

    private void OpenProject(string id)
    {
        highlightedProject = collapsedProject = null;
        projectSearch.Text = "";
        // TextChanged can arrive after the first render of the selected project.
        FilterProjects();
        treeSignature = lastSidebarKey = null;
        revealProject = id;
        Pager.Show(id, Model);
    }

    private void RefreshOpenCounts()
    {
        if (ReferenceEquals(countedTasks, Model.Tasks)) return;
        countedTasks = Model.Tasks;
        openCounts = Model.Attempt(Model.Store.OpenTaskCounts) ?? new();
        foreach (var row in projectRows) UpdateCount(row);
    }

    private void UpdateCount(ProjectRow row)
    {
        var count = openCounts.GetValueOrDefault(row.Project.Id);
        row.Count.Text = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        row.Count.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var summary = $"{row.Project.Name} ({row.Project.Key}) · {count} open";
        row.Button.Tip(summary);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(row.Button, summary);
    }
}
