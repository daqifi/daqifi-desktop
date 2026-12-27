using Daqifi.Desktop.Helpers;
using System.Windows;

namespace Daqifi.Desktop.Test.Helpers;

[TestClass]
public class WindowPlacementTests
{
    private static readonly Rect WorkArea = new(0, 0, 1512, 800);

    [TestMethod]
    public void FitInside_WindowOnScreen_IsUnchanged()
    {
        var window = new Rect(100, 50, 800, 600);

        Assert.AreEqual(window, WindowPlacement.FitInside(window, WorkArea));
    }

    [TestMethod]
    public void FitInside_WindowBehindTaskbar_MovesUpAndKeepsItsSize()
    {
        var result = WindowPlacement.FitInside(new Rect(100, 260, 800, 600), WorkArea);

        Assert.AreEqual(new Rect(100, 200, 800, 600), result);
    }

    [TestMethod]
    public void FitInside_WindowTallerThanWorkArea_ShrinksToFit()
    {
        var result = WindowPlacement.FitInside(new Rect(100, 50, 800, 600), new Rect(0, 0, 1093, 566));

        Assert.AreEqual(new Rect(100, 0, 800, 566), result);
    }

    [TestMethod]
    public void FitInside_TaskbarAtTopLeft_StaysClearOfIt()
    {
        var result = WindowPlacement.FitInside(new Rect(0, 0, 800, 600), new Rect(60, 40, 1452, 760));

        Assert.AreEqual(new Rect(60, 40, 800, 600), result);
    }
}
