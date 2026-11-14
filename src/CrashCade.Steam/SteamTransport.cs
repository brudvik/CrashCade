using System.Runtime.InteropServices;
using CrashCade.Net;
using Steamworks;

namespace CrashCade.Steam;

/// <summary>
/// Host side over Steam Networking Sockets. Connections go through Valve's relay network, so it works
/// behind any router or CGNAT, and players never see each other's IP addresses.
/// </summary>
public sealed class SteamServerTransport : IServerTransport
{
    private readonly HSteamListenSocket _listenSocket;
    private readonly HSteamNetPollGroup _pollGroup;
    private readonly Callback<SteamNetConnectionStatusChangedCallback_t> _statusChanged;
    private readonly Dictionary<uint, HSteamNetConnection> _connections = [];
    private readonly Queue<Action> _events = new();
    private readonly IntPtr[] _messages = new IntPtr[128];
    private readonly int _maxConnections;

    public SteamServerTransport(int maxConnections = Protocol.MaxPlayers)
    {
        _maxConnections = maxConnections;
        _statusChanged = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatusChanged);
        _listenSocket = SteamNetworkingSockets.CreateListenSocketP2P(0, 0, null);
        _pollGroup = SteamNetworkingSockets.CreatePollGroup();
    }

    public event Action<int>? ClientConnected;
    public event Action<int>? ClientDisconnected;
    public event Action<int, byte[]>? Received;

    public void Poll()
    {
        while (_events.TryDequeue(out Action? action)) action();

        int count;
        while ((count = SteamNetworkingSockets.ReceiveMessagesOnPollGroup(_pollGroup, _messages, _messages.Length)) > 0)
        {
            for (int i = 0; i < count; i++)
            {
                byte[] data = SteamMessages.Take(_messages[i], out HSteamNetConnection connection);
                if (_connections.ContainsKey(connection.m_HSteamNetConnection)) Received?.Invoke((int)connection.m_HSteamNetConnection, data);
            }
        }
    }

    public void Send(int connection, byte[] data, int length, Delivery delivery)
    {
        if (_connections.TryGetValue((uint)connection, out HSteamNetConnection handle)) SteamMessages.Send(handle, data, length, delivery);
    }

    public void Disconnect(int connection)
    {
        if (!_connections.Remove((uint)connection, out HSteamNetConnection handle)) return;
        SteamNetworkingSockets.CloseConnection(handle, 0, "Disconnected by host", true);
        _events.Enqueue(() => ClientDisconnected?.Invoke(connection));
    }

    public void Dispose()
    {
        // After SteamAPI.Shutdown the handles are gone already, and touching them throws.
        if (SteamService.IsAvailable)
        {
            foreach (HSteamNetConnection handle in _connections.Values) SteamNetworkingSockets.CloseConnection(handle, 0, "Host closed the game", true);
            SteamNetworkingSockets.CloseListenSocket(_listenSocket);
            SteamNetworkingSockets.DestroyPollGroup(_pollGroup);
        }

        _connections.Clear();
        _statusChanged.Dispose();
    }

    private void OnStatusChanged(SteamNetConnectionStatusChangedCallback_t e)
    {
        if (e.m_info.m_hListenSocket.m_HSteamListenSocket != _listenSocket.m_HSteamListenSocket) return;
        uint id = e.m_hConn.m_HSteamNetConnection;

        switch (e.m_info.m_eState)
        {
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting:
                if (_connections.Count >= _maxConnections)
                {
                    SteamNetworkingSockets.CloseConnection(e.m_hConn, 0, "Server full", false);
                }
                else if (SteamNetworkingSockets.AcceptConnection(e.m_hConn) == EResult.k_EResultOK)
                {
                    SteamNetworkingSockets.SetConnectionPollGroup(e.m_hConn, _pollGroup);
                }

                break;

            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
                _connections[id] = e.m_hConn;
                _events.Enqueue(() => ClientConnected?.Invoke((int)id));
                break;

            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                SteamNetworkingSockets.CloseConnection(e.m_hConn, 0, null, false);
                if (_connections.Remove(id)) _events.Enqueue(() => ClientDisconnected?.Invoke((int)id));
                break;
        }
    }
}

/// <summary>Player side over Steam: connects to the host's Steam account through the relay network.</summary>
public sealed class SteamClientTransport : IClientTransport
{
    private readonly HSteamNetConnection _connection;
    private readonly Callback<SteamNetConnectionStatusChangedCallback_t> _statusChanged;
    private readonly Queue<Action> _events = new();
    private readonly IntPtr[] _messages = new IntPtr[128];
    private bool _open = true;

    public SteamClientTransport(CSteamID host)
    {
        _statusChanged = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatusChanged);
        var identity = new SteamNetworkingIdentity();
        identity.SetSteamID(host);
        _connection = SteamNetworkingSockets.ConnectP2P(ref identity, 0, 0, null);
    }

    public event Action? Connected;
    public event Action<string>? Disconnected;
    public event Action<byte[]>? Received;

    public void Poll()
    {
        while (_events.TryDequeue(out Action? action)) action();
        if (!_open) return;

        int count;
        while ((count = SteamNetworkingSockets.ReceiveMessagesOnConnection(_connection, _messages, _messages.Length)) > 0)
        {
            for (int i = 0; i < count; i++) Received?.Invoke(SteamMessages.Take(_messages[i], out _));
        }
    }

    public void Send(byte[] data, int length, Delivery delivery)
    {
        if (_open) SteamMessages.Send(_connection, data, length, delivery);
    }

    public void Dispose()
    {
        if (_open && SteamService.IsAvailable) SteamNetworkingSockets.CloseConnection(_connection, 0, "Player left", true);
        _open = false;
        _statusChanged.Dispose();
    }

    private void OnStatusChanged(SteamNetConnectionStatusChangedCallback_t e)
    {
        if (e.m_hConn.m_HSteamNetConnection != _connection.m_HSteamNetConnection) return;

        switch (e.m_info.m_eState)
        {
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
                _events.Enqueue(() => Connected?.Invoke());
                break;

            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
            case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                bool byPeer = e.m_info.m_eState == ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer;
                string detail = e.m_info.m_szEndDebug;
                SteamNetworkingSockets.CloseConnection(e.m_hConn, 0, null, false);
                _open = false;
                _events.Enqueue(() => Disconnected?.Invoke(byPeer
                    ? "Hosten avsluttet spillet."
                    : $"Mistet forbindelsen via Steam ({detail})."));
                break;
        }
    }
}

internal static class SteamMessages
{
    public static unsafe void Send(HSteamNetConnection connection, byte[] data, int length, Delivery delivery)
    {
        int flags = delivery == Delivery.Reliable
            ? Constants.k_nSteamNetworkingSend_ReliableNoNagle
            : Constants.k_nSteamNetworkingSend_UnreliableNoNagle;
        fixed (byte* p = data)
        {
            SteamNetworkingSockets.SendMessageToConnection(connection, (IntPtr)p, (uint)length, flags, out _);
        }
    }

    /// <summary>Copies a received message out of Steam's buffer and releases it.</summary>
    public static byte[] Take(IntPtr message, out HSteamNetConnection connection)
    {
        SteamNetworkingMessage_t m = SteamNetworkingMessage_t.FromIntPtr(message);
        var data = new byte[m.m_cbSize];
        Marshal.Copy(m.m_pData, data, 0, m.m_cbSize);
        connection = m.m_conn;
        SteamNetworkingMessage_t.Release(message);
        return data;
    }
}
