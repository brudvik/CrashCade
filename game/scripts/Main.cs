using CrashCade.Net;
using CrashCade.Sim;
using CrashCade.Steam;
using Godot;
using Steamworks;

namespace CrashCade.Game;

/// <summary>
/// The whole game: main menu, lobby and race screen on top of one 3D scene.
/// A session (<see cref="OfflineSession"/> or <see cref="RaceClient"/>) runs in fixed 60 Hz ticks in
/// <see cref="_PhysicsProcess"/>; when hosting, the <see cref="RaceServer"/> ticks right before it.
///
/// Command-line shortcuts for testing (after <c>--</c>): <c>--offline</c>, <c>--host</c>,
/// <c>--join ADDRESS_OR_ROOM_CODE</c>, <c>--name NAME</c>, <c>--ready</c>, <c>--autopilot</c>, <c>--no-steam</c>,
/// <c>--screenshots DIR</c> (saves a screenshot every 3 seconds of real time).
/// </summary>
public partial class Main : Node3D
{
    private readonly ClientSettings _settings = ClientSettings.Load();
    private readonly string[] _args = OS.GetCmdlineUserArgs();

    private CarParams _tuningParams = null!;
    private Track _menuTrack = null!;
    private RaceVisuals _visuals = null!;
    private FollowCamera _camera = null!;
    private Hud _hud = null!;
    private TuningPanel _tuning = null!;
    private MainMenu _menu = null!;
    private LobbyPanel _lobby = null!;

    private IRaceSession? _session;
    private RaceServer? _server;
    private RaceClient? _client;
    private PortOpener? _ports;
    private LoopbackServerTransport? _hostLoopback;
    private SteamLobbyService? _steamLobby;
    private string? _steamNote;
    private bool _steamJoinPending;
    private bool _autopilot;
    private bool _autoReady;
    private float _menuCameraDistance;
    private string? _screenshotDir;
    private float _screenshotTimer;
    private int _screenshotIndex;

    public override void _Ready()
    {
        GameInput.RegisterActions();
        _tuningParams = TuningStore.Load();
        _menuTrack = TrackLayouts.Toybox();
        _autopilot = HasArg("--autopilot");
        _autoReady = HasArg("--ready");

        AddChild(CreateEnvironment());
        AddChild(CreateSun());
        AddChild(TrackBuilder.Build(_menuTrack));

        _visuals = new RaceVisuals { Name = "Cars" };
        AddChild(_visuals);

        _camera = new FollowCamera { Name = "Camera" };
        AddChild(_camera);
        _camera.Current = true;
        _camera.Snap(_menuTrack.SampleAt(0f).Position.ToGodot());

        _hud = new Hud { Name = "Hud", Visible = false };
        AddChild(_hud);

        _tuning = new TuningPanel { Name = "Tuning" };
        AddChild(_tuning);
        _tuning.Setup(_tuningParams);

        InitSteam();
        if (ArgValue("--name") is { } name) _settings.Name = name;
        else if (_settings.Name.Length == 0 && SteamService.IsAvailable) _settings.Name = SteamService.PersonaName;

        _menu = new MainMenu { Name = "Menu" };
        AddChild(_menu);
        _menu.Setup(_settings);
        _menu.OfflineRequested += StartOffline;
        _menu.HostRequested += StartHost;
        _menu.JoinRequested += () => StartJoin(_menu.Address);
        _menu.SetSteamStatus(SteamService.IsAvailable
            ? $"Steam: innlogget som {SteamService.PersonaName}. Romkoder og invitasjoner er på."
            : $"Uten Steam: bare direkte IP. {SteamService.Error}");

        _lobby = new LobbyPanel { Name = "Lobby", Visible = false };
        AddChild(_lobby);
        _lobby.Setup();
        _lobby.ReadyToggled += ToggleReady;
        _lobby.FillBotsToggled += fill => _client?.SetFillWithBots(fill);
        _lobby.LeaveRequested += () => Leave(null);
        _lobby.CopyCodeRequested += () =>
        {
            if (_steamLobby?.RoomCode is { } code) DisplayServer.ClipboardSet(code);
        };
        _lobby.InviteRequested += () => _steamLobby?.InviteFriends();

        _screenshotDir = ArgValue("--screenshots");
        if (HasArg("--offline") || (_autopilot && !HasArg("--host") && ArgValue("--join") == null)) StartOffline();
        else if (HasArg("--host")) StartHost();
        else if (ArgValue("--join") is { } address) StartJoin(address);
        else if (ConnectLobbyArg() is { } lobby) JoinSteamLobby(lobby);
    }

