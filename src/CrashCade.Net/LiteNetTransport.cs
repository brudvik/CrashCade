using LiteNetLib;

namespace CrashCade.Net;

/// <summary>Direct UDP via LiteNetLib. Works on a LAN, or over the internet when the host's port is reachable.</summary>
public sealed class LiteNetServerTransport : IServerTransport
{
    public const string ConnectionKey = "CrashCade";

    private readonly EventBasedNetListener _listener = new();
    private readonly NetManager _manager;
    private readonly Dictionary<int, NetPeer> _peers = [];

    public LiteNetServerTransport(int port, int maxConnections = Protocol.MaxPlayers)
    {
        _manager = new NetManager(_listener) { UpdateTime = LiteNet.UpdateTimeMs };
        _listener.ConnectionRequestEvent += request =>
        {
            if (_manager.ConnectedPeersCount < maxConnections) request.AcceptIfKey(ConnectionKey);
            else request.Reject();
        };
        _listener.PeerConnectedEvent += peer =>
        {
            _peers[peer.Id] = peer;
            ClientConnected?.Invoke(peer.Id);
        };
        _listener.PeerDisconnectedEvent += (peer, _) =>
        {
            if (_peers.Remove(peer.Id)) ClientDisconnected?.Invoke(peer.Id);
        };
        _listener.NetworkReceiveEvent += (peer, reader, _, _) =>
        {
            byte[] data = reader.GetRemainingBytes();
            reader.Recycle();
            Received?.Invoke(peer.Id, data);
        };

        if (!_manager.Start(port))
        {
            throw new InvalidOperationException($"Kunne ikke lytte på UDP-port {port}. Er den i bruk av et annet program?");
        }
    }

    public event Action<int>? ClientConnected;
    public event Action<int>? ClientDisconnected;
    public event Action<int, byte[]>? Received;

    public int Port => _manager.LocalPort;

    public void Poll() => _manager.PollEvents();

    public void Send(int connection, byte[] data, int length, Delivery delivery)
    {
        if (_peers.TryGetValue(connection, out NetPeer? peer)) peer.Send(data, 0, length, LiteNet.Map(delivery));
    }

    public void Disconnect(int connection)
    {
        if (_peers.TryGetValue(connection, out NetPeer? peer)) _manager.DisconnectPeer(peer);
    }

    public void Dispose() => _manager.Stop();
}

public sealed class LiteNetClientTransport : IClientTransport
{
    private readonly EventBasedNetListener _listener = new();
    private readonly NetManager _manager;
    private NetPeer? _server;

    public LiteNetClientTransport(string host, int port)
    {
        _manager = new NetManager(_listener) { UpdateTime = LiteNet.UpdateTimeMs };
        _listener.PeerConnectedEvent += peer =>
        {
            _server = peer;
            Connected?.Invoke();
        };
        _listener.PeerDisconnectedEvent += (_, info) =>
        {
            _server = null;
            Disconnected?.Invoke(LiteNet.Describe(info.Reason));
        };
        _listener.NetworkReceiveEvent += (_, reader, _, _) =>
        {
            byte[] data = reader.GetRemainingBytes();
            reader.Recycle();
            Received?.Invoke(data);
        };

        _manager.Start();
        _manager.Connect(host, port, LiteNetServerTransport.ConnectionKey);
    }

    public event Action? Connected;
    public event Action<string>? Disconnected;
    public event Action<byte[]>? Received;

    public void Poll() => _manager.PollEvents();

    public void Send(byte[] data, int length, Delivery delivery) => _server?.Send(data, 0, length, LiteNet.Map(delivery));

    public void Dispose() => _manager.Stop();
}

internal static class LiteNet
{
    /// <summary>How often LiteNetLib flushes outgoing packets. The default 15 ms makes arrival times uneven.</summary>
    public const int UpdateTimeMs = 5;

    public static DeliveryMethod Map(Delivery delivery) =>
        delivery == Delivery.Reliable ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Sequenced;

    public static string Describe(DisconnectReason reason) => reason switch
    {
        DisconnectReason.ConnectionFailed => "Fikk ikke kontakt med hosten. Sjekk adressen, og at porten er åpen.",
        DisconnectReason.Timeout => "Mistet forbindelsen til hosten (tidsavbrudd).",
        DisconnectReason.ConnectionRejected => "Hosten avviste tilkoblingen (fullt, eller annen versjon av spillet).",
        DisconnectReason.RemoteConnectionClose => "Hosten avsluttet spillet.",
        DisconnectReason.DisconnectPeerCalled => "Frakoblet.",
        _ => $"Frakoblet ({reason}).",
    };
}
