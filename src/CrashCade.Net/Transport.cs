namespace CrashCade.Net;

public enum Delivery
{
    /// <summary>Arrives, in order. Lobby, race start, ready flags.</summary>
    Reliable,

    /// <summary>May be dropped; stale packets are discarded. Car positions and snapshots.</summary>
    Unreliable,
}

/// <summary>
/// The host side of a connection-oriented message transport. Implemented by LiteNetLib (direct IP),
/// an in-memory loopback for tests, and later Steam networking. Events fire only from <see cref="Poll"/>.
/// </summary>
public interface IServerTransport : IDisposable
{
    event Action<int>? ClientConnected;
    event Action<int>? ClientDisconnected;
    event Action<int, byte[]>? Received;

    void Poll();
    void Send(int connection, byte[] data, int length, Delivery delivery);
    void Disconnect(int connection);
}

/// <summary>The player side of the transport. Events fire only from <see cref="Poll"/>.</summary>
public interface IClientTransport : IDisposable
{
    event Action? Connected;
    event Action<string>? Disconnected;
    event Action<byte[]>? Received;

    void Poll();
    void Send(byte[] data, int length, Delivery delivery);
}