    public override void _PhysicsProcess(double delta)
    {
        SteamService.RunCallbacks();
        _server?.Tick();

        if (_session == null) return;

        CarInput input = _autopilot && _session.LocalCar is { } car && _session.Track is { } track
            ? AutoPilot.Drive(car.State, track, car.TrackHint)
            : GameInput.Read();
        _session.Tick(input, Input.IsActionJustPressed(GameInput.ResetCar));

        if (_client is { Status: ClientStatus.Disconnected } client)
        {
            Leave(client.DisconnectReason ?? "Mistet forbindelsen.");
            return;
        }

        if (_autoReady && _client is { PlayerId: not 0, LocalReady: false } && (_client.LocalCar == null || _client.View?.Phase == RacePhase.Finished))
        {
            _client.SetReady(true);
        }

        if (Input.IsActionJustPressed(GameInput.Confirm))
        {
            if (_session.View?.Phase == RacePhase.Finished) _session.RequestRematch();
            else if (_session.LocalCar == null) ToggleReady();
        }

        if (_session.LocalCar is { } local && (local.State.Events & (CarEvents.WallHit | CarEvents.CarHit)) != 0 && local.State.ImpactSpeed > 4f)
        {
            _camera.AddShake(local.State.ImpactSpeed / 25f);
        }
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed("ui_cancel"))
        {
            if (_session != null) Leave(null);
            else GetTree().Quit();
            return;
        }

        if (Input.IsActionJustPressed(GameInput.ToggleTuning)) ToggleTuning();
        SaveScreenshotIfDue((float)delta);

        bool inRace = _session?.LocalCar != null && _session.View != null;
        _menu.Visible = _session == null;
        _lobby.Visible = _session != null && !inRace;
        _hud.Visible = inRace;

