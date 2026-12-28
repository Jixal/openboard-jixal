using System.Text.Json;

namespace OpenBoard.Core;

/// Local sidebar organization, independent of the repository link and board data.
public sealed class ProjectTree(AppSettings settings)
{
    private const string Folders = "sidebarProjectFolders";
    private const string Folded = "sidebarCollapsedFolders";
    private readonly Dictionary<string, string> choices = Read<Dictionary<string, string>>(settings.String(Folders));
    private readonly HashSet<string> folded = new(Read<string[]>(settings.String(Folded), []), StringComparer.OrdinalIgnoreCase);

    private static T Read<T>(string data) where T : class, new() => Read(data, new T());
    private static T Read<T>(string data, T fallback) where T : class
    {
        if (data.Length == 0) return fallback;
        try { return JsonSerializer.Deserialize<T>(data) ?? fallback; }
        catch (JsonException) { return fallback; }
    }

    public sealed class Folder(string name, string path)
    {
        public string Name { get; } = name;
        public string Path { get; } = path;
        public List<Project> Projects { get; } = [];
        public List<Folder> Children { get; } = [];
        public int Count => Projects.Count + Children.Sum(child => child.Count);
        public bool Contains(string id) => Projects.Any(p => p.Id == id) || Children.Any(child => child.Contains(id));

        internal Folder Child(string name)
        {
            var child = Children.Find(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (child is not null) return child;
            child = new Folder(name, Path.Length == 0 ? name : Path + "/" + name);
            Children.Add(child);
            return child;
        }
    }

    public static string Normalize(string path) => string.Join("/", path.Replace('\\', '/')
        .Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    public string Choice(string id) => choices.GetValueOrDefault(id) ?? "";
    public bool IsFolded(string path) => folded.Contains(path);

    public void Toggle(string path)
    {
        if (!folded.Remove(path)) folded.Add(path);
        settings.Set(Folded, JsonSerializer.Serialize(folded));
    }

    public void Move(string id, string path)
    {
        path = Normalize(path);
        if (path.Length == 0) choices.Remove(id);
        else choices[id] = path;
        settings.Set(Folders, JsonSerializer.Serialize(choices));
    }

    public Folder Build(IReadOnlyList<Project> projects, string query = "")
    {
        var root = new Folder("", "");
        var words = PaletteCommand.Words(query);
        foreach (var project in projects)
        {
            var group = Choice(project.Id);
            if (words.Length > 0)
            {
                var text = $"{project.Name} {project.Key} {group}";
                if (!words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase))) continue;
            }
            var folder = root;
            foreach (var segment in group.Split('/', StringSplitOptions.RemoveEmptyEntries))
                folder = folder.Child(segment);
            folder.Projects.Add(project);
        }
        return root;
    }
}
