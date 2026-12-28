using OpenBoard.Core;
using Xunit;

namespace OpenBoard.Core.Tests;

public class ProjectTreeTests
{
    private static Project P(string id) => new() { Id = id, Name = id };

    [Fact]
    public void UsesClosestLinkedAncestorAndKeepsAllProjectsInBoardOrder()
    {
        var projects = new[] { P("A"), P("B"), P("C"), P("D"), P("E") };
        string PathOf(Project p) => p.Id switch
        {
            "A" => @"D:\Work\Apps\Sub\A",
            "B" => @"D:\Work\Apps",
            "C" => @"D:\Work\AppsPlus\C",
            "D" => @"D:\Work\apps\D",
            _ => "",
        };
        var root = new ProjectTree(AppSettings.InMemory()).Build(projects, PathOf);
        Assert.Equal(5, root.Count);
        Assert.Equal(new[] { "Apps", "AppsPlus", "Other projects" }, root.Children.Select(f => f.Name));
        Assert.Equal(new[] { "A", "B", "D" }, root.Children[0].Projects.Select(p => p.Id));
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
        var work = Assert.Single(restored.Build(projects, _ => "").Children);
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
    public void ManyProjectsRemainAccessibleAfterGrouping()
    {
        var projects = Enumerable.Range(1, 39).Select(i => P(i.ToString())).ToArray();
        var tree = new ProjectTree(AppSettings.InMemory());
        tree.Move("39", "Archive");
        var root = tree.Build(projects, _ => "");
        Assert.Equal(39, root.Count);
        Assert.True(root.Children.Last().Contains("39"));
        Assert.Equal(38, root.Children.First().Count);
    }
}
