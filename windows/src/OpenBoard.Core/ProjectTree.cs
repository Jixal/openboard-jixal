using System.Text.Json;

namespace OpenBoard.Core;

/// Local sidebar organization, independent of the repository link and board data.
public sealed class ProjectTree(AppSettings settings)
{
    private const string Folders = "sidebarProjectFolders";
    private const string Folded = "sidebarCollapsedFolders";
    private const string Stars = "sidebarStarredProjects";
    private const string Alphabetical = "sidebarCategoriesAlphabetical";
    public bool AlphabeticalCategories
    {
        get => settings.Bool(Alphabetical);
        set => settings.Set(Alphabetical, value);
    }

    private const string Order = "sidebarCategories";
    private readonly List<string> categories = Read<List<string>>(settings.String(Order));
    private readonly HashSet<string> starred = Read<HashSet<string>>(settings.String(Stars));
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
        public List<Project> Starred { get; } = [];
        public IEnumerable<Project> DisplayProjects => Starred.Concat(Projects);
        public List<Folder> Children { get; } = [];
        public int Count => Starred.Count + Projects.Count + Children.Sum(child => child.Count);
        public bool Contains(string id) => Starred.Any(p => p.Id == id) || Projects.Any(p => p.Id == id)
            || Children.Any(child => child.Contains(id));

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
    // Older installations only stored project paths. Keep their first-level names.
    public IReadOnlyList<string> Categories => categories.Concat(choices.Values.Select(p => p.Split('/')[0]))
        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private void SaveOrder(IEnumerable<string> names)
    {
        categories.Clear();
        categories.AddRange(names);
        settings.Set(Order, JsonSerializer.Serialize(categories));
    }

    public string? SaveCategory(string name, string? previous = null)
    {
        name = name.Trim();
        if (name.Length is 0 or > 100 || name.Contains('/') || name.Contains('\\'))
            return "Enter a name without slashes (1–100 characters).";
        var names = Categories.ToList();
        if (names.Any(n => n != previous && n.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return "That category already exists.";
        if (previous is null) names.Add(name);
        else
        {
            var index = names.IndexOf(previous);
            if (index < 0) return "Category no longer exists.";
            names[index] = name;
            string Rename(string path) => path.Equals(previous, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(previous + "/", StringComparison.OrdinalIgnoreCase)
                ? name + path[previous.Length..] : path;
            foreach (var id in choices.Keys.ToArray()) choices[id] = Rename(choices[id]);
            var paths = folded.Select(Rename).ToArray();
            folded.Clear();
            folded.UnionWith(paths);
            settings.Set(Folders, JsonSerializer.Serialize(choices));
            settings.Set(Folded, JsonSerializer.Serialize(folded));
        }
        SaveOrder(names);
        return null;
    }

    public void ReorderCategory(string name, int index)
    {
        var names = Categories.ToList();
        if (index < 0 || index >= names.Count || !names.Remove(name)) return;
        names.Insert(index, name);
        SaveOrder(names);
    }

    public bool IsFolded(string path) => folded.Contains(path);
    public bool IsStarred(string id) => starred.Contains(id);

    public void ToggleStar(string id)
    {
        if (!starred.Remove(id)) starred.Add(id);
        settings.Set(Stars, JsonSerializer.Serialize(starred));
    }

    public void Toggle(string path)
    {
        if (!folded.Remove(path)) folded.Add(path);
        settings.Set(Folded, JsonSerializer.Serialize(folded));
    }

    public void Move(string id, string path)
    {
        path = Normalize(path);
        var names = Categories.ToList();
        if (path.Length == 0) choices.Remove(id);
        else choices[id] = path;
        var category = path.Split('/')[0];
        if (category.Length > 0 && !names.Contains(category, StringComparer.OrdinalIgnoreCase)) names.Add(category);
        SaveOrder(names);
        settings.Set(Folders, JsonSerializer.Serialize(choices));
    }

    public Folder Build(IReadOnlyList<Project> projects, string query = "")
    {
        var root = new Folder("", "");
        var words = PaletteCommand.Words(query);
        // Only sort the view. Moves and renames always use the saved manual order.
        IEnumerable<string> order = Categories;
        if (AlphabeticalCategories) order = order.Order(StringComparer.CurrentCultureIgnoreCase);
        foreach (var name in order) root.Child(name);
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
            {
                folder = folder.Child(segment);
                if (IsStarred(project.Id)) break;
            }
            if (IsStarred(project.Id)) folder.Starred.Add(project);
            else folder.Projects.Add(project);
        }
        if (words.Length > 0) root.Children.RemoveAll(f => f.Count == 0);
        return root;
    }
}
