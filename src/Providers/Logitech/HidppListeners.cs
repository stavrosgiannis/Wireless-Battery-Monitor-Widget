using System.Collections.Concurrent;
using Wireless_Battery_Monitor_Widget.Infrastructure.Hid;
using Wireless_Battery_Monitor_Widget.Core.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Providers.Logitech;

/// <summary>
/// Listens on every HID++ endpoint (receiver or directly connected device) for notifications. Each
/// endpoint gets its own handles on the long and the short collection, so the request/response traffic of
/// <see cref="HidppChannel"/> keeps working unchanged; answers seen here are dropped by
/// <see cref="HidppNotification.Parse"/>.
/// </summary>
internal sealed class HidppListeners : IDisposable
{
    private readonly ConcurrentDictionary<string, Endpoint> _endpoints = new(StringComparer.OrdinalIgnoreCase);
    private readonly IHidTransport _transport;
    private readonly Action<string, HidppNotification> _onNotification;
    private readonly Action<string> _onLost;
    private bool _disposed;

    /// <param name="transport">Opens the listening handles.</param>
    /// <param name="onNotification">Called with the endpoint's long-collection path, on a background thread.</param>
    /// <param name="onLost">Called with the path when an endpoint went away (unplugged; usually before PnP reports it).</param>
    public HidppListeners(IHidTransport transport, Action<string, HidppNotification> onNotification, Action<string> onLost)
    {
        _transport = transport;
        _onNotification = onNotification;
        _onLost = onLost;
    }

    /// <summary>Starts listening on new endpoints and stops on endpoints that are gone.</summary>
    /// <param name="endpoints">Long-collection path → short-collection path of the same interface.</param>
    public void Sync(IReadOnlyDictionary<string, string?> endpoints)
    {
        if (_disposed) return;
        foreach (var (longPath, shortPath) in endpoints)
        {
            if (_endpoints.ContainsKey(longPath)) continue;
            var endpoint = Endpoint.Start(longPath, shortPath, this);
            if (endpoint is not null && !_endpoints.TryAdd(longPath, endpoint)) endpoint.Dispose();
            else if (endpoint is not null) AppLog.Info("Logitech", $"Listening on {longPath}");
        }

        foreach (var gone in _endpoints.Keys.Where(k => !endpoints.ContainsKey(k)).ToList())
            Remove(gone);
    }

    private void Remove(string longPath)
    {
        if (_endpoints.TryRemove(longPath, out var endpoint)) endpoint.Dispose();
    }

    /// <summary>Removes only this endpoint: a late end of an old listener must not drop a reopened one.</summary>
    private void Remove(string longPath, Endpoint ended)
    {
        if (_endpoints.TryRemove(new KeyValuePair<string, Endpoint>(longPath, ended)))
        {
            ended.Dispose();
            if (!_disposed) _onLost(longPath);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var key in _endpoints.Keys.ToList()) Remove(key);
    }

    private sealed class Endpoint : IDisposable
    {
        private readonly List<IDisposable> _listeners = [];

        public static Endpoint? Start(string longPath, string? shortPath, HidppListeners owner)
        {
            var endpoint = new Endpoint();
            foreach (string? path in new[] { longPath, shortPath })
            {
                if (path is null) continue;
                var listener = owner._transport.Listen(path,
                    report => owner.Dispatch(longPath, report),
                    () => owner.Remove(longPath, endpoint)); // unplugged: the next read reopens it if it comes back
                if (listener is not null) endpoint._listeners.Add(listener);
            }
            if (endpoint._listeners.Count > 0) return endpoint;
            return null;
        }

        public void Dispose()
        {
            foreach (var listener in _listeners) listener.Dispose();
        }
    }

    private void Dispatch(string longPath, byte[] report)
    {
        if (_disposed || HidppNotification.Parse(report) is not { } notification) return;
        _onNotification(longPath, notification);
    }
}
