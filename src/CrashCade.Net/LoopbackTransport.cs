namespace CrashCade.Net;

/// <summary>
/// In-memory transport: no sockets, fully deterministic. Used by tests to run a host and several
/// players in one process. Every message is delivered (it behaves as if everything were reliable).
/// </summary>
public sealed class LoopbackServerTransport : IServerTransport
{
    private readonly Queue<Action> _inbox = new();
    private readonly Dictionary<int, LoopbackClientTransport> _clients = [];
    private int _nextId = 1;

    public event Action<int>? ClientConnected;
    public event Action<int>? ClientDisconnected;
    public event Action<int, byte[]>? Received;

    public LoopbackClientTransport CreateClient()
    {
        int id = _nextId++;
        var client = new LoopbackClientTransport(this, id);
        _clients[id] = client;
        _inbox.Enqueue(() => ClientConnected?.Invoke(id));
        return client;
    }

    public void Poll()
    {
        while (_inbox.TryDequeue(out Action? action)) action();
    }

    public void Send(int connection, byte[] data, int length, Delivery delivery)
    {
        if (_clients.TryGetValue(connection, out LoopbackClientTransport? client)) client.Deliver(data[..length]);
    }

    public void Disconnect(int connection)
    {
        if (!_clients.Remove(connection, out LoopbackClientTransport? client)) return;
        client.ServerClosed("Frakoblet av hosten.");
        _inbox.Enqueue(() => ClientDisconnected?.Invoke(connection));
    }

    public void Dispose()
    {
        foreach (LoopbackClientTransport client in _clients.Values) client.ServerClosed("Hosten avsluttet spillet.");
        _clients.Clear();
    }

    internal void FromClient(int id, byte[] data)
    {
        if (_clients.ContainsKey(id)) _inbox.Enqueue(() => Received?.Invoke(id, data));
    }

    internal void ClientClosed(int id)
    {
        if (_clients.Remove(id)) _inbox.Enqueue(() => ClientDisconnected?.Invoke(id));
    }
}

public sealed class LoopbackClientTransport : IClientTransport
{
    private readonly LoopbackServerTransport _server;
    private readonly int _id;
    private readonly Queue<Action> _inbox = new();
    private bool _open = true;

    internal LoopbackClientTransport(LoopbackServerTransport server, int id)
    {
        _server = server;
        _id = id;
        _inbox.Enqueue(() => Connected?.Invoke());
    }

    public event Action? Connected;
    public event Action<string>? Disconnected;
    public event Action<byte[]>? Received;

    public void Poll()
    {
        while (_inbox.TryDequeue(out Action? action)) action();
    }

    public void Send(byte[] data, int length, Delivery delivery)
    {
        if (_open) _server.FromClient(_id, data[..length]);
    }

    public void Dispose()
    {
        if (!_open) return;
        _open = false;
        _server.ClientClosed(_id);
    }

    internal void Deliver(byte[] data)
    {
        if (_open) _inbox.Enqueue(() => Received?.Invoke(data));
    }

    internal void ServerClosed(string reason)
    {
        if (!_open) return;
        _open = false;
        _inbox.Enqueue(() => Disconnected?.Invoke(reason));
    }
}
