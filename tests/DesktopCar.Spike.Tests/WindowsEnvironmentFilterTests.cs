using System;
using System.Drawing;
using DesktopCar.Spike;
using Xunit;

namespace DesktopCar.Spike.Tests;

public sealed class WindowsEnvironmentFilterTests
{
    private static readonly IntPtr Car = new(100);
    private static readonly IntPtr Selection = new(200);
    private static readonly IntPtr Overlay = new(300);
    private static readonly Rectangle NormalBounds = new(100, 100, 800, 600);

    [Fact]
    public void ExcludesOwnCarSelectionAndBubbleOverlayWindows()
    {
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(Car, Car, Selection, Overlay, true, false, false, 0, NormalBounds, "WindowsForms10.Window"));
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(Selection, Car, Selection, Overlay, true, false, false, 0, NormalBounds, "WindowsForms10.Window"));
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(Overlay, Car, Selection, Overlay, true, false, false, 0, NormalBounds, "WindowsForms10.Window"));
    }

    [Fact]
    public void ExcludesCloakedInvisibleMinimizedAndClickThroughWindows()
    {
        const long layeredTransparent = 0x00080000L | 0x00000020L;
        const long toolNoActivate = 0x00000080L | 0x08000000L;

        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(new(400), Car, Selection, Overlay, false, false, false, 0, NormalBounds, "Chrome_WidgetWin_1"));
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(new(401), Car, Selection, Overlay, true, true, false, 0, NormalBounds, "Chrome_WidgetWin_1"));
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(new(402), Car, Selection, Overlay, true, false, true, 0, NormalBounds, "ApplicationFrameWindow"));
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(new(403), Car, Selection, Overlay, true, false, false, layeredTransparent, NormalBounds, "OverlayClass"));
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(new(404), Car, Selection, Overlay, true, false, false, toolNoActivate, NormalBounds, "TooltipClass"));
    }

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    [InlineData("Windows.UI.Core.CoreWindow")]
    [InlineData("CEF-OSC-WIDGET")]
    public void ExcludesKnownSystemAndOverlayClasses(string className)
    {
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(new(500), Car, Selection, Overlay, true, false, false, 0, NormalBounds, className));
    }

    [Fact]
    public void IncludesNormalVisibleApplicationWindow()
    {
        Assert.True(WindowsEnvironment.ShouldIncludeObstacleWindow(new(600), Car, Selection, Overlay, true, false, false, 0, NormalBounds, "Chrome_WidgetWin_1"));
        Assert.False(WindowsEnvironment.ShouldIncludeObstacleWindow(new(601), Car, Selection, Overlay, true, false, false, 0, new Rectangle(0, 0, 16, 16), "Chrome_WidgetWin_1"));
    }
}
