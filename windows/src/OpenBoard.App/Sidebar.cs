using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using OpenBoard.Core;
using Windows.System;

namespace OpenBoard.App;

public sealed partial class SidebarView
{
    private readonly MainWindow shell;
    private readonly Grid host = new() { Background = Ui.Transparent };
    private readonly Grid root = new();
    private static readonly Windows.UI.ViewManagement.AccessibilitySettings Accessibility = new();
    private ThemeBackdrop? peekBackdrop;
    private bool floating;
    private readonly Grid pages = new();
    private readonly Grid draftArea = new();
    private readonly Grid projectArea = new();
    private readonly StackPanel treeRows = new() { Margin = new Thickness(8, 0, 8, 8) };
    private readonly ScrollViewer treeScroll;
    private readonly ProjectTree tree;
    private IReadOnlyList<Project>? treeSource;
    private ProjectTree.Folder? folders;
    private string? treeSignature;
    private string? lastSelection;
    private string? revealProject;
    private string? collapsedProject;
    private readonly StackPanel homeArea = new() { Margin = new Thickness(8, 4, 8, 4) };
    private readonly SolidColorBrush primaryInk = new();
    private readonly SolidColorBrush secondaryInk = new();
    private readonly SolidColorBrush tertiaryInk = new();
    private readonly SolidColorBrush subtleFill = new();
    private readonly SolidColorBrush selectedFill = new();
    private readonly SolidColorBrush selectedInk = new();
    private Flyout? openFlyout;
    private string? openFlyoutKey;
    private string? lastSidebarKey;

    public SidebarPager Pager { get; }
    public FrameworkElement Element => host;
    internal Brush PrimaryInk => primaryInk;
    internal Brush SecondaryInk => secondaryInk;
    private AppModel Model => shell.Model;

