using Avalonia.Controls;
using Bennewitz.Ninja.ClaudeForge.Views;
using Microsoft.Extensions.Time.Testing;

namespace Bennewitz.Ninja.ClaudeForge.Tests.Views;

/// <summary>
/// The event orders each platform's window manager produces, replayed without one. The headless
/// platform has no window manager, so it cannot produce them itself.
/// </summary>
public sealed class WindowBoundsTrackerTests
{
    private static readonly WindowBounds Opened = new(1000, 700, 100, 80);
    private static readonly WindowBounds Resized = new(1100, 750, 120, 90);
    private static readonly WindowBounds FullScreen = new(1920, 1040, -8, -8);

    private readonly FakeTimeProvider _time = new();
    private readonly WindowBoundsTracker _tracker;

    public WindowBoundsTrackerTests()
    {
        _tracker = new WindowBoundsTracker(Opened, _time);
    }

    [Fact]
    public void AResize_IsTheNewNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.False(_tracker.IsMaximized);
    }

    [Fact]
    public void Maximize_SizeReportedBeforeState_KeepsTheNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized);
        _time.Advance(TimeSpan.FromSeconds(5));

        // Win32: the size arrives first, with the state still Normal.
        _tracker.Observe(WindowState.Normal, FullScreen);
        _tracker.Observe(WindowState.Maximized, FullScreen);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.True(_tracker.IsMaximized);
    }

    [Fact]
    public void Maximize_StateReportedBeforeSize_KeepsTheNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized);
        _time.Advance(TimeSpan.FromSeconds(5));

        // X11: the state arrives first, with the window still at its old bounds.
        _tracker.Observe(WindowState.Maximized, Resized);
        _tracker.Observe(WindowState.Maximized, FullScreen);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.True(_tracker.IsMaximized);
    }

    [Fact]
    public void MaximizeRightAfterOpening_KeepsTheOpeningBounds()
    {
        _tracker.Observe(WindowState.Normal, FullScreen);
        _tracker.Observe(WindowState.Maximized, FullScreen);

        Assert.Equal(Opened, _tracker.NormalBounds);
    }

    [Fact]
    public void Restore_ThenResize_TakesTheNewBounds()
    {
        _tracker.Observe(WindowState.Maximized, FullScreen);
        _tracker.Observe(WindowState.Maximized, Opened);
        _tracker.Observe(WindowState.Normal, Opened);
        _tracker.Observe(WindowState.Normal, Resized);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.False(_tracker.IsMaximized);
    }

    [Fact]
    public void Minimize_KeepsTheNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized);
        _time.Advance(TimeSpan.FromSeconds(5));

        // Win32 parks a minimized window at -32000.
        WindowBounds parked = Resized with { X = -32000, Y = -32000 };
        _tracker.Observe(WindowState.Normal, parked);
        _tracker.Observe(WindowState.Minimized, parked);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.False(_tracker.IsMaximized);
    }

    [Fact]
    public void MinimizeWhileMaximized_IsStillMaximized()
    {
        _tracker.Observe(WindowState.Maximized, FullScreen);
        _tracker.Observe(WindowState.Minimized, FullScreen);

        Assert.Equal(Opened, _tracker.NormalBounds);
        Assert.True(_tracker.IsMaximized);
    }
}
