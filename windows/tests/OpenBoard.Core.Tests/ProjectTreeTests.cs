using OpenBoard.Core;
using Xunit;

namespace OpenBoard.Core.Tests;

public class ProjectTreeTests
{
    [Fact]
    public void CategoriesPersistWhenEmptyAndCarryNestedProjectsAndStarsAcrossRenames()
    {
        var settings = AppSettings.InMemory();
        settings.Set("sidebarProjectFolders", """{"a":"games/Arcade","b":"Games Pro"}""");
        var tree = new ProjectTree(settings);
        tree.Toggle("games/Arcade");
        tree.ToggleStar("a");
        Assert.Null(tree.SaveCategory(" Apps "));
        Assert.NotNull(tree.SaveCategory("APPS"));
        Assert.NotNull(tree.SaveCategory(" / "));
        Assert.NotNull(tree.SaveCategory("Apps", "games"));
        tree.ReorderCategory("Apps", 0);
        Assert.Null(tree.SaveCategory("Play", "games"));
        tree = new ProjectTree(settings);
        Assert.Equal(new[] { "Apps", "Play", "Games Pro" }, tree.Categories);
        Assert.True(tree.IsFolded("Play/Arcade"));
        Assert.Equal("Play/Arcade", tree.Choice("a"));
        Assert.Equal("Games Pro", tree.Choice("b"));
        tree.Move("a", "Apps");
        var root = new ProjectTree(settings).Build([P("a"), P("b")]);
        Assert.Equal("a", Assert.Single(root.Children[0].Starred).Id);
        Assert.Equal(0, root.Children[1].Count);
        Assert.Equal(2, root.Count);
        Assert.Empty(tree.Build([P("a")], "Play").Children);
    }

    [Fact]
    public void MovingLastLegacyProjectKeepsItsCategoryAndIndependentStarFolding()
    {
        var settings = AppSettings.InMemory();
        settings.Set("sidebarProjectFolders", """{"a":"Games"}""");
        var tree = new ProjectTree(settings);
        tree.ToggleStar("a");
        tree.Toggle("Games/");
        tree.Move("a", "Apps");
        var restored = new ProjectTree(settings);
        Assert.True(restored.IsFolded("Games/"));
        Assert.False(restored.IsFolded("Apps/"));
        Assert.Equal(new[] { "Games", "Apps" }, restored.Categories);
        Assert.Empty(restored.Build([P("a")]).Children[0].Starred);
        Assert.Single(restored.Build([P("a")]).Children[1].Starred);
    }

    [Fact]
    public void AlphabeticalViewPreservesManualOrderAcrossEditsAndRestarts()
    {
        var settings = AppSettings.InMemory();
        var tree = new ProjectTree(settings);
        tree.SaveCategory("apps");
        tree.SaveCategory("Games");
        tree.ReorderCategory("Games", 0);
        Assert.False(tree.AlphabeticalCategories);
        tree.AlphabeticalCategories = true;
        tree = new ProjectTree(settings);
        Assert.Equal(new[] { "apps", "Games" }, tree.Build([]).Children.Select(f => f.Name));
        tree.SaveCategory("Work", "Games");
        tree.Move("a", "Books");
        Assert.Equal(new[] { "apps", "Books", "Work" }, tree.Build([P("a")]).Children.Select(f => f.Name));
        tree.AlphabeticalCategories = false;
        Assert.Equal(new[] { "Work", "apps", "Books" }, new ProjectTree(settings).Build([P("a")]).Children.Select(f => f.Name));
    }

    [Fact]
    public void InlineStarsLeadEachListInProjectOrderEvenAfterLegacyCollapse()
    {
        var tree = new ProjectTree(AppSettings.InMemory());
        var projects = new[] { P("a"), P("b"), P("c"), P("d"), P("e") };
        foreach (var id in new[] { "a", "b", "c" }) tree.Move(id, "Games");
        tree.Toggle("Games/");
        tree.ToggleStar("c");
        tree.ToggleStar("b");
        tree.ToggleStar("e");
        var root = tree.Build(projects);
        Assert.Equal(new[] { "b", "c", "a" }, root.Children.Single().DisplayProjects.Select(p => p.Id));
        Assert.Equal(new[] { "e", "d" }, root.DisplayProjects.Select(p => p.Id));
        tree.ToggleStar("b");
        Assert.Equal(new[] { "c", "a", "b" }, tree.Build(projects).Children.Single().DisplayProjects.Select(p => p.Id));
    }

    private static Project P(string id) => new() { Id = id, Name = id };

    [Fact]
    public void StarsPersistInBoardOrderAndPreserveFolderSearchAndPlacement()
    {
        var settings = AppSettings.InMemory();
        var tree = new ProjectTree(settings);
        tree.Move("B", "Work/Design");
        tree.ToggleStar("C");
        tree.ToggleStar("B");
        var restored = new ProjectTree(settings);
        var projects = new[] { P("A"), P("B") with { Name = "Renamed" }, P("C") };
        var root = restored.Build(projects);
        Assert.Equal(3, root.Count);
        Assert.True(root.Contains("B"));
        Assert.Equal(projects[2], Assert.Single(root.Starred));
        Assert.Equal(projects[1], Assert.Single(Assert.Single(root.Children).Starred));
        Assert.Equal(projects[0], Assert.Single(root.Projects));
        Assert.Equal(projects[1], Assert.Single(restored.Build(projects, "design renamed").Children.Single().Starred));
        Assert.Empty(restored.Build(projects[..1]).Starred);
        restored.ToggleStar("B");
        restored.ToggleStar("C");
        root = new ProjectTree(settings).Build(projects);
        Assert.Empty(root.Starred);
        Assert.Equal(new[] { projects[0], projects[2] }, root.Projects);
        Assert.True(Assert.Single(root.Children).Contains("B"));
    }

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
        Assert.Equal(0, Assert.Single(restored.Children).Count);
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