    public SidebarView(MainWindow shell)
    {
        this.shell = shell;
        Pager = new SidebarPager(shell, this);
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        tree = new ProjectTree(shell.Settings);
        treeScroll = Ui.Scroll(treeRows).Id("sidebar-tree");
        SetupProjectSearch();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.SizeChanged += (_, e) => draftArea.MaxHeight = e.NewSize.Height * 0.72;
        root.Children.Add(homeArea);
        Grid.SetRow(draftArea, 1);
        pages.Clip = new RectangleGeometry();
        pages.SizeChanged += (_, e) =>
        {
            ((RectangleGeometry)pages.Clip).Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height);
            Pager.Width = e.NewSize.Width;
        };
        pages.Background = Ui.Solid(Microsoft.UI.Colors.Transparent);
        root.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler((_, e) =>
        {
            if (!e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift)) Pager.OnWheel(e, root);
        }), true);
        root.Children.Add(draftArea);
        Grid.SetRow(projectArea, 2);
        root.Children.Add(projectArea);
        host.Children.Add(root);
        root.Id("sidebar");
    }

    public void ShowAdjacent(int step) => Pager.ShowAdjacent(step);

    internal const double PeekGap = 8;

    internal void SetFloating(bool show, double pageInset)
    {
        // The board starts inside the window frame on the left and ends above it.
        if (show && (!floating || root.Margin.Bottom != PeekGap + pageInset))
            root.Margin = new Thickness(pageInset + PeekGap, PeekGap, PeekGap, pageInset + PeekGap);
        if (floating == show) return;
        floating = show;
        if (show)
        {
            root.CornerRadius = new CornerRadius(14);
            root.BorderThickness = new Thickness(1);
            root.Shadow = Accessibility.HighContrast ? null : new ThemeShadow();
            root.Translation = new System.Numerics.Vector3(0, 0, 24);
            UpdatePeekTheme();
        }
        else
        {
            if (peekBackdrop is not null) peekBackdrop.Element.Opacity = 0;
            root.Margin = new Thickness(0);
            root.CornerRadius = new CornerRadius(0);
            root.BorderThickness = new Thickness(0);
            root.Background = null;
            root.Shadow = null;
            root.Translation = System.Numerics.Vector3.Zero;
        }
    }

    private void UpdatePeekTheme()
    {
        if (!floating) return;
        if (Accessibility.HighContrast)
        {
            var colors = new Windows.UI.ViewManagement.UISettings();
            root.Background = Ui.Solid(colors.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background));
            root.BorderBrush = Ui.Solid(colors.GetColorValue(Windows.UI.ViewManagement.UIColorType.Foreground));
            if (peekBackdrop is not null) root.Children.Remove(peekBackdrop.Element);
            peekBackdrop = null;
            return;
        }
        if (peekBackdrop is null)
        {
            peekBackdrop = new ThemeBackdrop(shell);
            Grid.SetRowSpan(peekBackdrop.Element, 3);
            root.Children.Insert(0, peekBackdrop.Element);
        }
        var dark = shell.Backdrop.SidebarIsDark();
        root.Background = Ui.HexBrush(dark ? "#202122" : "#F7F5F2");
        root.BorderBrush = Ui.CardStroke;
        peekBackdrop.Element.Opacity = 1;
        peekBackdrop.Blend = shell.Backdrop.Blend;
        peekBackdrop.Render();
    }

    public void ApplyTheme()
    {
        UpdatePeekTheme();
        var dark = shell.Backdrop.SidebarIsDark();
        root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        primaryInk.Color = Ui.Hex(dark ? "#F7F3EC" : "#242222");
        secondaryInk.Color = Ui.Hex(dark ? "#B8AFA3" : "#655C55");
        tertiaryInk.Color = Ui.Hex(dark ? "#8F877C" : "#8A7F74");
        subtleFill.Color = dark ? Ui.Argb(0x18, 0xF7, 0xF3, 0xEC) : Ui.Argb(0x14, 0x24, 0x22, 0x22);
        selectedFill.Color = Ui.Hex(dark ? "#3D3E3B" : "#242222");
        selectedInk.Color = Ui.Hex("#FAF8F5");
        shell.UpdateChromeTheme();
    }

    public void Render()
    {
        var dark = shell.Backdrop.SidebarIsDark();
        var saved = Ui.IsDark;
        ApplyTheme();
        if (openFlyoutKey is not null && openFlyoutKey == RequestedFlyoutKey()) return;
        RefreshOpenCounts();
        var sig = ComputeSignature(dark);
        if (sig is not null && sig == lastSidebarKey)
        {
            SyncFlyouts();
            return;
        }
        lastSidebarKey = sig;
        Ui.IsDark = dark;
        try
        {
            RenderHome();
            Pager.RenderPages(pages);
            RenderProjectTree(dark);
        }
        finally
        {
            Ui.IsDark = saved;
        }
        SyncFlyouts();
    }

    internal void RenderPagesOnly()
    {
        lastSidebarKey = null;
        var dark = shell.Backdrop.SidebarIsDark();
        var saved = Ui.IsDark;
        ApplyTheme();
        Ui.IsDark = dark;
        try
        {
            Pager.RenderPages(pages);
        }
        finally
        {
            Ui.IsDark = saved;
        }
    }

    private string? ComputeSignature(bool dark)
    {
        if (Model.ProjectDraft is not null || treeSource != Model.Projects) return null;
        var currentId = Pager.TargetId ?? Pager.CurrentId(Model);
        var folded = shell.Settings.String(SettingKey.FoldedSidebarSections);
        var showPlanning = shell.Settings.Bool(SettingKey.SidebarShowsPlanning);
        var parts = new System.Text.StringBuilder(256);
        parts.Append(dark).Append('|').Append(Ui.AccentColor).Append('|').Append(Model.Destination).Append('|').Append(Model.ProjectTab)
            .Append('|').Append(currentId).Append('|').Append(Pager.AnchorId).Append('|').Append(Pager.NeighborId).Append('|').Append(Pager.Direction)
            .Append('|').Append(Model.RenamingProjectId).Append('|').Append(shell.Settings.String(SettingKey.WorkLayout))
            .Append('|').Append(folded).Append('|').Append(showPlanning)
            .Append('|').Append(Model.ModuleFilter).Append('|');
        foreach (var lf in Model.LabelFilter.OrderBy(id => id, StringComparer.Ordinal)) parts.Append(lf).Append(',');
        parts.Append('|');
        foreach (var p in Model.Projects)
        {
            parts.Append(p.Id).Append(':').Append(p.Key).Append(':').Append(p.Name).Append(':').Append(p.Icon).Append(':').Append(p.Color).Append(';');
        }
        if (currentId is not null && currentId != AppModel.DraftId)
        {
            foreach (var item in Model.PinnedItems(currentId))
            {
                var selected = item.Task is { } pinnedTask && Model.SelectedTaskId == pinnedTask.Id;
                var title = item.Task?.Title ?? item.Module?.Name ?? "";
                var kind = item.Task?.Kind.ToString() ?? "";
                parts.Append("P").Append(item.Pin.Id).Append(':').Append(title).Append(':').Append(kind).Append(selected ? '*' : '.');
            }
            foreach (var m in Model.ModulesFor(currentId)) parts.Append("M").Append(m.Id).Append(':').Append(m.Name).Append(';');
            foreach (var l in Model.LabelsFor(currentId)) parts.Append("L").Append(l.Id).Append(':').Append(l.Name).Append(':').Append(l.Color).Append(';');
        }
        return parts.ToString();
    }

    private void RenderHome()
    {
        homeArea.Children.Clear();
        homeArea.Children.Add(NavItem("", "Home", Model.Destination.IsHome, () => Model.Destination = Destination.Home, "sidebar-home"));
    }

    private Button NavItem(string glyph, string title, bool selected, Action? click, string id, UIElement? trailing = null,
        FrameworkElement? icon = null, bool parent = false)
    {
        var pill = new Border
        {
            Width = 3,
            Background = Ui.Accent,
            Visibility = selected ? Visibility.Visible : Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        // The open project stays quieter than its selected page below it.
        var ink = selected && !parent ? selectedInk : primaryInk;
        var fill = parent ? subtleFill : selectedFill;
        var content = Ui.Columns("auto,*,auto",
            (UIElement?)icon ?? Ui.Icon(glyph, 16, ink).Margin(0, 0, 12, 0),
            Ui.Text(title, 14, selected ? FontWeights.SemiBold : FontWeights.Normal, ink),
            trailing);
        if (icon is not null) icon.Margin = new Thickness(0, 0, 12, 0);
        var grid = new Grid();
        grid.Children.Add(content);
        content.Margin = new Thickness(12, 0, 8, 0);
        content.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(pill);
        var row = new Button
        {
            Content = grid,
            Height = 36,
            CornerRadius = new CornerRadius(4),
            Background = selected ? fill : Ui.Transparent,
            Margin = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        if (selected)
        {
            row.Resources["ButtonBackgroundPointerOver"] = fill;
            row.Resources["ButtonBackgroundPressed"] = fill;
        }
        if (click is not null) row.Click += (_, _) => click();
        row.Id(id, title);
        return row;
    }

    public static void Hover(Border row, bool selected)
    {
        row.PointerEntered += (_, _) => row.Background = selected ? Ui.SubtleTertiary : Ui.SubtleSecondary;
        row.PointerExited += (_, _) => row.Background = selected ? Ui.SubtleSecondary : Ui.Transparent;
    }


    public FrameworkElement Page(string? id)
    {
        if (id == AppModel.DraftId) return NewProjectPage.Build(shell);
        var project = id is null ? null : Model.ProjectWithId(id);
        if (project is null)
        {
            return Ui.Unavailable("", "No Projects", "Create your first project to get started.",
                Ui.Button("New Project", Model.BeginNewProject, accent: true).Id("sidebar-new-project"));
        }
        var column = new StackPanel { Margin = new Thickness(18, 0, 0, 6) };
        var isCurrent = Model.Destination.ProjectId == project.Id;
        var work = isCurrent && Model.ProjectTab == ProjectTab.WorkItems;
        var list = shell.Settings.Choice(SettingKey.WorkLayout, WorkLayout.Kanban) == WorkLayout.List;
        var decisions = work && Model.ShowingDecisions;
        void Go(Action action)
        {
            Model.Destination = Destination.Project(project.Id);
            action();
        }
        void Tab(ProjectTab tab) => column.Children.Add(NavItem(tab.Glyph(), tab.Title(),
            isCurrent && Model.ProjectTab == tab, () => Go(() => Model.ProjectTab = tab),
            $"sidebar-tab-{AppSettings.RawValue(tab)}"));
        Tab(ProjectTab.Overview);
        column.Children.Add(NavItem(WorkLayout.Kanban.Glyph(), "Board", work && !list && !decisions,
            () => Go(() => Model.ShowTaskLayout(WorkLayout.Kanban)), "sidebar-tab-workItems"));
        column.Children.Add(NavItem(WorkLayout.List.Glyph(), "Tasks", work && list && !decisions,
            () => Go(() => Model.ShowTaskLayout(WorkLayout.List)), "sidebar-tab-tasks"));
        column.Children.Add(NavItem("\uE9D5", "Decisions", decisions, async () =>
        {
            Model.Destination = Destination.Project(project.Id);
            if (Model.DecisionLabel is null)
            {
                if (!await shell.Confirm("Track decisions?", "This project has no Decision label. Create it to track decisions in the task list?",
                    "Create label", destructive: false) || Model.Destination.ProjectId != project.Id) return;
                Model.CreateLabel("Decision", "orange", project);
            }
            if (Model.DecisionLabel is { } label) Model.ShowTaskLayout(WorkLayout.List, label);
        }, "sidebar-tab-decisions"));
        Tab(ProjectTab.Chat);
        Tab(ProjectTab.Modules);
        Tab(ProjectTab.Labels);
        var pinned = Model.PinnedItems(project.Id);
        if (pinned.Count > 0)
        {
            column.Children.Add(Section("pinned", "Pinned", pinned.Select(item => PinnedRow(project, item)).ToList()));
        }
        if (shell.Settings.Bool(SettingKey.SidebarShowsPlanning))
        {
            var modules = Model.ModulesFor(project.Id);
            if (modules.Count > 0)
            {
                column.Children.Add(Section("modules", "Modules", modules.Select(module =>
                {
                    var selected = isCurrent && Model.ProjectTab == ProjectTab.WorkItems && Model.ModuleFilter == module.Id;
                    var row = NavItem("", module.Name, selected, () =>
                    {
                        Model.Destination = Destination.Project(project.Id);
                        Model.ShowWorkItems(module: module);
                    }, $"sidebar-module-{module.Name}");
                    row.ContextFlyout = Parts.ModuleMenu(shell, module);
                    return row;
                }).ToList()));
            }
            var labels = Model.LabelsFor(project.Id);
            if (labels.Count > 0)
            {
                column.Children.Add(Section("labels", "Labels", labels.Select(label =>
                {
                    var selected = isCurrent && Model.ProjectTab == ProjectTab.WorkItems && Model.LabelFilter.Count == 1 && Model.LabelFilter.Contains(label.Id);
                    return NavItem("", label.Name, selected, () =>
                    {
                        Model.Destination = Destination.Project(project.Id);
                        Model.ShowWorkItems(label: label);
                    }, $"sidebar-label-{label.Name}", icon: new Grid { Width = 16, Children = { Ui.Dot(Ui.Themed(Ui.IsDark || selected, () => Ui.Token(label.Color)), 9).Center() } });
                }).ToList()));
            }
        }
        column.ContextFlyout = Parts.ProjectMenu(shell, project);
        return column;
    }

    private FrameworkElement RenameField(Project project)
    {
        var box = new TextBox { Text = project.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }.Id("sidebar-rename-project");
        var isComposing = Ui.TrackComposition(box);
        var done = false;
        void Commit()
        {
            if (done) return;
            done = true;
            var text = box.Text.Trim();
            if (text.Length > 0 && text != project.Name) Model.RenameProject(project, text);
            else Model.RenamingProjectId = null;
        }
        box.KeyDown += (_, e) =>
        {
            if (isComposing()) return;
            if (e.Key == VirtualKey.Enter) { Commit(); e.Handled = true; }
            if (e.Key == VirtualKey.Escape) { done = true; Model.RenamingProjectId = null; e.Handled = true; }
        };
        box.LostFocus += (_, _) => Commit();
        box.Loaded += (_, _) =>
        {
            box.Focus(FocusState.Programmatic);
            box.SelectAll();
        };
        return box;
    }

    public void RegisterDraftAnchors(FrameworkElement icon, FrameworkElement form)
    {
        iconAnchors[AppModel.DraftId] = icon;
        headerAnchors[AppModel.DraftId] = form;
    }

    private readonly Dictionary<string, FrameworkElement> iconAnchors = new();
    private readonly Dictionary<string, FrameworkElement> headerAnchors = new();

    private FrameworkElement PinnedRow(Project project, PinnedItem item)
    {
        FrameworkElement row;
        if (item.Task is { } task)
        {
            var selected = Model.SelectedTaskId == task.Id;
            row = NavItem("", task.Title, selected, () => Model.Open(task), $"sidebar-pin-{Model.Identifier(task)}",
                icon: Ui.Themed(Ui.IsDark || selected, () => Parts.KindIcon(task.Kind, 14).Width(16)));
            row.ContextFlyout = Ui.Menu(
                Ui.Item("Open", () => Model.Open(task), ""),
                Ui.Item("Unpin from Sidebar", () => Model.Unpin(PinKind.Task, task.Id), ""),
                Ui.Separator(),
                Ui.Item("Move Up", () => Model.MovePin(item.Pin.Id, Index(project, item) - 1), ""),
                Ui.Item("Move Down", () => Model.MovePin(item.Pin.Id, Index(project, item) + 1), ""));
        }
        else
        {
            var module = item.Module!;
            row = NavItem("", module.Name, false, () =>
            {
                Model.Destination = Destination.Project(project.Id);
                Model.ShowWorkItems(module: module);
            }, $"sidebar-pin-module-{module.Name}");
            row.ContextFlyout = Ui.Menu(
                Ui.Item("View on Board", () =>
                {
                    Model.Destination = Destination.Project(project.Id);
                    Model.ShowWorkItems(module: module);
                }, ""),
                Ui.Item("Unpin from Sidebar", () => Model.Unpin(PinKind.Module, module.Id), ""),
                Ui.Separator(),
                Ui.Item("Move Up", () => Model.MovePin(item.Pin.Id, Index(project, item) - 1), ""),
                Ui.Item("Move Down", () => Model.MovePin(item.Pin.Id, Index(project, item) + 1), ""));
        }
        row.CanDrag = true;
        row.AllowDrop = true;
        row.DragStarting += (_, e) =>
        {
            e.Data.SetText("pin:" + item.Pin.Id);
            e.Data.RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        };
        row.DragOver += (_, e) => e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
        row.Drop += async (_, e) =>
        {
            var text = await e.DataView.GetTextAsync();
            if (text.StartsWith("pin:", StringComparison.Ordinal)) Model.MovePin(text[4..], Index(project, item));
        };
        return row;
    }

    private int Index(Project project, PinnedItem item) =>
        Model.PinsFor(project.Id).ToList().FindIndex(pin => pin.Id == item.Pin.Id);

    private FrameworkElement Section(string key, string title, IEnumerable<FrameworkElement> rows)
    {
        var folded = shell.Settings.String(SettingKey.FoldedSidebarSections).Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var isFolded = folded.Contains(key);
        var chevron = Ui.Icon(isFolded ? "" : "", 10, tertiaryInk);
        var header = new Border
        {
            Child = Ui.Columns("*,auto", Ui.Caption(title, secondaryInk), chevron).Margin(12, 0, 12, 0),
            Height = 32,
            Background = Ui.Transparent,
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(0, 12, 0, 0),
        }.Id($"sidebar-section-{key}", title);
        header.PointerEntered += (_, _) => header.Background = subtleFill;
        header.PointerExited += (_, _) => header.Background = Ui.Transparent;
        header.Tapped += (_, _) =>
        {
            if (!folded.Remove(key)) folded.Add(key);
            shell.Settings.Set(SettingKey.FoldedSidebarSections, string.Join(",", folded));
        };
        var column = Ui.Column(0, header);
        if (!isFolded) foreach (var row in rows) column.Children.Add(row);
        return column;
    }


    public async Task EditCategory(string? previous = null)
    {
        var input = new TextBox { Header = "Category name", Text = previous ?? "", MaxLength = 100,
            PlaceholderText = "Games" }.Id("category-name");
        var dialog = new ContentDialog
        {
            Title = previous is null ? "New Category" : "Rename Category",
            Content = input, PrimaryButtonText = previous is null ? "Create" : "Save",
            CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
        };
        dialog.Opened += (_, _) => { input.Focus(FocusState.Programmatic); input.SelectAll(); };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            if (tree.SaveCategory(input.Text, previous) is not { } error) return;
            input.Header = error;
            e.Cancel = true;
        };
        if (await shell.ShowDialog(dialog) != ContentDialogResult.Primary) return;
        projectSearch.Text = "";
        FilterProjects();
        revealCategory = input.Text.Trim();
        RefreshFolders();
    }

    private string? revealCategory;
    private readonly Dictionary<Button, string> dropTargets = [];
    private readonly Dictionary<string, Button> folderHeaders = new(StringComparer.OrdinalIgnoreCase);

    private void SetAlphabeticalCategories(bool enabled)
    {
        tree.AlphabeticalCategories = enabled;
        RefreshFolders();
    }

    private MenuFlyout CategoryMenu(string name)
    {
        var names = tree.Categories.ToList();
        var index = names.IndexOf(name);
        void Move(int delta)
        {
            tree.ReorderCategory(name, index + delta);
            revealCategory = name;
            RefreshFolders();
        }
        return Ui.Menu(
            Ui.Item("Rename Category…", () => _ = EditCategory(name), "\uE8AC", "category-rename"),
            Ui.Item("Move Up", () => Move(-1), "\uE74A", "category-up", !tree.AlphabeticalCategories && index > 0),
            Ui.Item("Move Down", () => Move(1), "\uE74B", "category-down", !tree.AlphabeticalCategories && index < names.Count - 1),
            Ui.Separator(),
            Ui.Toggle("Sort categories A–Z", tree.AlphabeticalCategories, SetAlphabeticalCategories)
                .Id("category-sort-az"));
    }

    private Button? ProjectDropTarget(PointerRoutedEventArgs e)
    {
        var viewport = e.GetCurrentPoint(treeScroll).Position;
        if (viewport.Y < 0 || viewport.Y > treeScroll.ViewportHeight) return null;
        var point = e.GetCurrentPoint(treeRows).Position;
        var buttons = dropTargets.Keys.Where(b => IsVisible(b) && b.ActualHeight > 0).ToList();
        var hit = ProjectRowDrag.Target(buttons.Select(row => (row.TransformToVisual(treeRows).TransformPoint(default).Y, row.ActualHeight)).ToList(),
            treeRows.ActualWidth, point.X, point.Y);
        return hit < 0 ? null : buttons[hit];
    }

    private readonly List<Button> categoryBoundaries = [];
    private Button? draggingRow;
    private readonly record struct SidebarDrop(Button? Row, bool? After = null, Button? Highlight = null);

    private void EnableCategoryDrag(Button header, ProjectTree.Folder folder)
    {
        SidebarDrop Target(PointerRoutedEventArgs e)
        {
            var point = e.GetCurrentPoint(treeScroll).Position;
            if (point.X < 0 || point.X > treeScroll.ActualWidth || point.Y < 0 || point.Y > treeScroll.ViewportHeight)
                return default;
            // The final boundary is the fixed Uncategorized header.
            var centers = categoryBoundaries.Take(categoryBoundaries.Count - 1)
                .Select(row => row.TransformToVisual(treeScroll).TransformPoint(default).Y + row.ActualHeight / 2);
            var slot = ProjectRowDrag.CategorySlot(centers, point.Y);
            return new SidebarDrop(categoryBoundaries[slot], false);
        }

        void Move(SidebarDrop drop)
        {
            if (drop.Row is null) return;
            var source = categoryBoundaries.IndexOf(header);
            var slot = categoryBoundaries.IndexOf(drop.Row);
            if (source < 0 || slot < 0) return;
            var index = ProjectRowDrag.InsertionIndex(source, slot, false);
            if (index == source) return;
            tree.ReorderCategory(folder.Name, index);
            revealCategory = folder.Name;
            RefreshFolders();
        }

        EnableRowDrag(header, "category", () => Ui.Columns("auto,*,auto",
            Ui.Icon("\uE8B7", 15, Ui.TextPrimary).Margin(0, 0, 10, 0),
            Ui.Text(folder.Name, 13, FontWeights.SemiBold), Ui.Caption(folder.Count.ToString())),
            Target, Move);
    }

    private void EnableProjectDrag(Button button, Project project, string path)
    {
        var projectId = project.Id;
        dropTargets[button] = path;
        SidebarDrop Target(PointerRoutedEventArgs e)
        {
            var drop = ProjectDropTarget(e);
            if (drop is null || drop == button) return default;
            var destination = dropTargets[drop];
            if (!path.Equals(destination, StringComparison.OrdinalIgnoreCase))
                return new SidebarDrop(drop, Highlight: folderHeaders.GetValueOrDefault(destination));
            if (drop.Tag is not string other || tree.IsStarred(other) != tree.IsStarred(projectId)) return default;
            return new SidebarDrop(drop, ProjectRowDrag.InsertAfter(e.GetCurrentPoint(drop).Position.Y, drop.ActualHeight));
        }

        void Move(SidebarDrop result)
        {
            if (result.Row is not { } drop || !dropTargets.TryGetValue(drop, out var destination)) return;
            if (!destination.Equals(path, StringComparison.OrdinalIgnoreCase))
            {
                tree.Move(projectId, destination);
                if (tree.IsFolded(destination)) tree.Toggle(destination);
                if (Model.Destination.ProjectId == projectId) revealProject = projectId;
                RefreshFolders();
                return;
            }
            if (result.After is not bool after || drop.Tag is not string other) return;
            var projects = Model.Projects.ToList();
            var source = projects.FindIndex(p => p.Id == projectId);
            var target = projects.FindIndex(p => p.Id == other);
            if (source < 0 || target < 0) return;
            var index = ProjectRowDrag.InsertionIndex(source, target, after);
            if (index != source) Model.MoveProject(projectId, index);
        }

        EnableRowDrag(button, "project", () => Ui.Columns("auto,*,auto",
            Parts.ProjectIcon(project, 15).Margin(0, 0, 10, 0),
            Ui.Text(project.Name, 14, FontWeights.SemiBold),
            Ui.Text(project.Key, 11, FontWeights.Medium, Ui.TextSecondary).Margin(8, 0, 0, 0)),
            Target, Move);
    }

    private void EnableRowDrag(Button button, string kind, Func<UIElement> ghostContent,
        Func<PointerRoutedEventArgs, SidebarDrop> target, Action<SidebarDrop> move)
    {
        var rows = treeRows;
        // Keep the button in place for pointer capture and ordinary clicks.
        uint? pressed = null;
        Windows.Foundation.Point start = default;
        Border? ghost = null;
        Border? insertionLine = null;
        Button? highlighted = null;
        void ShowInsertionLine(Button? drop, bool? after)
        {
            if (drop is null || after is null)
            {
                if (insertionLine is not null) insertionLine.Visibility = Visibility.Collapsed;
                return;
            }
            if (insertionLine is null)
            {
                insertionLine = new Border
                {
                    Height = 2, Background = Ui.Accent, CornerRadius = new CornerRadius(1),
                    IsHitTestVisible = false,
                }.Id($"sidebar-{kind}-insertion");
                shell.Overlay.Children.Add(insertionLine);
            }
            var origin = drop.TransformToVisual(shell.Overlay).TransformPoint(default);
            insertionLine.Visibility = Visibility.Visible;
            insertionLine.Width = drop.ActualWidth;
            Canvas.SetLeft(insertionLine, origin.X);
            Canvas.SetTop(insertionLine, origin.Y + (after.Value ? drop.ActualHeight : -2));
        }
        void HighlightFolder(Button? header)
        {
            if (highlighted == header) return;
            if (highlighted is not null)
            {
                highlighted.Background = Ui.Transparent;
                highlighted.BorderBrush = Ui.Transparent;
            }
            highlighted = header;
            if (header is null) return;
            header.Background = Ui.Solid(Ui.AccentColor with { A = 0x38 });
            header.BorderBrush = Ui.Accent;
        }
        void Reset()
        {
            if (draggingRow == button) draggingRow = null;
            HighlightFolder(null);
            if (insertionLine is not null)
            {
                shell.Overlay.Children.Remove(insertionLine);
                insertionLine = null;
            }
            if (ghost is not null)
            {
                shell.Overlay.Children.Remove(ghost);
                ghost = null;
            }
            pressed = null;
        }
        button.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            var point = e.GetCurrentPoint(rows);
            if (!point.Properties.IsLeftButtonPressed) return;
            pressed = point.PointerId;
            start = e.GetCurrentPoint(button).Position;
        }), true);
        button.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) =>
        {
            if (pressed != e.Pointer.PointerId) return;
            var point = e.GetCurrentPoint(shell.Overlay);
            if (!point.Properties.IsLeftButtonPressed) { Reset(); return; }
            if (ghost is null)
            {
                var current = e.GetCurrentPoint(button).Position;
                if (!ProjectRowDrag.Starts(start.X, current.X) && !ProjectRowDrag.Starts(start.Y, current.Y)) return;
                ghost = new Border
                {
                    Width = button.ActualWidth, Height = button.ActualHeight,
                    Background = Ui.SolidLayer, BorderBrush = Ui.SurfaceStroke,
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 0, 8, 0), Opacity = 0.85, IsHitTestVisible = false,
                    Child = ghostContent(),
                }.Id($"sidebar-{kind}-ghost");
                draggingRow = button;
                shell.Overlay.Children.Add(ghost);
            }
            // Follow the original horizontal grab point, leaving the drop row visible.
            Canvas.SetLeft(ghost, point.Position.X - start.X);
            Canvas.SetTop(ghost, point.Position.Y + 12);
            var viewport = e.GetCurrentPoint(treeScroll).Position;
            var inside = viewport.Y >= 0 && viewport.Y <= treeScroll.ViewportHeight;
            if (inside && (viewport.Y < 20 || viewport.Y > treeScroll.ViewportHeight - 20))
                treeScroll.ChangeView(null, treeScroll.VerticalOffset + (viewport.Y < 20 ? -12 : 12), null, true);
            var drop = target(e);
            ShowInsertionLine(drop.Row, drop.After);
            HighlightFolder(drop.Highlight);
        }), true);
        button.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) =>
        {
            if (pressed != e.Pointer.PointerId) return;
            var drop = ghost is null ? default : target(e);
            Reset();
            if (drop.Row is not null) move(drop);
        }), true);
        button.PointerCanceled += (_, _) => Reset();
        button.Unloaded += (_, _) => Reset();
        // A release ends the capture too, so its own handler goes first.
        button.PointerCaptureLost += (_, _) => rows.DispatcherQueue.TryEnqueue(Reset);
    }

    private void RefreshFolders()
    {
        treeSource = null;
        lastSidebarKey = treeSignature = null;
        shell.Invalidate();
    }

    public bool IsStarred(Project project) => tree.IsStarred(project.Id);

    public void ToggleStar(Project project)
    {
        tree.ToggleStar(project.Id);
        if (Model.Destination.ProjectId == project.Id) revealProject = project.Id;
        RefreshFolders();
    }

    public async Task MoveToFolder(Project project)
    {
        var input = new TextBox
        {
            Header = "Category or subfolder", Text = tree.Choice(project.Id),
            PlaceholderText = "Work / Design", MaxLength = 302,
        }.Id("sidebar-folder-name");
        var dialog = new ContentDialog
        {
            Title = $"Organize {project.Name}",
            Content = Ui.Column(8, input, Ui.Text("Enter a new or existing folder. Use / for subfolders or leave blank to move the project to the top level. Your files stay where they are.",
                13, brush: Ui.TextSecondary, wrap: true)),
            PrimaryButtonText = "Save", CloseButtonText = "Cancel",
        };
        dialog.PrimaryButtonClick += (_, e) =>
        {
            var parts = ProjectTree.Normalize(input.Text).Split('/');
            if (parts.Length <= 3 && parts.All(p => p.Length <= 100)) return;
            input.Header = "Choose up to three levels of 100 characters each";
            e.Cancel = true;
        };
        if (await shell.ShowDialog(dialog) != ContentDialogResult.Primary) return;
        tree.Move(project.Id, input.Text);
        lastSelection = null;
        RefreshFolders();
    }

    private void RenderProjectTree(bool dark)
    {
        var draft = Model.ProjectDraft is not null;
        var selected = draft ? null : Model.Destination.ProjectId;
        if (FilteringProjects && (selected != lastSelection || Model.RenamingProjectId is not null))
        {
            projectSearch.Text = "";
            FilterProjects();
        }
        var signature = $"{selected}|{dark}|{Ui.AccentColor}|{draft}|{Model.RenamingProjectId}";
        if (treeSource != Model.Projects)
        {
            treeSource = Model.Projects;
            folders = tree.Build(treeSource, projectQuery);
            treeSignature = null;
        }
        if (treeSignature == signature) return;
        treeSignature = signature;
        var reveal = selected is not null && (selected != lastSelection || selected == revealProject) && !FilteringProjects;
        if (lastSelection is { } oldSelection)
        {
            // Anchors retain their visual tree. Only the selected row and draft have flyouts.
            iconAnchors.Remove(oldSelection);
            headerAnchors.Remove(oldSelection);
        }
        if (selected != lastSelection) collapsedProject = null;
        lastSelection = selected;
        if (pages.Parent is Panel previous) previous.Children.Remove(pages);
        if (draft || Model.Projects.Count == 0) draftArea.Children.Add(pages);
        pages.Visibility = selected is not null && selected == collapsedProject ? Visibility.Collapsed : Visibility.Visible;
        treeRows.Children.Clear();
        projectRows.Clear();
        dropTargets.Clear();
        folderHeaders.Clear();
        categoryBoundaries.Clear();
        projectImport.IsEnabled = !draft;
        projectHeading.Text = FilteringProjects ? $"Projects  {folders!.Count}/{Model.Projects.Count}" : $"Projects  {Model.Projects.Count}";
        if (FilteringProjects && folders!.Count == 0)
            treeRows.Children.Add(Ui.Caption("No matching projects", secondaryInk).Center().Margin(0, 16, 0, 0).Id("sidebar-no-projects"));
        foreach (var folder in folders!.Children) AddFolder(treeRows, folder, 0);
        if (folders.Children.Count > 0 && (!FilteringProjects || folders.Projects.Count + folders.Starred.Count > 0))
        {
            var ungrouped = new Button
            {
                Content = Ui.Text("Uncategorized", 12, FontWeights.SemiBold, secondaryInk),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                IsTabStop = false, Background = Ui.Transparent, BorderBrush = Ui.Transparent,
                Padding = new Thickness(10, 4, 0, 4),
            }.Id("sidebar-uncategorized").Tip("Drop a project here to remove its category");
            dropTargets[ungrouped] = "";
            folderHeaders[""] = ungrouped;
            categoryBoundaries.Add(ungrouped);
            treeRows.Children.Add(ungrouped);
        }
        AddProjects(treeRows, folders, 0);
        if (FilteringProjects) treeScroll.ChangeView(null, 0, null, true);
        HighlightProject();

        void AddFolder(StackPanel parent, ProjectTree.Folder folder, int depth)
        {
            var contains = selected is not null && folder.Contains(selected);
            if (reveal && contains && tree.IsFolded(folder.Path)) tree.Toggle(folder.Path);
            var closed = !FilteringProjects && tree.IsFolded(folder.Path);
            var body = new StackPanel { Visibility = closed ? Visibility.Collapsed : Visibility.Visible };
            var arrow = Ui.Icon(closed ? "\uE76C" : "\uE70D", 10, secondaryInk);
            var header = new Button
            {
                Content = Ui.Columns("auto,auto,*,auto", arrow.Margin(0, 0, 8, 0),
                    Ui.Icon("\uE8B7", 15, contains ? Ui.Accent : secondaryInk).Margin(0, 0, 8, 0),
                    Ui.Text(folder.Name, 13, FontWeights.SemiBold, primaryInk), Ui.Caption(folder.Count.ToString(), secondaryInk)),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Ui.Transparent, BorderThickness = new Thickness(0), Height = 34,
                Padding = new Thickness(10 + depth * 12, 0, 12, 0),
            }.Id($"sidebar-folder-{folder.Path}", folder.Name).Tip(folder.Path);
            void Describe() => Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(header, closed ? "Collapsed" : "Expanded");
            Describe();
            header.Click += (_, _) =>
            {
                if (draggingRow == header) return;
                if (!FilteringProjects) tree.Toggle(folder.Path);
                closed = !closed;
                arrow.Glyph = closed ? "\uE76C" : "\uE70D";
                body.Visibility = closed ? Visibility.Collapsed : Visibility.Visible;
                Describe();
            };
            header.BorderThickness = new Thickness(1);
            header.BorderBrush = Ui.Transparent;
            dropTargets[header] = folder.Path;
            folderHeaders[folder.Path] = header;
            if (depth == 0)
            {
                header.ContextFlyout = CategoryMenu(folder.Name);
                categoryBoundaries.Add(header);
                if (!FilteringProjects && !tree.AlphabeticalCategories && folders.Children.Count > 1)
                    EnableCategoryDrag(header, folder);
                var more = Ui.IconButton("\uE712", $"Manage {folder.Name}", () => { }, 13)
                    .Id($"category-menu-{folder.Name}");
                more.Width = 26;
                more.MinWidth = 0;
                more.Padding = new Thickness(0);
                more.Foreground = secondaryInk;
                more.Flyout = CategoryMenu(folder.Name);
                parent.Children.Add(Ui.Columns("*,auto", header, more));
                if (revealCategory == folder.Name)
                {
                    revealCategory = null;
                    header.Loaded += (_, _) => header.StartBringIntoView();
                }
            }
            else parent.Children.Add(header);
            parent.Children.Add(body);
            AddProjects(body, folder, depth + 1);
            foreach (var child in folder.Children) AddFolder(body, child, depth + 1);
        }

        void AddProjects(StackPanel body, ProjectTree.Folder folder, int depth)
        {
            if (folder.Starred.Count + folder.Projects.Count == 0) return;
            var rows = new StackPanel { Margin = new Thickness(depth * 12, 0, 0, 3) };
            body.Children.Add(rows);
            foreach (var project in folder.DisplayProjects)
            {
                var active = project.Id == selected;
                var arrow = Ui.Icon(active && pages.Visibility == Visibility.Visible ? "\uE70D" : "\uE76C", 10, secondaryInk);
                var icon = Parts.ProjectIcon(project, 15, foreground: primaryInk);
                var count = Ui.Text("", 12, FontWeights.SemiBold, secondaryInk).Id($"sidebar-count-{project.Key}");
                var key = Ui.Text(project.Key, 11, FontWeights.Medium, secondaryInk).Id($"sidebar-key-{project.Key}");
                var star = IsStarred(project)
                    ? Ui.Icon("\uE735", 12, Ui.Accent).Id($"sidebar-star-{project.Key}", "Starred")
                    : null;
                var button = NavItem("", project.Name, active, null,
                    $"sidebar-project-{project.Key}", Ui.Row(6, count, key).Margin(5, 0, 0, 0), Ui.Row(5, arrow, icon, star), parent: true);
                if (star is not null) Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"{project.Name}, starred");
                var more = Ui.IconButton("\uE712", $"Manage {project.Name}", () => { }, 13)
                    .Id(active ? "sidebar-project-menu" : $"sidebar-project-menu-{project.Key}");
                more.Width = 26;
                more.MinWidth = 0;
                more.Padding = new Thickness(0);
                more.Foreground = secondaryInk;
                more.Flyout = Parts.ProjectMenu(shell, project);
                var row = Ui.Columns("*,auto", Model.RenamingProjectId == project.Id ? RenameField(project) : button, more);
                button.Click += (_, _) =>
                {
                    if (draggingRow == button) return;
                    if (!active || FilteringProjects) { OpenProject(project.Id); return; }
                    var closing = pages.Visibility == Visibility.Visible;
                    collapsedProject = closing ? project.Id : null;
                    pages.Visibility = closing ? Visibility.Collapsed : Visibility.Visible;
                    arrow.Glyph = closing ? "\uE76C" : "\uE70D";
                    Describe();
                    if (!closing) Reveal();
                };
                void Describe() => Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(button,
                    active && pages.Visibility == Visibility.Visible ? "Expanded" : "Collapsed");
                Describe();
                button.Tag = project.Id;
                var item = new ProjectRow(project, button, count);
                projectRows.Add(item);
                UpdateCount(item);
                button.Height = 34;
                button.BorderThickness = new Thickness(1);
                button.BorderBrush = Ui.Transparent;
                button.ContextFlyout = Parts.ProjectMenu(shell, project);
                if (!FilteringProjects) EnableProjectDrag(button, project, folder.Path);
                if (active)
                {
                    headerAnchors[project.Id] = row;
                    iconAnchors[project.Id] = icon;
                }
                rows.Children.Add(row);
                if (active) rows.Children.Add(pages);
                if (active && reveal) row.Loaded += (_, _) => Reveal();

                void Reveal() => row.DispatcherQueue.TryEnqueue(() =>
                {
                    if (!row.IsLoaded || row.ActualHeight == 0 || Model.Destination.ProjectId != project.Id) return;
                    treeScroll.UpdateLayout();
                    var y = row.TransformToVisual(treeRows).TransformPoint(default).Y;
                    var top = treeScroll.VerticalOffset;
                    var height = treeScroll.ViewportHeight;
                    var span = row.ActualHeight + Math.Min(pages.ActualHeight, 5 * 38);
                    if (y < top || y + span > top + height)
                        treeScroll.ChangeView(null, Math.Max(0, y - Math.Max(0, (height - span) / 2)), null, true);
                    if (revealProject == project.Id) revealProject = null;
                });
            }
        }
    }

    private string? RequestedFlyoutKey()
    {
        if (Model.ThemeEditorProjectId is { } themeId) return "theme:" + themeId;
        if (Model.IconEditorProjectId is { } iconId) return "icon:" + iconId;
        return null;
    }

    private void SyncFlyouts()
    {
        var key = RequestedFlyoutKey();
        Func<(FrameworkElement Anchor, UIElement Content, FlyoutPlacementMode Placement)?>? build = null;
        if (Model.ThemeEditorProjectId is { } themeId)
        {
            build = () => headerAnchors.TryGetValue(themeId, out var anchor) && Model.ProjectWithId(themeId) is { } project
                ? (anchor, ThemeEditor.Build(shell, project), FlyoutPlacementMode.RightEdgeAlignedTop)
                : null;
        }
        else if (Model.IconEditorProjectId is { } iconId)
        {
            build = () => iconAnchors.TryGetValue(iconId, out var anchor) && Model.ProjectWithId(iconId) is { } project
                ? (anchor, IconPicker.Build(shell, project, icon => ApplyIcon(project.Id, icon)), FlyoutPlacementMode.RightEdgeAlignedTop)
                : null;
        }
        if (key == openFlyoutKey) return;
        if (openFlyout is not null)
        {
            var closing = openFlyout;
            var closingKey = openFlyoutKey;
            openFlyout = null;
            openFlyoutKey = null;
            closing.Hide();
            if (closingKey?.StartsWith("theme:", StringComparison.Ordinal) == true)
                Model.SaveTheme(closingKey["theme:".Length..]);
        }
        if (key is null || build is null) return;
        var parts = build();
        if (parts is null) return;
        var (anchorElement, content, placement) = parts.Value;
        if (!anchorElement.IsLoaded)
        {
            anchorElement.Loaded += Retry;
            void Retry(object sender, RoutedEventArgs e)
            {
                anchorElement.Loaded -= Retry;
                SyncFlyouts();
            }
            return;
        }
        var flyout = new Flyout
        {
            Content = content, Placement = placement, ShowMode = FlyoutShowMode.Standard,
            ShouldConstrainToRootBounds = false,
        };
        flyout.FlyoutPresenterStyle = FlyoutStyle();
        var flyoutKey = key;
        flyout.Closed += (_, _) =>
        {
            if (openFlyoutKey != flyoutKey) return;
            openFlyout = null;
            openFlyoutKey = null;
            Closed(flyoutKey);
        };
        openFlyout = flyout;
        openFlyoutKey = key;
        flyout.ShowAt(anchorElement);
    }

    private static Style FlyoutStyle()
    {
        var style = new Style(typeof(FlyoutPresenter));
        style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 640.0));
        style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 720.0));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(8)));
        return style;
    }

    private void Closed(string key)
    {
        if (key.StartsWith("theme:", StringComparison.Ordinal))
        {
            var id = key["theme:".Length..];
            if (Model.ThemeEditorProjectId == id)
            {
                Model.SaveTheme(id);
                Model.ThemeEditorProjectId = null;
            }
        }
        else if (key.StartsWith("icon:", StringComparison.Ordinal))
        {
            if (Model.IconEditorProjectId == key["icon:".Length..]) Model.IconEditorProjectId = null;
        }
    }

    private void ApplyIcon(string projectId, string icon)
    {
        if (projectId == AppModel.DraftId)
        {
            Model.EditDraft(draft => draft with { Icon = icon });
            return;
        }
        if (Model.ProjectWithId(projectId) is { } project) Model.UpdateProject(project with { Icon = icon });
    }
}

