using Avalonia;
using Avalonia.Controls;

namespace Bennewitz.Ninja.ClaudeForge.Views;

/// <summary>A window's size in device-independent units and its position in screen pixels.</summary>
internal readonly record struct WindowBounds(double Width, double Height, int X, int Y);

/// <summary>
/// Tells a window's normal bounds from the ones it has while maximized, minimized or full screen.
/// Avalonia reports only the current bounds, so the last normal ones have to be remembered.
/// </summary>
/// <remarks>
/// ⛔ Checking <see cref="WindowState"/> when the bounds change is not enough. Win32 reports a
/// maximized window's new size while the state still says <see cref="WindowState.Normal"/>, and X11
/// can change the state first, while the window still has its old bounds. So bounds stay provisional
/// for <see cref="SettleTime"/>, and leaving the normal state drops the provisional ones.
/// <para>
/// Two things that time alone does not catch. A window opened maximized on X11 can read
/// <see cref="WindowState.Normal"/>, a frame larger than it really is, for longer than
/// <see cref="SettleTime"/>: nothing is recorded until it is maximized, or until
/// <see cref="OpeningLimit"/>. And bounds that fill the screen never settle, however long they
/// stand, because they are far more likely a maximized window whose state is late.
/// </para>
/// </remarks>
internal sealed class WindowBoundsTracker
{
    /// <summary>How long bounds must have stood before a change of state no longer drops them.</summary>
    internal static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How long a window opened maximized may take to get there before what it reports is believed.
    /// The wait measured on X11 was 80 ms on an idle machine and nearly a second on a busy one.
    /// </summary>
    internal static readonly TimeSpan OpeningLimit = TimeSpan.FromSeconds(3);

    private readonly TimeProvider _time;
    private readonly long _openedAt;
    private readonly List<(long At, WindowBounds Bounds, bool FillsScreen)> _provisional = [];
    private bool _opening;
    private WindowBounds _settled;
    private WindowState _state;

    /// <summary>Starts tracking a window that has just been opened.</summary>
    /// <param name="initial">The normal bounds the window was opened with.</param>
    /// <param name="time">The clock that decides when bounds have settled.</param>
    /// <param name="openingMaximized">Whether the window is about to be maximized as it opens.</param>
    public WindowBoundsTracker(WindowBounds initial, TimeProvider time, bool openingMaximized)
    {
        _settled = initial;
        _time = time;
        _openedAt = time.GetTimestamp();
        _opening = openingMaximized;
        IsMaximized = openingMaximized;
        _state = openingMaximized ? WindowState.Maximized : WindowState.Normal;
    }

    /// <summary>The bounds the window has, or will return to, in its normal state.</summary>
    public WindowBounds NormalBounds => _provisional.Count > 0 ? _provisional[^1].Bounds : _settled;

    /// <summary>
    /// Whether the window is maximized. A minimized window keeps the answer it had before, so
    /// closing it from the taskbar does not forget that it was maximized.
    /// </summary>
    public bool IsMaximized { get; private set; }

    /// <summary>
    /// Whether a window of this size covers the whole working area of its screen, as a maximized
    /// one does. A pixel is allowed for rounding at fractional scales.
    /// </summary>
    /// <param name="size">The window's size with its frame, in device-independent units.</param>
    /// <param name="scaling">How many pixels one of those units is.</param>
    /// <param name="workingArea">The screen's working area, in pixels.</param>
    public static bool FillsScreen(Size size, double scaling, PixelRect workingArea) =>
        size.Width * scaling >= workingArea.Width - 1 && size.Height * scaling >= workingArea.Height - 1;

    /// <summary>Records the window's state and bounds. Call it whenever any of them changes.</summary>
    /// <param name="state">The state the window reports, which can be late.</param>
    /// <param name="bounds">The bounds the window reports.</param>
    /// <param name="fillsScreen">Whether those bounds fill the screen; see <see cref="FillsScreen"/>.</param>
    public void Observe(WindowState state, WindowBounds bounds, bool fillsScreen)
    {
        if (_opening)
        {
            bool arrived = state == WindowState.Maximized && fillsScreen;
            if (!arrived && _time.GetElapsedTime(_openedAt) < OpeningLimit)
            {
                return;
            }

            _opening = false;
        }

        Settle();

        if (state != _state)
        {
            if (_state == WindowState.Normal)
            {
                _provisional.Clear();
            }

            _state = state;
            if (state != WindowState.Minimized)
            {
                IsMaximized = state == WindowState.Maximized;
            }
        }

        if (state == WindowState.Normal && (_provisional.Count == 0 || _provisional[^1].Bounds != bounds))
        {
            _provisional.Add((_time.GetTimestamp(), bounds, fillsScreen));
        }
    }

    private void Settle()
    {
        int settled = 0;
        while (settled < _provisional.Count && _time.GetElapsedTime(_provisional[settled].At) >= SettleTime)
        {
            if (!_provisional[settled].FillsScreen)
            {
                _settled = _provisional[settled].Bounds;
            }
            else if (settled == _provisional.Count - 1)
            {
                // The window still has these, so they stay the answer until it leaves the normal
                // state, and are dropped then like any other provisional ones.
                break;
            }

            settled++;
        }

        _provisional.RemoveRange(0, settled);
    }
}
