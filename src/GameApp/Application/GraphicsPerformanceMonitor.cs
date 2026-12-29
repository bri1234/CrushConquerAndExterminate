namespace GameApp.Application;

/// <summary>Offers a single reduction per match when frame delivery stays slow outside game updates.</summary>
internal sealed class GraphicsPerformanceMonitor
{
    private TimeSpan _elapsed;
    private TimeSpan _updates;
    private int _frames;
    private int _slowSeconds;

    internal bool Visible { get; private set; }
    private bool Dismissed { get; set; }

    /// <summary>Evaluates consecutive one-second windows, ignoring stalls and update-bound frames.</summary>
    internal void Record(TimeSpan interval, TimeSpan updates)
    {
        if (Dismissed || Visible) return;

        if (interval <= TimeSpan.Zero || interval >= TimeSpan.FromSeconds(1))
        {
            Interrupt();
            return;
        }

        _elapsed += interval;
        _updates += updates;
        _frames++;
        if (_elapsed < TimeSpan.FromSeconds(1)) return;

        // Include presentation waits, but require most of the time to be spent outside simulation.
        bool slow = _frames / _elapsed.TotalSeconds < 40 && _updates < 0.4 * _elapsed &&
            (_elapsed - _updates).TotalSeconds / _frames > 1.0 / 60;
        _slowSeconds = slow ? _slowSeconds + 1 : 0;
        Visible = _slowSeconds >= 15;
        ClearWindow();
    }

    /// <summary>Restarts the observation period after a pause or loss of focus.</summary>
    internal void Interrupt()
    {
        ClearWindow();
        _slowSeconds = 0;
        Visible = false;
    }

    /// <summary>Stops prompting until the next match.</summary>
    internal void Dismiss()
    {
        Visible = false;
        Dismissed = true;
    }

    /// <summary>Starts a fresh sampling window.</summary>
    private void ClearWindow()
    {
        _elapsed = TimeSpan.Zero;
        _updates = TimeSpan.Zero;
        _frames = 0;
    }
}