public sealed class SidebarPager : IPager
{
    private readonly MainWindow shell;
    private readonly SidebarView sidebar;
    private readonly TranslateTransform currentShift = new();
    private readonly TranslateTransform neighborShift = new();
    private string? anchorId;
    private string? neighborId;
    private double side = 1;
    private double offset;
    private string? pendingTarget;
    private bool landed;
    private readonly SpringAnimation slide = new();
    private bool committingSlide;
    private long lastShiftWheel;
    private int shiftDelta;
    private bool shiftCommitted;
    private double velocity;
    private long lastWheel;
    private DispatcherTimer? release;

    public double Width { get; set; } = 250;
    public int Direction => Math.Sign(side);
    public string? TargetId => pendingTarget;
    internal string? AnchorId => anchorId;
    internal string? NeighborId => neighborId;

    public SidebarPager(MainWindow shell, SidebarView sidebar)
    {
        this.shell = shell;
        this.sidebar = sidebar;
    }

    public string? CurrentId(AppModel model) => anchorId ?? (model.ProjectDraft is not null ? AppModel.DraftId : model.SpaceId);

    public void Hold(string? id) => anchorId = id;

    private static List<string> Ids(AppModel model, bool includeNewProject = false)
    {
        var ids = model.Projects.Select(project => project.Id).ToList();
        if (includeNewProject || model.ProjectDraft is not null) ids.Add(AppModel.DraftId);
        return ids;
    }

