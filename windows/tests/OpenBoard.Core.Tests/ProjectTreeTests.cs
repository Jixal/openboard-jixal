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
