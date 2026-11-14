using CrashCade.Net;
using Steamworks;

namespace CrashCade.Steam;

/// <summary>
/// Steam lobbies as a meeting point, so nobody has to run a server for matchmaking. The host creates a lobby
/// tagged with a short room code; others find it by code, or join from a Steam invite / the friends list.
/// The lobby only says who the host is. The game itself then connects to the host over Steam networking.
/// All results arrive on the main thread during <see cref="SteamService.RunCallbacks"/>.
/// </summary>
public sealed class SteamLobbyService : IDisposable
{
    private const string GameKey = "crashcade";
    private const string CodeKey = "crashcade_code";
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O or 1/I mix-ups
    public const int CodeLength = 5;

    private readonly CallResult<LobbyCreated_t> _created;
    private readonly CallResult<LobbyMatchList_t> _matchList;
    private readonly CallResult<LobbyEnter_t> _entered;
    private readonly Callback<GameLobbyJoinRequested_t> _joinRequested;

    private Action<string>? _onCreated;
    private Action<CSteamID>? _onFound;
    private Action<CSteamID>? _onJoined;
    private Action<string>? _onError;

    public SteamLobbyService()
    {
        _created = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
        _matchList = CallResult<LobbyMatchList_t>.Create(OnLobbyMatchList);
        _entered = CallResult<LobbyEnter_t>.Create(OnLobbyEntered);
        _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(e => JoinRequested?.Invoke(e.m_steamIDLobby));
    }

    /// <summary>A friend invited us, or we clicked "Join game" in the Steam friends list.</summary>
    public event Action<CSteamID>? JoinRequested;

    public CSteamID? CurrentLobby { get; private set; }
    public string? RoomCode { get; private set; }

    public static bool LooksLikeRoomCode(string text) =>
        text.Length == CodeLength && text.All(c => char.IsAsciiLetterOrDigit(c));

    /// <summary>Creates a lobby with a fresh room code. <paramref name="onCreated"/> receives the code.</summary>
    public void Host(Action<string> onCreated, Action<string> onError)
    {
        Leave();
        _onCreated = onCreated;
        _onError = onError;
        _created.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePublic, Protocol.MaxPlayers));
    }

    /// <summary>Finds the lobby with this room code, joins it, and reports the host's Steam id.</summary>
    public void JoinByCode(string code, Action<CSteamID> onJoined, Action<string> onError)
    {
        Leave();
        _onError = onError;
        _onFound = lobby => Join(lobby, onJoined, onError);

        SteamMatchmaking.AddRequestLobbyListStringFilter(GameKey, Protocol.Version.ToString(), ELobbyComparison.k_ELobbyComparisonEqual);
        SteamMatchmaking.AddRequestLobbyListStringFilter(CodeKey, code.ToUpperInvariant(), ELobbyComparison.k_ELobbyComparisonEqual);
        SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
        SteamMatchmaking.AddRequestLobbyListResultCountFilter(1);
        _matchList.Set(SteamMatchmaking.RequestLobbyList());
    }

    /// <summary>Joins a known lobby (from an invite) and reports the host's Steam id.</summary>
    public void Join(CSteamID lobby, Action<CSteamID> onJoined, Action<string> onError)
    {
        _onJoined = onJoined;
        _onError = onError;
        _entered.Set(SteamMatchmaking.JoinLobby(lobby));
    }

    /// <summary>Opens Steam's invite dialog. Needs the Steam overlay, which only works when Steam launched the game.</summary>
    public void InviteFriends()
    {
        if (CurrentLobby is { } lobby) SteamFriends.ActivateGameOverlayInviteDialog(lobby);
    }

    public void Leave()
    {
        if (CurrentLobby is { } lobby) SteamMatchmaking.LeaveLobby(lobby);
        CurrentLobby = null;
        RoomCode = null;
    }

    public void Dispose()
    {
        Leave();
        _created.Dispose();
        _matchList.Dispose();
        _entered.Dispose();
        _joinRequested.Dispose();
    }

    private void OnLobbyCreated(LobbyCreated_t e, bool ioFailure)
    {
        if (ioFailure || e.m_eResult != EResult.k_EResultOK)
        {
            _onError?.Invoke($"Kunne ikke lage Steam-lobby ({e.m_eResult}).");
            return;
        }

        var lobby = new CSteamID(e.m_ulSteamIDLobby);
        string code = new(Enumerable.Range(0, CodeLength).Select(_ => CodeAlphabet[Random.Shared.Next(CodeAlphabet.Length)]).ToArray());
        SteamMatchmaking.SetLobbyData(lobby, GameKey, Protocol.Version.ToString());
        SteamMatchmaking.SetLobbyData(lobby, CodeKey, code);
        CurrentLobby = lobby;
        RoomCode = code;
        _onCreated?.Invoke(code);
    }

    private void OnLobbyMatchList(LobbyMatchList_t e, bool ioFailure)
    {
        if (ioFailure || e.m_nLobbiesMatching == 0)
        {
            _onError?.Invoke("Fant ingen rom med den koden. Sjekk koden, og at hosten har samme versjon av spillet.");
            return;
        }

        _onFound?.Invoke(SteamMatchmaking.GetLobbyByIndex(0));
    }

    private void OnLobbyEntered(LobbyEnter_t e, bool ioFailure)
    {
        // 1 = k_EChatRoomEnterResponseSuccess
        if (ioFailure || e.m_EChatRoomEnterResponse != 1)
        {
            _onError?.Invoke("Kom ikke inn i rommet (fullt eller stengt).");
            return;
        }

        var lobby = new CSteamID(e.m_ulSteamIDLobby);
        CurrentLobby = lobby;
        RoomCode = SteamMatchmaking.GetLobbyData(lobby, CodeKey);
        _onJoined?.Invoke(SteamMatchmaking.GetLobbyOwner(lobby));
    }
}
