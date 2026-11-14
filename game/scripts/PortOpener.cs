using Godot;

namespace CrashCade.Game;

/// <summary>
/// Best effort: asks the router (UPnP) to forward the host's UDP port so friends outside the local network
/// can join by IP. Many routers allow it, some don't, and it never helps behind CGNAT; Steam will cover those.
/// Runs in the background because discovery takes a couple of seconds.
/// </summary>
public sealed class PortOpener : IDisposable
{
    private readonly int _port;
    private Upnp? _upnp;
    private volatile string _status = "Prøver å åpne porten i ruteren (UPnP) …";

    public PortOpener(int port)
    {
        _port = port;
        Task.Run(Open);
    }

    public string Status => _status;

    public void Dispose()
    {
        Upnp? upnp = _upnp;
        _upnp = null;
        if (upnp != null) Task.Run(() => upnp.DeletePortMapping(_port, "UDP"));
    }

    private void Open()
    {
        try
        {
            var upnp = new Upnp();
            if (upnp.Discover() != (int)Upnp.UpnpResult.Success || upnp.GetGateway() is not { } gateway || !gateway.IsValidGateway())
            {
                _status = "Ruteren støtter ikke UPnP. Venner utenfor ditt nettverk når deg bare med portvideresending (Steam kommer).";
                return;
            }

            if (upnp.AddPortMapping(_port, _port, "CrashCade", "UDP") != (int)Upnp.UpnpResult.Success)
            {
                _status = "Ruteren nektet å åpne porten (UPnP). Venner utenfor ditt nettverk når deg ikke ennå.";
                return;
            }

            _upnp = upnp;
            _status = $"Port {_port} er åpnet. Venner over internett kan bli med på {upnp.QueryExternalAddress()}";
        }
        catch (Exception e)
        {
            _status = $"UPnP feilet: {e.Message}";
        }
    }

    /// <summary>This machine's addresses on the local network, for friends on the same Wi-Fi.</summary>
    public static IEnumerable<string> LocalAddresses() => IP.GetLocalAddresses()
        .Where(a => a.StartsWith("192.168.") || a.StartsWith("10.") || (a.StartsWith("172.") && IsPrivate172(a)));

    private static bool IsPrivate172(string address) =>
        int.TryParse(address.Split('.')[1], out int second) && second is >= 16 and <= 31;
}
