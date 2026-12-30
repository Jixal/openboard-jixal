using System.Globalization;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using OpenBoard.Core;
using Windows.UI;

namespace OpenBoard.App;

public static class Ui
{
    public static bool IsDark { get; set; }
    private static readonly Windows.UI.ViewManagement.AccessibilitySettings Accessibility = new();
    public static bool HighContrast => Accessibility.HighContrast;
    /// Behind the sidebar and around the page.
    public static Brush WindowBackground => HighContrast
        ? Solid(new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Background))
        : SolidBase;
    public static string? OverlayTint { get; set; }
    public static bool UsesTintedOverlays => OverlayTint is not null && !Accessibility.HighContrast;

    private static readonly SolidColorBrush textPrimaryDark = new(Argb(0xFF, 0xF7, 0xF3, 0xEC));
    private static readonly SolidColorBrush textPrimaryLight = new(Argb(0xFF, 0x24, 0x22, 0x22));
    private static readonly SolidColorBrush textSecondaryDark = new(Argb(0xFF, 0xC0, 0xB8, 0xAC));
    private static readonly SolidColorBrush textSecondaryLight = new(Argb(0xFF, 0x65, 0x5C, 0x55));
    private static readonly SolidColorBrush textTertiaryDark = new(Argb(0xFF, 0xA8, 0x9F, 0x93));
    private static readonly SolidColorBrush textTertiaryLight = new(Argb(0xFF, 0x74, 0x6A, 0x62));
    private static readonly SolidColorBrush cardBgDark = new(Argb(0xFF, 0x24, 0x24, 0x24));
    private static readonly SolidColorBrush cardBgLight = new(Argb(0xFF, 0xFD, 0xFC, 0xFB));
    private static readonly SolidColorBrush cardBgSecDark = new(Argb(0xFF, 0x2B, 0x2C, 0x2B));
    private static readonly SolidColorBrush cardBgSecLight = new(Argb(0xFF, 0xFB, 0xFA, 0xF8));
    private static readonly SolidColorBrush cardStrokeDark = new(Argb(0xFF, 0x4B, 0x4B, 0x49));
    private static readonly SolidColorBrush cardStrokeLight = new(Argb(0xFF, 0xE2, 0xDD, 0xD6));
    private static readonly SolidColorBrush surfaceStrokeDark = new(Argb(0xFF, 0x7A, 0x77, 0x70));
    private static readonly SolidColorBrush surfaceStrokeLight = new(Argb(0xFF, 0xB5, 0xAB, 0xA0));
    private static readonly SolidColorBrush laneDark = new(Argb(0xFF, 0x38, 0x39, 0x36));
    private static readonly SolidColorBrush laneLight = new(Argb(0xFF, 0xF0, 0xED, 0xE8));
    private static readonly SolidColorBrush clearCardDark = new(Argb(0x8C, 0x24, 0x22, 0x22));
    private static readonly SolidColorBrush clearCardLight = new(Argb(0x99, 0xFD, 0xFC, 0xFB));
    private static readonly SolidColorBrush dividerDark = new(Argb(0xFF, 0x4B, 0x4B, 0x49));
    private static readonly SolidColorBrush dividerLight = new(Argb(0xFF, 0xE2, 0xDD, 0xD6));
    private static readonly SolidColorBrush subtleSecDark = new(Argb(0x14, 0xF7, 0xF3, 0xEC));
    private static readonly SolidColorBrush subtleSecLight = new(Argb(0x10, 0x24, 0x22, 0x22));
    private static readonly SolidColorBrush subtleTerDark = new(Argb(0x0E, 0xF7, 0xF3, 0xEC));
    private static readonly SolidColorBrush subtleTerLight = new(Argb(0x0A, 0x24, 0x22, 0x22));
    private static readonly SolidColorBrush controlStrongDark = new(Argb(0xFF, 0xC0, 0xB8, 0xAC));
    private static readonly SolidColorBrush controlStrongLight = new(Argb(0xFF, 0x65, 0x5C, 0x55));
    private static readonly SolidColorBrush layerDark = new(Argb(0xFF, 0x2B, 0x2C, 0x2B));
    private static readonly SolidColorBrush layerLight = new(Argb(0xFF, 0xFB, 0xFA, 0xF8));
    private static readonly SolidColorBrush solidBaseDark = new(Argb(0xFF, 0x20, 0x21, 0x22));
    private static readonly SolidColorBrush solidBaseLight = new(Argb(0xFF, 0xF7, 0xF5, 0xF2));
    private static readonly SolidColorBrush solidLayerDark = new(Argb(0xFF, 0x24, 0x24, 0x24));
    private static readonly SolidColorBrush solidLayerLight = new(Argb(0xFF, 0xFD, 0xFC, 0xFB));
    private static readonly SolidColorBrush smokeBrush = new(Argb(0x4D, 0, 0, 0));
    private static readonly SolidColorBrush transparentBrush = new(Colors.Transparent);
    private static readonly SolidColorBrush criticalDark = new(Argb(0xFF, 0xFF, 0x9A, 0x6E));
    private static readonly SolidColorBrush criticalLight = new(Argb(0xFF, 0xB2, 0x3F, 0x14));
    private static readonly SolidColorBrush successDark = new(Argb(0xFF, 0x81, 0xBF, 0xAF));
    private static readonly SolidColorBrush successLight = new(Argb(0xFF, 0x1D, 0x6C, 0x63));
    private static readonly SolidColorBrush cautionDark = new(Argb(0xFF, 0xFF, 0xBF, 0x66));
    private static readonly SolidColorBrush cautionLight = new(Argb(0xFF, 0x96, 0x52, 0x00));
    private static Color accentColor = Hex(Brand.Amber);
    private static SolidColorBrush accentBrush = new(accentColor);
    private static SolidColorBrush accentTextDark = new(accentColor);
    private static SolidColorBrush accentTextLight = new(Hex(Brand.DeepTeal));
    private static Color onAccentColor = Hex(Brand.Charcoal);
    private static SolidColorBrush onAccentBrush = new(onAccentColor);

    public static Color TextPrimaryColor => (IsDark ? textPrimaryDark : textPrimaryLight).Color;
    public static Brush TextPrimary => IsDark ? textPrimaryDark : textPrimaryLight;
    public static Brush TextSecondary => IsDark ? textSecondaryDark : textSecondaryLight;
    public static Brush TextTertiary => IsDark ? textTertiaryDark : textTertiaryLight;
    public static Brush CardBackground => IsDark ? cardBgDark : cardBgLight;
    public static Brush CardBackgroundSecondary => IsDark ? cardBgSecDark : cardBgSecLight;
    public static Brush CardStroke => IsDark ? cardStrokeDark : cardStrokeLight;
    public static Brush SurfaceStroke => IsDark ? surfaceStrokeDark : surfaceStrokeLight;
    /// The body of a lane, between the page and its cards.
    public static Brush Lane => IsDark ? laneDark : laneLight;
    /// The "Acrylic" card style: the lane shows through.
    public static Brush ClearCard => IsDark ? clearCardDark : clearCardLight;
    public static Brush Divider => IsDark ? dividerDark : dividerLight;
    public static Brush SubtleSecondary => IsDark ? subtleSecDark : subtleSecLight;
    public static Brush SubtleTertiary => IsDark ? subtleTerDark : subtleTerLight;
    public static Brush ControlStrong => IsDark ? controlStrongDark : controlStrongLight;
    public static Brush Layer => IsDark ? layerDark : layerLight;
    public static Brush SolidBase => IsDark ? solidBaseDark : solidBaseLight;
    public static Brush SolidLayer => IsDark ? solidLayerDark : solidLayerLight;
    public static Brush Smoke => smokeBrush;
    public static Brush Transparent => transparentBrush;
    public static Color AccentColor
    {
        get => accentColor;
        set
        {
            if (accentColor == value) return;
            accentColor = value;
            accentBrush = new(value);
            // Amber is too light to read or to mark an edge on cream, so light mode writes in teal instead.
            accentTextDark = new(IsBrandAccent ? value : Lighten(value, 0.45));
            accentTextLight = new(IsBrandAccent ? Hex(Brand.DeepTeal) : ReadableOnLight(value));
            onAccentColor = IsBrandAccent ? Hex(Brand.Charcoal) : ContrastInk(value);
            onAccentBrush = new(onAccentColor);
        }
    }
    public static bool IsBrandAccent => accentColor == Hex(Brand.Amber);
    public static Brush Accent => accentBrush;
    /// Accent for a thin mark that has to stand out from the page: a progress bar or an active icon.
    public static Brush AccentMark => IsBrandAccent && !IsDark ? accentTextLight : accentBrush;
    /// The outline of a selected card or a drop target.
    public static Brush Selection => IsBrandAccent && !IsDark ? textPrimaryLight : accentBrush;
    public static Brush AccentText => IsDark ? accentTextDark : accentTextLight;
    public static Color OnAccentColor => onAccentColor;
    public static Brush OnAccent => onAccentBrush;

    /// The lightest color the app uses. Pure white is never used.
    public static readonly Color OffWhite = Argb(0xFF, 0xFA, 0xF8, 0xF5);

    public static Color ContrastInk(Color background)
    {
        var lum = RelativeLuminance(background);
        var whiteContrast = (1.0 + 0.05) / (lum + 0.05);
        if (whiteContrast >= 4.5) return OffWhite;
        var darkInk = Argb(0xFF, 0x09, 0x0D, 0x16);
        var darkContrast = (lum + 0.05) / (RelativeLuminance(darkInk) + 0.05);
        return darkContrast >= whiteContrast ? darkInk : OffWhite;
    }

    private static double RelativeLuminance(Color color)
    {
        static double Linear(byte c)
        {
            var s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
    public static Brush Critical => IsDark ? criticalDark : criticalLight;
    public static Brush Success => IsDark ? successDark : successLight;
    public static Brush Caution => IsDark ? cautionDark : cautionLight;

    /// An installed family: the rich text boxes only take a font by name.
    public const string MonoFont = "Cascadia Mono, Consolas";
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly FontFamily Body = new("ms-appx:///Assets/Fonts/Geist.ttf#Geist, Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Mono = new("ms-appx:///Assets/Fonts/GeistMono.ttf#Geist Mono, " + MonoFont);
    /// The brand's title face: the app name, page titles, and work item titles.
    public static readonly FontFamily Display = new("ms-appx:///Assets/Fonts/BarlowCondensed-SemiBold.ttf#Barlow Condensed, ms-appx:///Assets/Fonts/BarlowCondensed-SemiBold.ttf#Barlow Condensed SemiBold, Segoe UI");

    private static readonly Dictionary<uint, SolidColorBrush> BrushCache = new(64);

    public static Color Argb(byte a, byte r, byte g, byte b) => Color.FromArgb(a, r, g, b);

    public static SolidColorBrush Solid(Color color)
    {
        var key = ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
        if (BrushCache.TryGetValue(key, out var cached)) return cached;
        if (BrushCache.Count >= 256) BrushCache.Clear();
        var brush = new SolidColorBrush(color);
        BrushCache[key] = brush;
        return brush;
    }

    public static Color Hex(string hex, double opacity = 1)
    {
        var digits = hex.TrimStart('#');
        if (digits.Length != 6 || !int.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)) return Colors.Gray;
        return Color.FromArgb((byte)Math.Round(255 * Math.Clamp(opacity, 0, 1)), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    public static SolidColorBrush HexBrush(string hex, double opacity = 1) => Solid(Hex(hex, opacity));

    public static Color Token(string token, double opacity = 1) => Hex(token.StartsWith('#') ? token : Brand.Label(token, IsDark), opacity);

    public static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static Color Lighten(Color color, double amount) => Color.FromArgb(color.A,
        (byte)(color.R + (255 - color.R) * amount), (byte)(color.G + (255 - color.G) * amount), (byte)(color.B + (255 - color.B) * amount));

    /// Darkened for text on a light page: by a fifth, or further until it has a contrast of 4.5 with the page.
    private static Color ReadableOnLight(Color color)
    {
        var page = RelativeLuminance(OffWhite) + 0.05;
        var amount = 0.2;
        while (amount < 0.8 && page / (RelativeLuminance(Darken(color, amount)) + 0.05) < 4.5) amount += 0.05;
        return Darken(color, amount);
    }

    public static Color Darken(Color color, double amount) => Color.FromArgb(color.A,
        (byte)(color.R * (1 - amount)), (byte)(color.G * (1 - amount)), (byte)(color.B * (1 - amount)));


    public static T Id<T>(this T element, string id, string? name = null) where T : FrameworkElement
    {
        AutomationProperties.SetAutomationId(element, id);
        if (name is not null) AutomationProperties.SetName(element, name);
        return element;
    }

    public static T Tip<T>(this T element, string tip) where T : FrameworkElement
    {
        ToolTipService.SetToolTip(element, tip);
        if (string.IsNullOrEmpty(AutomationProperties.GetName(element))) AutomationProperties.SetName(element, tip);
        return element;
    }

    /// Tracks whether an input method is composing uncommitted text in <paramref name="box"/>.
    public static Func<bool> TrackComposition(TextBox box, Action? onCompleted = null)
    {
        var guard = new CompositionGuard();
        box.TextCompositionStarted += (_, _) => guard.Begin();
        box.TextCompositionEnded += (_, _) =>
        {
            if (guard.End()) onCompleted?.Invoke();
        };
        box.LostFocus += (_, _) =>
        {
            if (guard.LoseFocus()) onCompleted?.Invoke();
        };
        return () => guard.IsComposing;
    }

    public static T Margin<T>(this T element, double left, double top, double right, double bottom) where T : FrameworkElement
    {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    public static T Margin<T>(this T element, double all) where T : FrameworkElement
    {
        element.Margin = new Thickness(all);
        return element;
    }

    public static T Align<T>(this T element, HorizontalAlignment horizontal = HorizontalAlignment.Stretch,
        VerticalAlignment vertical = VerticalAlignment.Stretch) where T : FrameworkElement
    {
        element.HorizontalAlignment = horizontal;
        element.VerticalAlignment = vertical;
        return element;
    }

    public static T Center<T>(this T element) where T : FrameworkElement => element.Align(HorizontalAlignment.Center, VerticalAlignment.Center);

    public static T Width<T>(this T element, double width) where T : FrameworkElement
    {
        element.Width = width;
        return element;
    }

    public static T Height<T>(this T element, double height) where T : FrameworkElement
    {
        element.Height = height;
        return element;
    }

    public static TextBlock Text(string text, double size = 14, FontWeight? weight = null, Brush? brush = null, bool wrap = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontFamily = Body,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            Foreground = brush ?? TextPrimary,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return block;
    }

    public static TextBlock Caption(string text, Brush? brush = null) => Text(text, 13, null, brush ?? TextSecondary);
    public static TextBlock BodyStrong(string text) => Text(text, 14, FontWeights.SemiBold);
    public static TextBlock Subtitle(string text) => Text(text, 20, FontWeights.SemiBold);
    /// A page title: capitals in the title face. Screen readers get the text as written.
    public static TextBlock Title(string text, double size = 32)
    {
        var block = Text("", size, FontWeights.SemiBold);
        block.FontFamily = Display;
        block.CharacterSpacing = 12;
        SetTitle(block, text);
        return block;
    }

    public static void SetTitle(TextBlock title, string text)
    {
        title.Text = text.ToUpper(CultureInfo.CurrentCulture);
        AutomationProperties.SetName(title, text);
    }

    public static TextBlock Code(string text, double size = 12, Brush? brush = null)
    {
        var block = Text(text, size, FontWeights.Medium, brush ?? TextSecondary);
        block.FontFamily = Mono;
        return block;
    }

    /// Builds content for a surface whose theme differs from the page around it.
    public static T Themed<T>(bool dark, Func<T> build)
    {
        var saved = IsDark;
        IsDark = dark;
        try { return build(); }
        finally { IsDark = saved; }
    }

    public static FontIcon Icon(string glyph, double size = 16, Brush? brush = null)
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = size, FontFamily = Icons, VerticalAlignment = VerticalAlignment.Center };
        if (brush is not null) icon.Foreground = brush;
        return icon;
    }

    public static StackPanel Row(double spacing, params UIElement?[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var child in children) if (child is not null) panel.Children.Add(child);
        return panel;
    }

    public static StackPanel Column(double spacing, params UIElement?[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical, Spacing = spacing };
        foreach (var child in children) if (child is not null) panel.Children.Add(child);
        return panel;
    }

    public static Grid Columns(string definition, params UIElement?[] children)
    {
        var grid = new Grid { ColumnSpacing = 0 };
        foreach (var part in definition.Split(',', StringSplitOptions.TrimEntries))
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Length(part) });
        }
        for (var index = 0; index < children.Length; index++)
        {
            if (children[index] is not { } child) continue;
            Grid.SetColumn((FrameworkElement)child, index);
            grid.Children.Add(child);
        }
        return grid;
    }

    public static Grid Rows(string definition, params UIElement?[] children)
    {
        var grid = new Grid();
        foreach (var part in definition.Split(',', StringSplitOptions.TrimEntries))
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = Length(part) });
        }
        for (var index = 0; index < children.Length; index++)
        {
            if (children[index] is not { } child) continue;
            Grid.SetRow((FrameworkElement)child, index);
            grid.Children.Add(child);
        }
        return grid;
    }

    private static GridLength Length(string part) => part switch
    {
        "auto" => GridLength.Auto,
        "*" => new GridLength(1, GridUnitType.Star),
        _ when part.EndsWith('*') => new GridLength(double.Parse(part[..^1], CultureInfo.InvariantCulture), GridUnitType.Star),
        _ => new GridLength(double.Parse(part, CultureInfo.InvariantCulture)),
    };

    public static Border Card(UIElement content, double padding = 16, double radius = 8) => new()
    {
        Child = content,
        Padding = new Thickness(padding),
        CornerRadius = new CornerRadius(radius),
        Background = CardBackground,
        BorderBrush = CardStroke,
        BorderThickness = new Thickness(1),
    };

    public static Button Button(string text, Action click, bool accent = false, string? glyph = null)
    {
        var onAccent = accent ? OnAccent : null;
        var label = Text(text, 14, accent ? FontWeights.SemiBold : null, onAccent);
        if (!accent) label.ClearValue(TextBlock.ForegroundProperty);
        var button = new Button
        {
            Content = glyph is null ? label : Row(8, Icon(glyph, 14, onAccent), label),
            MinHeight = 32,
        };
        if (accent)
        {
            button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            button.Foreground = onAccent;
            button.Resources["AccentButtonForeground"] = onAccent;
            button.Resources["AccentButtonForegroundPointerOver"] = onAccent;
            button.Resources["AccentButtonForegroundPressed"] = onAccent;
            button.Resources["AccentButtonBackground"] = Accent;
            button.Resources["AccentButtonBackgroundPointerOver"] = Solid(IsDark ? Lighten(AccentColor, 0.12) : Darken(AccentColor, 0.10));
            button.Resources["AccentButtonBackgroundPressed"] = Solid(IsDark ? Darken(AccentColor, 0.12) : Darken(AccentColor, 0.18));
        }
        else
        {
            OpenBoard.App.Accent.InkButton(button.Resources);
        }
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button IconButton(string glyph, string tip, Action click, double size = 16)
    {
        var button = new Button
        {
            Content = Icon(glyph, size),
            Padding = new Thickness(8, 6, 8, 6),
            Background = Transparent,
            BorderBrush = Transparent,
        };
        button.Tip(tip);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button Subtle(UIElement content, Action click)
    {
        var button = new Button
        {
            Content = content,
            Background = Transparent,
            BorderBrush = Transparent,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 6, 8, 6),
        };
        button.Click += (_, _) => click();
        return button;
    }

    public static MenuFlyoutItem Item(string text, Action click, string? glyph = null, string? id = null, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
        if (glyph is not null) item.Icon = new FontIcon { Glyph = glyph, FontFamily = Icons };
        if (id is not null) AutomationProperties.SetAutomationId(item, id);
        item.Click += (_, _) => click();
        return item;
    }

    public static ToggleMenuFlyoutItem Toggle(string text, bool isOn, Action<bool> changed)
    {
        var item = new ToggleMenuFlyoutItem { Text = text, IsChecked = isOn };
        item.Click += (_, _) => changed(item.IsChecked);
        return item;
    }

    public static RadioMenuFlyoutItem Radio(string text, string group, bool isOn, Action pick)
    {
        var item = new RadioMenuFlyoutItem { Text = text, GroupName = group, IsChecked = isOn };
        item.Click += (_, _) => pick();
        return item;
    }

    public static MenuFlyoutSubItem Submenu(string text, string? glyph, params MenuFlyoutItemBase[] items)
    {
        var sub = new MenuFlyoutSubItem { Text = text };
        if (glyph is not null) sub.Icon = new FontIcon { Glyph = glyph, FontFamily = Icons };
        foreach (var item in items) sub.Items.Add(item);
        return sub;
    }

    public static MenuFlyout LazyMenu(Func<MenuFlyout> build)
    {
        var menu = new MenuFlyout();
        if (UsesTintedOverlays) menu.MenuFlyoutPresenterStyle = OverlayStyle<MenuFlyoutPresenter>();
        menu.Opening += (_, _) =>
        {
            if (UsesTintedOverlays) menu.MenuFlyoutPresenterStyle = OverlayStyle<MenuFlyoutPresenter>();
            else menu.ClearValue(MenuFlyout.MenuFlyoutPresenterStyleProperty);
            menu.Items.Clear();
            var built = build();
            var items = built.Items.ToList();
            built.Items.Clear();
            foreach (var item in items)
            {
                menu.Items.Add(item);
            }
        };
        return menu;
    }

    public static MenuFlyout Menu(params MenuFlyoutItemBase?[] items)
    {
        var menu = new MenuFlyout();
        if (UsesTintedOverlays) menu.MenuFlyoutPresenterStyle = OverlayStyle<MenuFlyoutPresenter>();
        foreach (var item in items) if (item is not null) menu.Items.Add(item);
        return menu;
    }

    public static Brush OverlayBackground()
    {
        if (!UsesTintedOverlays) return SolidLayer;
        var neutral = IsDark ? "#242424" : "#FDFCFB";
        return HexBrush(Hsb.Mix(neutral, OverlayTint!, IsDark ? 0.17 : 0.10));
    }

    public static Style OverlayStyle<T>() where T : Control
    {
        var style = new Style(typeof(T));
        style.Setters.Add(new Setter(Control.BackgroundProperty, OverlayBackground()));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, SurfaceStroke));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(12)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6)));
        return style;
    }

    public static MenuFlyoutSeparator Separator() => new();

    public static MenuFlyoutItem Header(string text) => new() { Text = text, IsEnabled = false, FontSize = 12 };

    public static FrameworkElement Unavailable(string glyph, string title, string description, params UIElement[] actions)
    {
        var column = Column(12,
            Icon(glyph, 40, TextTertiary).Center(),
            Subtitle(title).Center(),
            Text(description, 14, null, TextSecondary, wrap: true).Center());
        ((TextBlock)column.Children[2]).TextAlignment = TextAlignment.Center;
        ((TextBlock)column.Children[2]).MaxWidth = 420;
        if (actions.Length > 0) column.Children.Add(Row(8, actions).Center());
        column.Center();
        return column;
    }

    public static ScrollViewer Scroll(UIElement content, bool horizontal = false) => new()
    {
        Content = content,
        HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        HorizontalScrollMode = horizontal ? ScrollMode.Enabled : ScrollMode.Disabled,
        VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
        VerticalScrollMode = horizontal ? ScrollMode.Disabled : ScrollMode.Enabled,
    };

    public static Microsoft.UI.Xaml.Shapes.Ellipse Dot(Color color, double size = 8) => new()
    {
        Width = size,
        Height = size,
        Fill = Solid(color),
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static void Flyout(FrameworkElement anchor, UIElement content, FlyoutPlacementMode placement = FlyoutPlacementMode.Bottom, Action? closed = null)
    {
        var flyout = new Flyout { Content = content, Placement = placement };
        if (closed is not null) flyout.Closed += (_, _) => closed();
        flyout.ShowAt(anchor);
    }
}

