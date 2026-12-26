using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.WebcamV2.Devices;
using CodeBrix.WebcamV2.Internal;

namespace CodeBrix.WebcamV2;

/// <summary>Finds the connected cameras and tells when that changes.</summary>
public static class WebcamDevices
{
    private static readonly object Gate = new object();
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(2);
    private static EventHandler devicesChanged;
    private static DeviceListWatcher watcher;

    /// <summary>
    /// Raised on a background thread, within a few seconds, when a camera is plugged in or removed. Call
    /// <see cref="GetDevicesAsync"/> for the new list. The computer is watched only while the event has handlers.
    /// </summary>
    public static event EventHandler DevicesChanged
    {
        add
        {
            lock (Gate)
            {
                devicesChanged += value;
                if (devicesChanged != null) watcher ??= new DeviceListWatcher(WebcamPlatform.Current, WatchInterval, RaiseChanged);
            }
        }

        remove
        {
            lock (Gate)
            {
                devicesChanged -= value;
                if (devicesChanged != null) return;
                watcher?.Dispose();
                watcher = null;
            }
        }
    }

    /// <summary>
    /// Describes every connected camera. This talks to the cameras and can take a moment, so it runs in the background; it
    /// does not disturb a camera that is in use.
    /// </summary>
    /// <param name="cancellationToken">Gives up waiting for the list.</param>
    /// <returns>The cameras; an empty list when there are none.</returns>
    /// <exception cref="PlatformNotSupportedException">There is no camera support for this operating system.</exception>
    /// <exception cref="WebcamException">The system could not list its cameras, for example on a Windows N edition without the Media Feature Pack.</exception>
    public static Task<IReadOnlyList<WebcamDevice>> GetDevicesAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => WebcamPlatform.Current.GetDevices(), cancellationToken);

    /// <summary>Finds the camera with a saved <see cref="WebcamDevice.Id"/>.</summary>
    /// <param name="id">The id to look for.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    /// <returns>The camera, or null when it is not connected.</returns>
    /// <exception cref="PlatformNotSupportedException">There is no camera support for this operating system.</exception>
    /// <exception cref="WebcamException">The system could not list its cameras, for example on a Windows N edition without the Media Feature Pack.</exception>
    public static async Task<WebcamDevice> FindDeviceAsync(string id, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        IReadOnlyList<WebcamDevice> devices = await GetDevicesAsync(cancellationToken).ConfigureAwait(false);
        return devices.FirstOrDefault(device => string.Equals(device.Id, id, StringComparison.Ordinal));
    }

    private static void RaiseChanged()
    {
        EventHandler handlers;
        lock (Gate) handlers = devicesChanged;
        handlers?.Invoke(null, EventArgs.Empty);
    }
}
