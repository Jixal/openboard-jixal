using OpenBoard.Core;
using Xunit;

namespace OpenBoard.Core.Tests;

public class ProjectFolderTests
{
    [Fact]
    public void ImportCreatesOneTopLevelProjectAndRejectsDuplicateLinks()
    {
        using var temp = new TempStore();
        var path = Directory.CreateDirectory(Path.Combine(temp.Folder, "ChatGPT", "Rock & Roll", "rock-n-roll")).FullName;
        var folder = new ProjectFolder(path, true, true);
        var exe = Environment.ProcessPath!;
        var project = temp.Store.ImportProjectFolder("Rock & Roll", "ROCK", folder, exe);
        Assert.True(temp.Store.Folder(project.Id).Codex);
        Assert.True(temp.Store.Folder(project.Id).Claude);
        Assert.Contains("project ROCK", File.ReadAllText(Path.Combine(path, "CLAUDE.md")));
        Assert.Throws<CoreException>(() => temp.Store.ImportProjectFolder("Another", "NEW", folder, exe));
        Assert.Throws<CoreException>(() => temp.Store.ImportProjectFolder("rock & roll", "COPY",
            new ProjectFolder(temp.Folder, false, false), exe));
        var tree = new ProjectTree(AppSettings.InMemory());
        var root = tree.Build(temp.Store.Projects(false));
        Assert.Empty(root.Children);
        Assert.Equal("ROCK", Assert.Single(root.Projects).Key);
        temp.Store.SetFolder(project.Id, "", false, false, "");
        Assert.Equal(project.Id, Assert.Single(tree.Build(temp.Store.Projects(false)).Projects).Id);
    }

    [Fact]
    public void ImportConflictLeavesNoProjectOrPartialSetup()
    {
        using var temp = new TempStore();
        var path = Directory.CreateDirectory(Path.Combine(temp.Folder, "New")).FullName;
        var file = Path.Combine(path, ".mcp.json");
        File.WriteAllText(file, "invalid json");
        Assert.Throws<CoreException>(() => temp.Store.ImportProjectFolder("Demo", "DEMO",
            new ProjectFolder(path, true, true), Environment.ProcessPath!));
        Assert.Empty(temp.Store.Projects(true));
        Assert.Equal("invalid json", File.ReadAllText(file));
        Assert.False(File.Exists(Path.Combine(path, "AGENTS.md")));
    }

    [Fact]
    public void LinkingAndUnlinkingOnlyChangesSelectedClients()
    {
        using var temp = new TempStore();
        var project = temp.Store.CreateProject("Demo project");
        var root = Directory.CreateDirectory(Path.Combine(temp.Folder, "My project")).FullName;
        var instructions = Path.Combine(root, "AGENTS.md");
        File.WriteAllText(instructions, "# Existing project");
        temp.Store.SetFolder(project.Id, root, true, false, Environment.ProcessPath!);
        var linked = temp.Store.Folder(project.Id);
        Assert.True(linked.Codex);
        Assert.False(linked.Claude);
        Assert.Equal(root, linked.Path, ignoreCase: OperatingSystem.IsWindows());
        Assert.Contains(project.Key, File.ReadAllText(instructions));
        Assert.True(File.Exists(Path.Combine(root, ".codex", "hooks.json")));
        Assert.False(File.Exists(Path.Combine(root, ".mcp.json")));
        temp.Store.SetFolder(project.Id, "", false, false, "");
        Assert.Equal(new ProjectFolder("", false, false), temp.Store.Folder(project.Id));
        Assert.Equal("# Existing project", File.ReadAllText(instructions));
    }
}