public static class Accent
{
    private static readonly Windows.UI.ViewManagement.UISettings SystemSettings = new();
    public static Color SystemColor => SystemSettings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);

    public static void Apply(ResourceDictionary resources, AppSettings settings)
    {
        var choice = settings.Choice(SettingKey.Accent, AccentChoice.Amber);
        Color color;
        if (choice.Hex() is { } hex)
        {
            color = Ui.Hex(hex);
        }
        else
        {
            color = SystemColor;
        }
        Ui.AccentColor = color;
        resources["SystemAccentColor"] = color;
        // Controls fill with Light2 in dark mode and Dark1 in light mode, where amber would hide their white marks.
        var brand = Ui.IsBrandAccent;
        var deep = Ui.Hex(Brand.DeepTeal);
        resources["SystemAccentColorLight1"] = brand ? color : Ui.Lighten(color, 0.2);
        resources["SystemAccentColorLight2"] = brand ? color : Ui.Lighten(color, 0.4);
        resources["SystemAccentColorLight3"] = Ui.Lighten(color, brand ? 0.2 : 0.6);
        resources["SystemAccentColorDark1"] = brand ? deep : Ui.Darken(color, 0.2);
        resources["SystemAccentColorDark2"] = brand ? Ui.Darken(deep, 0.15) : Ui.Darken(color, 0.4);
        resources["SystemAccentColorDark3"] = brand ? Ui.Darken(deep, 0.3) : Ui.Darken(color, 0.6);
        foreach (var (_, overrides) in Attached) ApplyAccent(overrides);
    }

    /// Overrides for the stock controls, which otherwise write in pure white in dark mode and open pure white
    /// fields and menus in light mode. App resources look in merged dictionaries before their own theme
    /// dictionaries, so the app's copy only wins as the last merged dictionary, after XamlControlsResources.
    /// Each window and dialog holds a copy too: a control asks its parents before the app, and with the app's
    /// copy alone some buttons stayed white.
    private static readonly List<(ResourceDictionary Owner, ResourceDictionary Overrides)> Attached = new();

    public static void Attach(ResourceDictionary owner)
    {
        if (Attached.Any(entry => ReferenceEquals(entry.Owner, owner))) return;
        var overrides = new ResourceDictionary();
        foreach (var theme in new[] { "Light", "Dark" })
        {
            overrides.ThemeDictionaries[theme] = Ui.Themed(theme == "Dark", () =>
            {
                var dictionary = new ResourceDictionary();
                foreach (var key in Inks) dictionary[key] = Ui.TextPrimary;
                foreach (var key in InksOnAccent) dictionary[key] = InkOnFill;
                foreach (var key in Surfaces) dictionary[key] = Ui.SolidLayer;
                dictionary["NavigationViewContentBackground"] = Ui.Layer;
                dictionary["NavigationViewContentGridBorderBrush"] = Ui.CardStroke;
                return dictionary;
            });
        }
        ApplyAccent(overrides);
        owner.MergedDictionaries.Add(overrides);
        Attached.Add((owner, overrides));
    }

    /// Call when a window or dialog closes, so its copy isn't kept.
    public static void Detach(ResourceDictionary owner) => Attached.RemoveAll(entry => ReferenceEquals(entry.Owner, owner));

    /// On the accent fill of a stock control: a light mark on the dark fill of light mode, and the other way round.
    private static Brush InkOnFill => Ui.IsDark ? Ui.HexBrush(Brand.Charcoal) : Ui.Solid(Ui.OffWhite);

    private static readonly string[] Inks =
    {
        "ButtonForeground", "ButtonForegroundPointerOver", "CalendarDatePickerForeground",
        "CalendarDatePickerTextForegroundSelected", "CalendarViewBlackoutForeground", "CalendarViewCalendarItemForeground",
        "CalendarViewForeground", "CalendarViewHeaderNavigationButtonForeground",
        "CalendarViewHeaderNavigationButtonForegroundPointerOver", "CalendarViewOutOfScopeHoverForeground",
        "CheckBoxForegroundChecked", "CheckBoxForegroundCheckedPointerOver", "CheckBoxForegroundCheckedPressed",
        "CheckBoxForegroundIndeterminate", "CheckBoxForegroundIndeterminatePointerOver",
        "CheckBoxForegroundIndeterminatePressed", "CheckBoxForegroundUnchecked", "CheckBoxForegroundUncheckedPointerOver",
        "CheckBoxForegroundUncheckedPressed", "ComboBoxDropDownForeground", "ComboBoxForeground",
        "ComboBoxForegroundFocused", "ComboBoxForegroundFocusedPressed", "ComboBoxForegroundPointerOver",
        "ComboBoxHeaderForeground", "ComboBoxItemForeground", "ComboBoxItemForegroundPointerOver",
        "ComboBoxItemForegroundSelected", "ComboBoxItemForegroundSelectedPointerOver",
        "ComboBoxItemForegroundSelectedUnfocused", "ContentDialogForeground", "DefaultTextForegroundThemeBrush",
        "InfoBarMessageForeground", "InfoBarTitleForeground", "ListViewItemForeground", "ListViewItemForegroundPointerOver",
        "ListViewItemForegroundPressed", "ListViewItemForegroundSelected", "ListViewItemForegroundSelectedPointerOver",
        "ListViewItemForegroundSelectedPressed", "MenuBarItemForeground", "MenuFlyoutItemForeground",
        "MenuFlyoutItemForegroundPointerOver", "MenuFlyoutItemForegroundPressed", "MenuFlyoutSubItemForeground",
        "MenuFlyoutSubItemForegroundPointerOver", "MenuFlyoutSubItemForegroundPressed",
        "MenuFlyoutSubItemForegroundSubMenuOpened", "NavigationViewButtonForegroundPointerOver",
        "NavigationViewItemForeground", "NavigationViewItemForegroundChecked",
        "NavigationViewItemForegroundCheckedPointerOver", "NavigationViewItemForegroundPointerOver",
        "NavigationViewItemForegroundSelected", "NavigationViewItemForegroundSelectedPointerOver",
        "SelectorBarItemForeground", "SelectorBarItemForegroundSelected", "TextControlForeground",
        "TextControlForegroundFocused", "TextControlForegroundPointerOver", "ToggleButtonForeground",
        "ToggleButtonForegroundIndeterminate", "ToggleButtonForegroundIndeterminatePointerOver",
        "ToggleButtonForegroundPointerOver", "ToggleSwitchContentForeground", "ToggleSwitchHeaderForeground",
        "ToolTipForeground", "ToolTipForegroundBrush",
    };

    private static readonly string[] InksOnAccent =
    {
        "CalendarViewTodayBlackoutForeground", "CalendarViewTodayForeground", "CalendarViewTodaySelectedInnerBorderBrush",
        "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver",
        "CheckBoxCheckGlyphForegroundIndeterminate", "CheckBoxCheckGlyphForegroundIndeterminatePointerOver",
        "CheckBoxCheckGlyphForegroundUnchecked", "CheckBoxCheckGlyphForegroundUncheckedPointerOver",
        "CheckBoxCheckGlyphForegroundUncheckedPressed", "ListViewItemCheckBrush", "ListViewItemDragForeground",
        "ListViewItemMultiArrangeOverlayTextBorder", "ToggleButtonForegroundChecked",
        "ToggleButtonForegroundCheckedPointerOver", "ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver",
        "ToggleSwitchKnobFillOnPressed",
    };

    private static readonly string[] Surfaces =
    {
        "AutoSuggestBoxSuggestionsListBackground", "CalendarViewBackground", "ComboBoxDropDownBackground",
        "ContentDialogBackground", "ContentDialogTopOverlay", "FlyoutPresenterBackground", "MenuFlyoutPresenterBackground",
        "TextControlBackgroundFocused", "ToolTipBackgroundBrush",
    };

    /// The same label colours on one button, for menus and flyouts, which sit outside the windows' own copies.
    public static void InkButton(ResourceDictionary resources)
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var ink = Ui.Themed(theme == "Dark", () => Ui.TextPrimary);
            resources.ThemeDictionaries[theme] = new ResourceDictionary
            {
                ["ButtonForeground"] = ink,
                ["ButtonForegroundPointerOver"] = ink,
            };
        }
    }

    private static void ApplyAccent(ResourceDictionary overrides)
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var dictionary = (ResourceDictionary)overrides.ThemeDictionaries[theme];
            var dark = theme == "Dark";
            ApplyButtons(dictionary, dark, Ui.IsBrandAccent);
            foreach (var key in FocusRings) dictionary[key + "PrimaryBrush"] = Own(Ui.Themed(dark, () => Ui.Selection));
            foreach (var key in FocusRings) dictionary[key + "SecondaryBrush"] = Own(Ui.Themed(dark, () => Ui.Layer));
        }
    }

    /// A key that is set again when the accent changes needs a brush of its own: replacing one whose brush is also
    /// under another key throws a COMException, which stops the app at startup. Ui's brushes are shared, so copy them.
    private static SolidColorBrush Own(Brush brush) => new(((SolidColorBrush)brush).Color);

    private static readonly string[] FocusRings = { "SystemControlFocusVisual", "ListViewItemFocusVisual", "CalendarViewFocusVisual" };

    /// The default button of a dialog is amber like the app's own, in both themes. With another accent it has the
    /// stock fill, set here too so that no amber stays behind after a change of accent.
    private static void ApplyButtons(ResourceDictionary dictionary, bool dark, bool brand)
    {
        var accent = Ui.AccentColor;
        var stock = dark ? Ui.Lighten(accent, 0.4) : Ui.Darken(accent, 0.2);
        var fills = new[] { ("", accent, 1.0), ("PointerOver", Ui.Lighten(accent, 0.2), 0.9), ("Pressed", Ui.Darken(accent, 0.12), 0.8) };
        foreach (var (state, fill, opacity) in fills)
        {
            dictionary["AccentButtonBackground" + state] = brand
                ? new SolidColorBrush(fill)
                : new SolidColorBrush(stock) { Opacity = opacity };
            dictionary["AccentButtonForeground" + state] = Own(brand ? Ui.OnAccent : Ui.Themed(dark, () => InkOnFill));
        }
    }
}
