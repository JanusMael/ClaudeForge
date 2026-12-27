using Avalonia;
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
        _tracker = new WindowBoundsTracker(Opened, _time, openingMaximized: false);
    }

    [Fact]
    public void AResize_IsTheNewNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.False(_tracker.IsMaximized);
    }

    [Fact]
    public void Maximize_SizeReportedBeforeState_KeepsTheNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);
        _time.Advance(TimeSpan.FromSeconds(5));

        // Win32: the size arrives first, with the state still Normal.
        _tracker.Observe(WindowState.Normal, FullScreen, fillsScreen: true);
        _tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.True(_tracker.IsMaximized);
    }

    [Fact]
    public void Maximize_StateReportedBeforeSize_KeepsTheNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);
        _time.Advance(TimeSpan.FromSeconds(5));

        // X11: the state arrives first, with the window still at its old bounds.
        _tracker.Observe(WindowState.Maximized, Resized, fillsScreen: false);
        _tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.True(_tracker.IsMaximized);
    }

    [Fact]
    public void MaximizeRightAfterOpening_KeepsTheOpeningBounds()
    {
        _tracker.Observe(WindowState.Normal, FullScreen, fillsScreen: true);
        _tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);

        Assert.Equal(Opened, _tracker.NormalBounds);
    }

    [Fact]
    public void Restore_ThenResize_TakesTheNewBounds()
    {
        _tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);
        _tracker.Observe(WindowState.Maximized, Opened, fillsScreen: false);
        _tracker.Observe(WindowState.Normal, Opened, fillsScreen: false);
        _tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.False(_tracker.IsMaximized);
    }

    [Fact]
    public void Minimize_KeepsTheNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);
        _time.Advance(TimeSpan.FromSeconds(5));

        // Win32 parks a minimized window at -32000.
        WindowBounds parked = Resized with { X = -32000, Y = -32000 };
        _tracker.Observe(WindowState.Normal, parked, fillsScreen: false);
        _tracker.Observe(WindowState.Minimized, parked, fillsScreen: false);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.False(_tracker.IsMaximized);
    }

    [Fact]
    public void MinimizeWhileMaximized_IsStillMaximized()
    {
        _tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);
        _tracker.Observe(WindowState.Minimized, FullScreen, fillsScreen: true);

        Assert.Equal(Opened, _tracker.NormalBounds);
        Assert.True(_tracker.IsMaximized);
    }

    [Fact]
    public void Maximize_StateLaterThanTheSettleTime_KeepsTheNormalBounds()
    {
        _tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);
        _time.Advance(TimeSpan.FromSeconds(5));

        _tracker.Observe(WindowState.Normal, FullScreen, fillsScreen: true);
        _time.Advance(WindowBoundsTracker.SettleTime * 2);
        _tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);

        Assert.Equal(Resized, _tracker.NormalBounds);
        Assert.True(_tracker.IsMaximized);
    }

    [Fact]
    public void ANormalWindowAsLargeAsTheScreen_IsSavedAtThatSize()
    {
        _tracker.Observe(WindowState.Normal, FullScreen, fillsScreen: true);
        _time.Advance(TimeSpan.FromMinutes(1));
        _tracker.Observe(WindowState.Normal, FullScreen, fillsScreen: true);

        Assert.Equal(FullScreen, _tracker.NormalBounds);
        Assert.False(_tracker.IsMaximized);
    }

    [Fact]
    public void ScreenFillingBounds_LeftForSmallerOnes_AreNotTheNormalOnes()
    {
        _tracker.Observe(WindowState.Normal, FullScreen, fillsScreen: true);
        _time.Advance(TimeSpan.FromSeconds(5));
        _tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);
        _tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);

        // Resized had not settled either, so what is left is what the window opened with.
        Assert.Equal(Opened, _tracker.NormalBounds);
    }

    [Fact]
    public void OpeningMaximized_StateNormalForLongerThanTheSettleTime_KeepsTheOpeningBounds()
    {
        // X11: the state set by the app is overwritten with Normal until the window manager acts,
        // and the size read meanwhile includes the frame.
        WindowBounds framed = Opened with { Width = Opened.Width + 2, Height = Opened.Height + 30 };
        WindowBoundsTracker tracker = new(Opened, _time, openingMaximized: true);

        tracker.Observe(WindowState.Maximized, Opened, fillsScreen: false);
        tracker.Observe(WindowState.Normal, framed, fillsScreen: false);
        _time.Advance(TimeSpan.FromMilliseconds(900));
        tracker.Observe(WindowState.Normal, FullScreen, fillsScreen: true);

        Assert.Equal(Opened, tracker.NormalBounds);
        Assert.True(tracker.IsMaximized);

        tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);

        Assert.Equal(Opened, tracker.NormalBounds);
        Assert.True(tracker.IsMaximized);
    }

    [Fact]
    public void OpenedMaximized_RestoredAtOnce_IsNoLongerMaximized()
    {
        WindowBoundsTracker tracker = new(Opened, _time, openingMaximized: true);
        tracker.Observe(WindowState.Maximized, FullScreen, fillsScreen: true);

        tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);

        Assert.Equal(Resized, tracker.NormalBounds);
        Assert.False(tracker.IsMaximized);
    }

    [Fact]
    public void OpeningMaximized_NeverHappens_BelievesTheWindowAfterTheLimit()
    {
        WindowBoundsTracker tracker = new(Opened, _time, openingMaximized: true);
        tracker.Observe(WindowState.Normal, Opened, fillsScreen: false);
        _time.Advance(WindowBoundsTracker.OpeningLimit);

        tracker.Observe(WindowState.Normal, Resized, fillsScreen: false);

        Assert.Equal(Resized, tracker.NormalBounds);
        Assert.False(tracker.IsMaximized);
    }

    [Theory]
    [InlineData(1920, 1040, 1.0, true)]
    [InlineData(1536, 832, 1.25, true)]
    [InlineData(1919.5, 1039.5, 1.0, true)]
    [InlineData(1920, 1000, 1.0, false)]
    [InlineData(960, 1040, 1.0, false)]
    public void FillsScreen_ComparesBothSidesInPixels(double width, double height, double scaling, bool expected)
    {
        PixelRect workingArea = new(0, 0, 1920, 1040);

        Assert.Equal(expected, WindowBoundsTracker.FillsScreen(new Size(width, height), scaling, workingArea));
    }
}
