namespace OpenBoard.Core;

/// Dragging a project within a sidebar folder.
public static class ProjectRowDrag
{
    /// A press that moves less than this is still a click.
    public const double Threshold = 5;
    /// Half the gap between adjacent rows.
    public const double Reach = 1;

    public static bool Starts(double from, double to) => Math.Abs(to - from) >= Threshold;

    public static int Target(IReadOnlyList<(double Top, double Height)> rows, double width, double x, double y)
    {
        if (x < 0 || x > width) return -1;
        for (var index = 0; index < rows.Count; index++)
        {
            if (y >= rows[index].Top - Reach && y <= rows[index].Top + rows[index].Height + Reach) return index;
        }
        return -1;
    }
}