    public void Show(string id, AppModel model)
    {
        release?.Stop();
        FinishPending(model);
        var current = CurrentId(model);
        if (current is null || current == id)
        {
            model.LandPager(id);
            shell.Invalidate();
            return;
        }
        var ids = model.Projects.Select(project => project.Id).Append(AppModel.DraftId).ToList();
        var forward = ids.IndexOf(id) > ids.IndexOf(current);
        anchorId = current;
        neighborId = id;
        side = forward ? 1 : -1;
        offset = 0;
        pendingTarget = id;
        landed = true;
        model.LandPager(id);
        Animate(-side * Width, SpringParameters.Snappy);
        shell.Invalidate();
    }

    public void ShowAdjacent(int step)
    {
        var model = shell.Model;
        var ids = Ids(model);
        var current = pendingTarget ?? CurrentId(model);
        var index = current is null ? -1 : ids.IndexOf(current);
        if (index < 0 || index + step < 0 || index + step >= ids.Count) return;
        Show(ids[index + step], model);
    }

    public void FinishPending(AppModel model)
    {
        if (!slide.IsRunning && pendingTarget is null && anchorId is null) return;
        var target = pendingTarget;
        slide.Stop();
        if (target is not null && !landed) model.LandPager(target);
        Reset();
    }

    private void Reset()
    {
        anchorId = null;
        neighborId = null;
        pendingTarget = null;
        offset = 0;
        committingSlide = false;
        currentShift.X = 0;
        neighborShift.X = 0;
        shell.Backdrop.Blend = (null, 0);
    }

