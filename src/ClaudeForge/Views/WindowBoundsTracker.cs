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
/// </remarks>
internal sealed class WindowBoundsTracker
{
    /// <summary>How long bounds must have stood before a change of state no longer drops them.</summary>
    internal static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(500);

    private readonly TimeProvider _time;
    private readonly List<(long At, WindowBounds Bounds)> _provisional = [];
    private WindowBounds _settled;
    private WindowState _state = WindowState.Normal;

    /// <summary>Starts tracking a window that has just been opened in its normal state.</summary>
    /// <param name="initial">The normal bounds the window was opened with.</param>
    /// <param name="time">The clock that decides when bounds have settled.</param>
    public WindowBoundsTracker(WindowBounds initial, TimeProvider time)
    {
        _settled = initial;
        _time = time;
    }

    /// <summary>The bounds the window has, or will return to, in its normal state.</summary>
    public WindowBounds NormalBounds => _provisional.Count > 0 ? _provisional[^1].Bounds : _settled;

    /// <summary>
    /// Whether the window is maximized. A minimized window keeps the answer it had before, so
    /// closing it from the taskbar does not forget that it was maximized.
    /// </summary>
    public bool IsMaximized { get; private set; }

    /// <summary>Records the window's state and bounds. Call it whenever any of them changes.</summary>
    public void Observe(WindowState state, WindowBounds bounds)
    {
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
            _provisional.Add((_time.GetTimestamp(), bounds));
        }
    }

    private void Settle()
    {
        int settled = 0;
        while (settled < _provisional.Count && _time.GetElapsedTime(_provisional[settled].At) >= SettleTime)
        {
            _settled = _provisional[settled].Bounds;
            settled++;
        }

        _provisional.RemoveRange(0, settled);
    }
}
