using OpenBoard.Core;
using Xunit;

namespace OpenBoard.Core.Tests;

public class ProjectRowDragTests
{
    private static readonly (double, double)[] Rows = { (1, 32), (35, 32), (69, 32) };

    [Theory]
    [InlineData(2, 0, 0, 0)]
    [InlineData(2, 17, 1, 1)]
    [InlineData(2, 140, 1, 1)]
    [InlineData(0, 160, 2, 1)]
    [InlineData(0, 205, 3, 2)]
    [InlineData(1, 180, 2, 1)]
    public void CategoryDropsStayBetweenWholeGroups(int source, double y, int slot, int destination)
    {
        var actual = ProjectRowDrag.CategorySlot([17, 159, 193], y);
        Assert.Equal(slot, actual);
        Assert.Equal(destination, ProjectRowDrag.InsertionIndex(source, actual, false));
    }

    [Theory]
    [InlineData(100, 104, false)]
    [InlineData(100, 105, true)]
    [InlineData(100, 94, true)]
    public void AShakyClickIsNotADrag(double from, double to, bool drags) => Assert.Equal(drags, ProjectRowDrag.Starts(from, to));

    [Theory]
    [InlineData(3, 0, 16.9, 0)]
    [InlineData(3, 0, 17, 1)]
    [InlineData(0, 3, 10, 2)]
    [InlineData(0, 3, 34, 3)]
    [InlineData(1, 2, 0, 1)]
    [InlineData(2, 1, 33, 2)]
    public void DropMatchesTheIndicatedEdge(int source, int target, double y, int expected) =>
        Assert.Equal(expected, ProjectRowDrag.InsertionIndex(source, target, ProjectRowDrag.InsertAfter(y, 34)));

    [Theory]
    [InlineData(16, 16, 0)]
    [InlineData(34, 16, 0)]
    [InlineData(36, 16, 1)]
    [InlineData(92, 16, 2)]
    [InlineData(102, 16, 2)]
    [InlineData(103, 16, -1)]
    [InlineData(-4, 16, -1)]
    [InlineData(50, -1, -1)]
    [InlineData(50, 33, -1)]
    public void DropsStayInsideTheFolder(double y, double x, int expected) =>
        Assert.Equal(expected, ProjectRowDrag.Target(Rows, 32, x, y));
}
