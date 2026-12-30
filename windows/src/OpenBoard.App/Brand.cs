using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace OpenBoard.App;

/// The Jixal Boxx brand: its colors, and the banner behind the title bar.
public static class Brand
{
    public const string Amber = OpenBoard.Core.LaneColors.Amber;
    public const string Charcoal = OpenBoard.Core.LaneColors.Ink;
    public const string DeepTeal = "#1D6C63";
    private const string Tone = "#353231";
    private const string Sage = "#81BFAF";
    private const string Teal = "#40978D";
    private const string Coral = "#EE8857";
    private const string Cream = "#FFF1DA";

    /// The width that keeps the search box clear of the stripes.
    public const double StripesWidth = 262;
    /// The same with the cream end alone.
    public const double CreamWidth = 92;

    /// Label and project colors, darkened for cream and lightened for charcoal.
    public static string Label(string token, bool dark) => token switch
    {
        "indigo" => dark ? "#A9ADF5" : "#4A4FC4",
        "blue" => dark ? "#8ACCF5" : "#0071BB",
        "teal" => dark ? "#81BFAF" : "#2F8A7E",
        "green" => dark ? "#8ADB9F" : "#24793A",
        "yellow" => dark ? "#ECD06A" : "#8A6A00",
        "orange" => dark ? "#F5A968" : "#B04A00",
        "red" => dark ? "#FFA69E" : "#C4281C",
        "pink" => dark ? "#F5A3CB" : "#B02A72",
        "purple" => dark ? "#CBB2EA" : "#7A4FA3",
        _ => dark ? "#C0B8AC" : "#655C55",
    };

    /// Flat diagonals at the right end of the title bar, 48 high. The caption buttons sit on the cream.
    /// Coordinates count left from the window's right edge.
    public static Canvas Stripes(bool full)
    {
        var canvas = new Canvas
        {
            Width = 0,
            Height = 48,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetAccessibilityView(canvas, AccessibilityView.Raw);
        if (full) canvas.Children.Add(Shape(Tone, (-570, 48), (-487, 0), (-311, 0), (-311, 48)));
        canvas.Children.Add(Shape(Cream, (-150, 0), (0, 0), (0, 48), (-233, 48)));
        if (!full) return canvas;
        canvas.Children.Add(Shape(Amber, (-404, 48), (-321, 0), (-255, 0), (-338, 48)));
        canvas.Children.Add(Shape(Sage, (-338, 48), (-255, 0), (-150, 0), (-233, 48)));
        canvas.Children.Add(Shape(Teal, (-338, 48), (-296.5, 24), (-296.5, 48)));
        canvas.Children.Add(Shape(Coral, (-296.5, 24), (-265.5, 42), (-276, 48), (-296.5, 48)));
        return canvas;
    }

    private static Polygon Shape(string hex, params (double X, double Y)[] points)
    {
        var corners = new PointCollection();
        foreach (var (x, y) in points) corners.Add(new Point(x, y));
        return new Polygon { Points = corners, Fill = Ui.HexBrush(hex) };
    }
}