    public void RenderPages(Grid pages)
    {
        var model = shell.Model;
        var current = sidebar.Page(CurrentId(model));
        if (neighborId is null && pages.Children.Count == 1 && ReferenceEquals(pages.Children[0], current))
        {
            Apply();
            return;
        }
        pages.Children.Clear();
        current.RenderTransform = currentShift;
        pages.Children.Add(current);
        if (neighborId is not null)
        {
            var neighbor = sidebar.Page(neighborId);
            neighbor.RenderTransform = neighborShift;
            pages.Children.Add(neighbor);
        }
        Apply();
    }

    private void Apply()
    {
        currentShift.X = offset;
        neighborShift.X = offset + side * Width;
        var progress = Width > 0 ? Math.Min(1, Math.Abs(offset) / Width) : 0;
        var neighbor = neighborId is null ? null : shell.Model.ProjectWithId(neighborId);
        shell.Backdrop.Blend = (neighbor, neighborId is null ? 0 : progress);
        shell.Backdrop.Render();
        sidebar.ApplyTheme();
    }


    private void Animate(double target, SpringParameters spring, double? initialVelocity = null)
    {
        committingSlide = target != 0;
        slide.Snap(offset);
        slide.AnimateTo(target, spring, value =>
        {
            offset = value;
            Apply();
            if (!landed && pendingTarget is { } next && Width > 0 && Math.Abs(offset) >= Width * 0.85)
            {
                landed = true;
                shell.Model.LandPager(next);
            }
        }, () =>
        {
            var wasLanded = landed;
            Reset();
            if (wasLanded) sidebar.RenderPagesOnly();
            else shell.Invalidate();
        }, initialVelocity);
    }


