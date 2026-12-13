using System;
using System.Threading.Tasks;
using Godot;

namespace NightArtillery.Net;

/// <summary>
/// Asks the home router to forward the game port (UPnP), so friends can reach the host from the internet.
/// Discovery takes a few seconds, so it runs on a worker thread; read <see cref="State"/> from the UI.
/// </summary>
public sealed class PortMapper
{
    public enum Status { Idle, Working, Open, Failed }

    public Status State { get; private set; } = Status.Idle;
    /// <summary>The router's public address when the port is open.</summary>
    public string? ExternalAddress { get; private set; }
    public int Port { get; private set; }

    /// <summary>The router drops the mapping by itself after this long, in case the game dies without closing it.</summary>
    private const int LeaseSeconds = 3600;

    private Upnp? _upnp;
    private System.Threading.Timer? _renew;
    private Task _work = Task.CompletedTask;
    private int _generation;

    public void Open(int port)
    {
        Release();
        Port = port;
        State = Status.Working;
        int gen = ++_generation;
        var u = new Upnp(); // Godot objects are created on the main thread
        var work = Task.Run(() =>
        {
            string? external = null;
            bool ok = false;
            try
            {
                if (u.Discover(2000, 2, "InternetGatewayDevice") == (int)Upnp.UpnpResult.Success
                    && u.GetGateway() is { } gw && gw.IsValidGateway()
                    && Map(u, port))
                {
                    ok = true;
                    external = u.QueryExternalAddress();
                }
            }
            catch (Exception e)
            {
                GD.PushWarning($"UPnP: {e.Message}");
            }
            lock (this)
            {
                if (gen != _generation)
                {
                    if (ok) u.DeletePortMapping(port, "UDP");
                    return;
                }
                _upnp = ok ? u : null;
                if (ok) _renew = new System.Threading.Timer(_ => Renew(u, port), null, LeaseSeconds * 500, LeaseSeconds * 500);
                ExternalAddress = string.IsNullOrEmpty(external) ? null : external;
                State = ok ? Status.Open : Status.Failed;
            }
            GD.Print(ok ? $"UPnP: UDP {port} is open, public address {external}" : $"UPnP: the router did not open UDP {port}");
        });
        _work = Task.WhenAll(_work, work);
    }

    private static bool Map(Upnp u, int port) =>
        u.AddPortMapping(port, port, "Night Artillery", "UDP", LeaseSeconds) == (int)Upnp.UpnpResult.Success
        // Some routers accept only permanent mappings
        || u.AddPortMapping(port, port, "Night Artillery", "UDP", 0) == (int)Upnp.UpnpResult.Success;

    private void Renew(Upnp u, int port)
    {
        lock (this)
        {
            if (_upnp == u && !Map(u, port)) GD.PushWarning($"UPnP: could not renew UDP {port}");
        }
    }

    /// <summary>On quitting: gives the router a moment to close the port before the process ends.</summary>
    public void WaitClosed() => _work.Wait(TimeSpan.FromSeconds(2));

    public void Release()
    {
        lock (this)
        {
            _generation++;
            _renew?.Dispose();
            _renew = null;
            if (_upnp != null)
            {
                var u = _upnp;
                int port = Port;
                _upnp = null;
                _work = Task.WhenAll(_work, Task.Run(() => u.DeletePortMapping(port, "UDP")));
            }
            State = Status.Idle;
            ExternalAddress = null;
        }
    }
}
