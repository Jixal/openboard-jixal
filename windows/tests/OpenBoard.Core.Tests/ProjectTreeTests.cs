using OpenBoard.Core;
using Xunit;

namespace OpenBoard.Core.Tests;

public class ProjectTreeTests
{
    private static Project P(string id) => new() { Id = id, Name = id };

    [Fact]
    public void ProjectsStayAtRootInBoardOrderIncludingNamesThatLookLikeFolders()
    {
        var projects = new[] { P("Rock & Roll"), P("Work/Design"), P("Apps"), P("Other projects") };
        var settings = AppSettings.InMemory();
        settings.Set("sidebarCollapsedFolders", "[\"Apps\",\"Other projects\"]");
        var root = new ProjectTree(settings).Build(projects);
        Assert.Empty(root.Children);
        Assert.Equal(projects, root.Projects);
    }

    [Fact]
    public void OnlyExplicitMovesChangeGroupsAndClearingRestoresBoardOrder()
    {
        var settings = AppSettings.InMemory();
        var tree = new ProjectTree(settings);
        var projects = new[] { P("A"), P("B"), P("C") };
        tree.Move("B", "Design");
        var grouped = tree.Build(projects);
        Assert.Equal(new[] { "A", "C" }, grouped.Projects.Select(p => p.Id));
        Assert.Equal("B", Assert.Single(Assert.Single(grouped.Children).Projects).Id);
        tree.Move("B", "");
        var restored = new ProjectTree(settings).Build(projects);
        Assert.Empty(restored.Children);
        Assert.Equal(projects, restored.Projects);
    }

    [Fact]
    public void RememberFoldersAndCollapseWhenProjectsAreRenamed()
    {
        var settings = AppSettings.InMemory();
        var tree = new ProjectTree(settings);
        tree.Move("a", @" Work / /Games\UI ");
        tree.Move("b", "work/Games");
        tree.Toggle("Work/Games");
        var restored = new ProjectTree(settings);
        var projects = new[] { P("a") with { Name = "Renamed" }, P("b") };
        var work = Assert.Single(restored.Build(projects).Children);
        var games = Assert.Single(work.Children);
        Assert.Equal("Work/Games", games.Path);
        Assert.True(restored.IsFolded(games.Path));
        Assert.True(games.Contains("a"));
        Assert.Equal("Renamed", Assert.Single(Assert.Single(games.Children).Projects).Name);
        restored.Move("a", "");
        restored.Toggle(games.Path);
        Assert.False(new ProjectTree(settings).IsFolded(games.Path));
        Assert.Equal("", new ProjectTree(settings).Choice("a"));
    }

    [Fact]
    public void SearchMatchesNamesKeysAndGroupsWithoutChangingFolders()
    {
        var tree = new ProjectTree(AppSettings.InMemory());
        var rock = P("a") with { Name = "Rock & Roll", Key = "ROCK" };
        var chart = P("b") with { Name = "Star Chart", Key = "SC" };
        var projects = new[] { rock, chart };
        tree.Move(rock.Id, "Games/Arcade");
        tree.Toggle("Games");
        var result = tree.Build(projects, "  ARCADE roll  ");
        Assert.Equal(1, result.Count);
        Assert.True(result.Contains(rock.Id));
        Assert.Equal(chart, Assert.Single(tree.Build(projects, "sc").Projects));
        Assert.Equal(0, tree.Build(projects, "other").Count);
        Assert.Equal(2, tree.Build(projects).Count);
        Assert.True(tree.IsFolded("Games"));
    }

    [Fact]
    public void SearchShortcutRevealsSidebarWithoutOpeningAPresentation()
    {
        using var temp = new TempStore(seeded: true);
        var model = temp.Model();
        model.IsSidebarVisible = false;
        var requests = 0;
        model.ProjectSearchRequested += () => requests++;
        var search = PaletteCommand.Matching(model, "search projects").Single(item => item.Id == "all-projects");
        search.Run(model);
        search.Run(model);
        Assert.True(model.IsSidebarVisible);
        Assert.Null(model.OpenPresentation);
        Assert.Equal(2, requests);
    }

    [Fact]
    public void CountsExcludeFinishedAndArchivedWorkAcrossProjects()
    {
        using var temp = new TempStore();
        var store = temp.Store;
        var a = store.CreateProject("A");
        var b = store.CreateProject("B");
        var lanes = store.Lanes(a.Id);
        var task = store.CreateTask(lanes[0].Id, "Open", false);
        var archived = store.CreateTask(lanes[1].Id, "Archive", false);
        store.CreateTask(store.Lanes(b.Id)[1].Id, "Other", false);
        Assert.Equal(2, store.OpenTaskCounts()[a.Id]);
        store.ArchiveTask(archived.Id);
        Assert.Equal(1, store.OpenTaskCounts()[a.Id]);
        store.MoveTask(task.Id, lanes[^1].Id, 0);
        var counts = store.OpenTaskCounts();
        Assert.Equal(0, counts.GetValueOrDefault(a.Id));
        Assert.Equal(1, counts[b.Id]);
    }

    [Fact]
    public void HeaderIsDefaultAndKeepsReadableContrastForLightAndDarkToolbars()
    {
        var settings = AppSettings.InMemory();
        Assert.Equal(ThemeTint.Header, settings.Choice(SettingKey.ThemeTint, ThemeTint.Window));
        settings.Set(SettingKey.ThemeTint, ThemeTint.Off);
        Assert.Equal(ThemeTint.Off, settings.Choice(SettingKey.ThemeTint, ThemeTint.Header));
        static double Linear(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        foreach (var color in new[] { "#000000", "#FFFFFF", "#FFFF00", "#FF0000", "#00FFFF", "#006060", "#4040FF" })
        foreach (var dark in new[] { true, false })
        {
            var theme = SpaceTheme.Make([color], ThemeMode.Auto, 1, 0);
            var (r, g, b) = Hsb.FromHex(theme.HeaderColor(color, dark))!.Value.Rgb();
            var luminance = 0.2126 * Linear(r) + 0.7152 * Linear(g) + 0.0722 * Linear(b);
            var contrast = dark ? 1.05 / (luminance + 0.05) : (luminance + 0.05) / 0.05;
            Assert.True(contrast >= 4.5);
        }
    }

    [Fact]
    public void DecisionShortcutFiltersExistingTasksAndBoardClearsIt()
    {
        using var temp = new TempStore(seeded: true);
        var model = temp.Model();
        var project = model.Projects[0];
        model.Destination = Destination.Project(project.Id);
        Assert.Null(model.DecisionLabel);
        model.CreateLabel("Decision", "orange", project);
        var decision = Assert.IsType<TaskLabel>(model.DecisionLabel);
        model.ShowTaskLayout(WorkLayout.List, decision);
        Assert.True(model.ShowingDecisions);
        Assert.False(model.MatchesFilters(model.Tasks[0]));
        model.ShowTaskLayout(WorkLayout.Kanban);
        Assert.False(model.HasActiveFilters);
        Assert.False(model.ShowingDecisions);
    }

    [Fact]
    public void ManyProjectsRemainAccessibleAfterGrouping()
    {
        var projects = Enumerable.Range(1, 39).Select(i => P(i.ToString())).ToArray();
        var tree = new ProjectTree(AppSettings.InMemory());
        tree.Move("39", "Archive");
        var root = tree.Build(projects);
        Assert.Equal(39, root.Count);
        Assert.True(root.Children.Last().Contains("39"));
        Assert.Equal(38, root.Projects.Count);
    }
}