    public void OnWheel(PointerRoutedEventArgs e, UIElement over)
    {
        var point = e.GetCurrentPoint(over);
        var shifted = e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift) ||
            InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down) ||
            InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.LeftShift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down) ||
            InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.RightShift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var horizontal = point.Properties.IsHorizontalMouseWheel;
        if ((!shifted && !horizontal) || !shell.Settings.Bool(SettingKey.SwipeBetweenProjects)) return;
        var delta = horizontal ? point.Properties.MouseWheelDelta : -point.Properties.MouseWheelDelta;
        if (delta == 0) return;
        e.Handled = true;
        var now = Environment.TickCount64;
        if (shifted || !Motion.Enabled)
        {
            if (now - lastShiftWheel >= 140) EndShiftScroll();
            lastShiftWheel = now;
            if (shiftCommitted) return;
            shiftDelta += delta;
            if (Math.Abs(shiftDelta) < 24) return;
            CommitShiftScroll(Math.Sign(shiftDelta));
            return;
        }

        var model = shell.Model;
        if (slide.IsRunning && committingSlide) return;
        var nextOffset = offset - delta * 0.65;
        var step = nextOffset <= 0 ? 1 : -1;
        if (anchorId is null || side != step)
        {
            var ids = Ids(model, includeNewProject: true);
            var current = CurrentId(model);
            var index = current is null ? -1 : ids.IndexOf(current);
            if (index < 0) return;
            var next = index + step;
            anchorId = current;
            side = step;
            neighborId = next >= 0 && next < ids.Count ? ids[next] : null;
            shell.Invalidate();
        }
        slide.Stop();
        var elapsed = Math.Clamp(now - lastWheel, 12, 120);
        lastWheel = now;
        var move = -delta * 0.65;
        velocity = move / elapsed;
        var limit = neighborId is null ? Width * 0.12 : Width;
        offset = Math.Clamp(offset + (neighborId is null ? move * 0.4 : move), -limit, limit);
        if (neighborId is not null && Math.Sign(offset) == Math.Sign(side)) offset = 0;
        Apply();
        release ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(115) };
        release.Stop();
        release.Tick -= OnRelease;
        release.Tick += OnRelease;
        release.Start();
    }

    internal void EndShiftScroll()
    {
        shiftDelta = 0;
        shiftCommitted = false;
    }

    internal void CommitShiftScroll(int direction)
    {
        if (shiftCommitted) return;
        shiftCommitted = true;
        ShowAdjacent(direction);
    }

    private void OnRelease(object? sender, object e)
    {
        release?.Stop();
        var fraction = Width > 0 ? Math.Abs(offset) / Width : 0;
        var flick = Math.Abs(velocity) > 4 && Math.Sign(-velocity) == Math.Sign(side);
        var releaseVelocity = Math.Clamp(velocity * 1000, -3000, 3000);
        if (neighborId is not null && (fraction > 0.3 || flick))
        {
            pendingTarget = neighborId;
            landed = false;
            Animate(-side * Width, SpringParameters.Snappy, releaseVelocity);
        }
        else
        {
            pendingTarget = null;
            Animate(0, SpringParameters.Snappy, releaseVelocity);
        }
    }
}
