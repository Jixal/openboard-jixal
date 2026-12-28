using OpenBoard.Core;
using Xunit;

namespace OpenBoard.Core.Tests;

public class ProjectFolderTests
{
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