        if (inRace)
        {
            UpdateRace((float)delta);
        }
        else
        {
            if (_lobby.Visible && _client != null) _lobby.UpdateFrom(_client, HostInfo(), _steamLobby?.RoomCode, _server != null && _steamLobby?.CurrentLobby != null);
            DriftMenuCamera((float)delta);
        }
    }

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest && what != NotificationPredelete) return;
        CloseSession();
        _steamLobby?.Dispose();
        _steamLobby = null;
        SteamService.Shutdown();
    }

    private void UpdateRace(float delta)
    {
        IRaceSession session = _session!;
        RaceCar local = session.LocalCar!;

        if (_visuals.Sync(session)) _camera.Snap(local.State.Position.ToGodot());

        float alpha = (float)Engine.GetPhysicsInterpolationFraction();
        _visuals.UpdateCars(session, alpha, delta);
        _camera.Follow(_visuals.PositionOf(local), local.State.Velocity.ToGodot(), delta);
        _hud.UpdateFrom(session.View!, local, session.RematchHint);
    }

    private void SaveScreenshotIfDue(float delta)
    {
        if (_screenshotDir == null) return;
        _screenshotTimer += delta;
        if (_screenshotTimer < 3f) return;
        _screenshotTimer = 0f;
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_screenshotDir, $"shot_{_screenshotIndex++:000}.png"));
    }

    private void DriftMenuCamera(float delta)
    {
        _visuals.Clear();
        _menuCameraDistance += 14f * delta;
        (System.Numerics.Vector2 position, System.Numerics.Vector2 tangent) = _menuTrack.SampleAt(_menuCameraDistance);
        _camera.Follow(position.ToGodot(), (tangent * 14f).ToGodot(), delta);
    }

    private void StartOffline()
    {
        RememberName();
        _session = new OfflineSession(PlayerName(), _tuningParams);
    }

    /// <summary>
    /// Hosts on every transport available: Steam (room code + invites) and direct UDP. The host's own player
    /// joins through an in-memory loopback.
    /// </summary>
    private void StartHost()
    {
        RememberName();
        _hostLoopback = new LoopbackServerTransport();
        var transports = new List<IServerTransport> { _hostLoopback };
        string? ipNote = null;

        try
        {
            transports.Add(new LiteNetServerTransport(Protocol.DefaultPort));
            _ports = new PortOpener(Protocol.DefaultPort);
        }
        catch (Exception e)
        {
            ipNote = $"Direkte IP er av: {e.Message}";
        }

        _steamNote = ipNote;
        if (SteamService.IsAvailable && _steamLobby != null)
        {
            transports.Add(new SteamServerTransport());
            _steamNote = JoinLines(ipNote, "Lager Steam-rom …");
            _steamLobby.Host(code =>
            {
                _steamNote = ipNote;
                GD.Print($"[CrashCade] Romkode: {code}");
            }, error => _steamNote = JoinLines(ipNote, error));
        }

        _server = new RaceServer(new CompositeServerTransport(transports.ToArray()), new ServerOptions { CarParams = _tuningParams });
        _client = new RaceClient(_hostLoopback.CreateClient(), PlayerName());
        _session = _client;
        _menu.SetStatus("");
    }

    private static string JoinLines(string? first, string second) => first == null ? second : $"{first}\n{second}";

    private void StartJoin(string address)
    {
        RememberName();
        address = address.Trim();
        if (SteamLobbyService.LooksLikeRoomCode(address))
        {
            JoinByRoomCode(address);
            return;
        }

        if (!TryParseAddress(address, out string host, out int port))
        {
            _menu.SetStatus("Skriv adressen som 192.168.1.20 eller 192.168.1.20:7777.");
            return;
        }

        _settings.Address = address;
        _settings.Save();
        Connect(host, port);
    }

    private void JoinByRoomCode(string code)
    {
        if (!SteamService.IsAvailable || _steamLobby == null)
        {
            _menu.SetStatus($"Romkoder krever Steam. {SteamService.Error}");
            return;
        }

        if (_steamJoinPending) return;
        _steamJoinPending = true;
        _settings.Address = code.ToUpperInvariant();
        _settings.Save();
        _menu.SetStatus($"Leter etter rom {code.ToUpperInvariant()} …");
        _steamLobby.JoinByCode(code, ConnectSteam, SteamJoinFailed);
    }

    /// <summary>From a Steam invite or "Join game" in the friends list.</summary>
    private void JoinSteamLobby(CSteamID lobby)
    {
        if (_session != null || _steamLobby == null || _steamJoinPending) return;
        _steamJoinPending = true;
        _menu.SetStatus("Blir med i rommet via Steam …");
        _steamLobby.Join(lobby, ConnectSteam, SteamJoinFailed);
    }

    private void ConnectSteam(CSteamID host)
    {
        _steamJoinPending = false;
        if (host == SteamService.LocalId)
        {
            SteamJoinFailed("Det er ditt eget rom. Romkoden er for vennene dine.");
            return;
        }

        _menu.SetStatus("Kobler til hosten via Steam …");
        _client = new RaceClient(new SteamClientTransport(host), PlayerName());
        _session = _client;
    }

    private void SteamJoinFailed(string error)
    {
        _steamJoinPending = false;
        _steamLobby?.Leave();
        _menu.SetStatus(error);
    }

    private void Connect(string host, int port)
    {
        try
        {
            _client = new RaceClient(new LiteNetClientTransport(host, port), PlayerName());
            _session = _client;
            _menu.SetStatus("");
        }
        catch (Exception e)
        {
            Leave($"Kunne ikke koble til: {e.Message}");
        }
    }

    private void Leave(string? reason)
    {
        CloseSession();
        _visuals.Clear();
        _menu.SetStatus(reason ?? "");
    }

    private void CloseSession()
    {
        _session?.Dispose();
        _session = null;
        _client = null;
        _server?.Dispose();
        _server = null;
        _ports?.Dispose();
        _ports = null;
        _hostLoopback = null;
        _steamLobby?.Leave();
        _steamNote = null;
    }

    private void ToggleReady()
    {
        if (_client is { PlayerId: not 0 } client) client.SetReady(!client.LocalReady);
    }

    private void ToggleTuning()
    {
        if (_client != null && _server == null)
        {
            return; // Only the host decides how the cars drive.
        }

        _tuning.Toggle();
        if (_server != null) _tuning.SetNote("Du hoster: endringer gjelder alle, fra neste løp.");
    }

    private string HostInfo()
    {
        if (_server == null) return "";
        var lines = new List<string>();
        if (_steamNote != null) lines.Add(_steamNote);
        if (_ports != null)
        {
            lines.Add($"Direkte IP (reserve): port {Protocol.DefaultPort}, samme nettverk: {string.Join(", ", PortOpener.LocalAddresses())}");
            lines.Add(_ports.Status);
        }

        return string.Join("\n", lines);
    }

    private void InitSteam()
    {
        if (HasArg("--no-steam")) return;

        // In the editor, steam_api64.dll lives in the repo's third_party folder; in an export, next to the game.
        SteamService.NativeSearchDirectories.Add(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "");
        SteamService.NativeSearchDirectories.Add(ProjectSettings.GlobalizePath("res://../third_party/steamworks/Windows-x64"));

        if (!SteamService.Initialize())
        {
            GD.Print($"[CrashCade] Steam ikke tilgjengelig: {SteamService.Error}");
            return;
        }

        GD.Print($"[CrashCade] Steam OK: {SteamService.PersonaName}");
        _steamLobby = new SteamLobbyService();
        _steamLobby.JoinRequested += JoinSteamLobby;
    }

    /// <summary>Steam starts the game with "+connect_lobby ID" when a friend's invite is accepted.</summary>
    private static CSteamID? ConnectLobbyArg()
    {
        string[] args = OS.GetCmdlineArgs();
        int i = Array.IndexOf(args, "+connect_lobby");
        return i >= 0 && i + 1 < args.Length && ulong.TryParse(args[i + 1], out ulong id) ? new CSteamID(id) : null;
    }

    private void RememberName()
    {
        if (_menu.PlayerName.Length > 0) _settings.Name = _menu.PlayerName;
        _settings.Save();
    }

    private string PlayerName() => _settings.Name.Length > 0 ? _settings.Name : "Spiller";

    private static bool TryParseAddress(string text, out string host, out int port)
    {
        host = text.Trim();
        port = Protocol.DefaultPort;
        int colon = host.LastIndexOf(':');
        if (colon > 0)
        {
            if (!int.TryParse(host[(colon + 1)..], out port) || port is <= 0 or > 65535) return false;
            host = host[..colon];
        }

        return host.Length > 0;
    }

    private bool HasArg(string name) => _args.Contains(name);

    private string? ArgValue(string name)
    {
        int i = Array.IndexOf(_args, name);
        return i >= 0 && i + 1 < _args.Length ? _args[i + 1] : null;
    }

    private static WorldEnvironment CreateEnvironment() => new()
    {
        Name = "Environment",
        Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.55f, 0.75f, 0.95f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.75f, 0.8f, 0.95f),
            AmbientLightEnergy = 0.35f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            SsaoEnabled = true,
            GlowEnabled = true,
            GlowIntensity = 0.6f,
        },
    };

    private static DirectionalLight3D CreateSun() => new()
    {
        Name = "Sun",
        RotationDegrees = new Vector3(-55, -35, 0),
        LightEnergy = 1.1f,
        ShadowEnabled = true,
        DirectionalShadowMaxDistance = 140f,
    };
}
