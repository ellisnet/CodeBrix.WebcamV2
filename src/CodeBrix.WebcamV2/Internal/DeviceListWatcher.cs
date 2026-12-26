using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace CodeBrix.WebcamV2.Internal;

/// <summary>
/// Asks the platform for the connected camera ids at regular intervals and reports a change. Asking is cheap, works the
/// same everywhere, and needs no window or message loop, which the operating systems' own notifications often do.
/// </summary>
internal sealed class DeviceListWatcher : IDisposable
{
    private readonly WebcamPlatform platform;
    private readonly TimeSpan interval;
    private readonly Action changed;
    private readonly Timer timer;
    private HashSet<string> known;
    private volatile bool disposed;

    public DeviceListWatcher(WebcamPlatform platform, TimeSpan interval, Action changed)
    {
        this.platform = platform;
        this.interval = interval;
        this.changed = changed;
        // One shot at a time, set again after each check, so that a slow check is never overtaken by the next.
        timer = new Timer(_ => Check(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        disposed = true;
        timer.Dispose();
    }

    private void Check()
    {
        try
        {
            var ids = platform.GetDeviceIds().ToHashSet(StringComparer.Ordinal);
            bool isChange = known != null && !known.SetEquals(ids);
            known = ids;
            if (isChange && !disposed) changed();
        }
        catch (Exception error)
        {
            Trace.WriteLine($"CodeBrix.WebcamV2: checking the camera list failed: {error}");
        }

        if (disposed) return;
        try
        {
            timer.Change(interval, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Disposed between the check above and here.
        }
    }
}
