using OpenBoard.Core;
using Xunit;

namespace OpenBoard.Core.Tests;

public class ProjectRowDragTests
{
    private static readonly (double, double)[] Rows = { (1, 32), (35, 32), (69, 32) };

    [Theory]
    [InlineData(100, 104, false)]
    [InlineData(100, 105, true)]
    [InlineData(100, 94, true)]
    public void AShakyClickIsNotADrag(double from, double to, bool drags) => Assert.Equal(drags, ProjectRowDrag.Starts(from, to));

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
