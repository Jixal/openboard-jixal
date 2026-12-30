namespace OpenBoard.Core;

/// Dragging sidebar projects and categories.
public static class ProjectRowDrag
{
    /// A press that moves less than this is still a click.
    public const double Threshold = 5;
    /// Half the gap between adjacent rows.
    public const double Reach = 1;

    public static bool Starts(double from, double to) => Math.Abs(to - from) >= Threshold;

    public static bool InsertAfter(double y, double height) => y >= height / 2;

    // The store removes the source before inserting at the requested index.
    public static int InsertionIndex(int source, int target, bool after) =>
        target + (after ? 1 : 0) - (source < target ? 1 : 0);

    // Each slot is immediately before a header. Expanded contents belong to
    // the preceding category, and the last slot is before Uncategorized.
    public static int CategorySlot(IEnumerable<double> headerCenters, double y)
    {
        var slot = 0;
        foreach (var center in headerCenters)
        {
            if (y < center) break;
            slot++;
        }
        return slot;
    }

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
