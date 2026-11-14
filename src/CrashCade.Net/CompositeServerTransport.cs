namespace CrashCade.Net;

/// <summary>
/// Listens on several transports at once, e.g. Steam for friends, direct UDP as a fallback, and an in-memory
/// loopback for the host's own player. Connection ids are remapped so they stay unique across transports.
/// </summary>
public sealed class CompositeServerTransport : IServerTransport
{
    private readonly IServerTransport[] _parts;
    private readonly Dictionary<(int Part, int Local), int> _toGlobal = [];
    private readonly Dictionary<int, (int Part, int Local)> _toLocal = [];
    private int _nextId = 1;

    public CompositeServerTransport(params IServerTransport[] parts)
    {
        _parts = parts;
        for (int i = 0; i < parts.Length; i++)
        {
            int part = i;
            parts[i].ClientConnected += local =>
            {
                int id = _nextId++;
                _toGlobal[(part, local)] = id;
                _toLocal[id] = (part, local);
                ClientConnected?.Invoke(id);
            };
            parts[i].ClientDisconnected += local =>
            {
                if (!_toGlobal.Remove((part, local), out int id)) return;
                _toLocal.Remove(id);
                ClientDisconnected?.Invoke(id);
            };
            parts[i].Received += (local, data) =>
            {
                if (_toGlobal.TryGetValue((part, local), out int id)) Received?.Invoke(id, data);
            };
        }
    }

    public event Action<int>? ClientConnected;
    public event Action<int>? ClientDisconnected;
    public event Action<int, byte[]>? Received;

    public void Poll()
    {
        foreach (IServerTransport part in _parts) part.Poll();
    }

    public void Send(int connection, byte[] data, int length, Delivery delivery)
    {
        if (_toLocal.TryGetValue(connection, out var target)) _parts[target.Part].Send(target.Local, data, length, delivery);
    }

    public void Disconnect(int connection)
    {
        if (_toLocal.TryGetValue(connection, out var target)) _parts[target.Part].Disconnect(target.Local);
    }

    public void Dispose()
    {
        foreach (IServerTransport part in _parts) part.Dispose();
    }
}
