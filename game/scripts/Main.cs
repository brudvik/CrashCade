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
/// <c>--screenshots DIR</c> (saves a screenshot every 3 seconds of real time), <c>--autodrift</c>, <c>--laps N</c>.
/// </summary>
public partial class Main : Node3D
{
    private readonly ClientSettings _settings = ClientSettings.Load();
    private readonly string[] _args = OS.GetCmdlineUserArgs();

    private CarParams _tuningParams = null!;
    private Track _menuTrack = null!;
    private RaceVisuals _visuals = null!;
    private Playroom _playroom = null!;
    private Effects _effects = null!;
    private SpeedLines _speedLines = null!;
    private Showcase _showcase = null!;
    private bool _podiumShown;
    private bool _localFinishedShown;
    private GameAudio _audio = null!;
    private int _lastCountdownNumber = -1;
    private RacePhase _lastPhase = RacePhase.Finished;
    private int _lastLaps;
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
    private string? _screenshotDir;
    private float _screenshotTimer;
    private int _screenshotIndex;
    private float _screenshotInterval = 3f;
    private bool _crashTestDone;
    private SkidMarks skids = null!;
    private Label _fps = null!;
    private float _fpsTimer;
    private float _fpsWorst;
    private int _fpsFrames;

    public override void _Ready()
    {
        GameInput.RegisterActions();
        ThemeDB.FallbackFont = UiTheme.Body;

        // Clean edges: FXAA smooths both geometry and the ink lines (MSAA would not touch the lines and makes
        // the depth/normal buffers the outline reads speckled). Hard shadows fit the cartoon look and avoid
        // the noisy dithering of soft shadow filtering.
        GetViewport().Msaa3D = Viewport.Msaa.Disabled;
        GetViewport().ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
        RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.Hard);
        RenderingServer.DirectionalShadowAtlasSetSize(4096, true);
        GetTree().Root.Theme = UiTheme.Shared;
        _audio = new GameAudio { Name = "Audio" };
        AddChild(_audio);
        _tuningParams = TuningStore.Load();
        _menuTrack = TrackLayouts.Toybox();
        _autopilot = HasArg("--autopilot");
        _autoReady = HasArg("--ready");

        AddChild(CreateEnvironment());
        AddChild(CreateSun());
        _playroom = new Playroom { Name = "Playroom" };
        AddChild(_playroom);
        _playroom.Build(_menuTrack);

        _effects = new Effects { Name = "Effects" };
        AddChild(_effects);
        skids = new SkidMarks { Name = "SkidMarks" };
        AddChild(skids);

        _visuals = new RaceVisuals { Name = "Cars" };
        AddChild(_visuals);
        _visuals.Setup(_effects, skids, _playroom);
        _visuals.BoostStarted += visual =>
        {
            _audio.Boost(visual.GlobalPosition);
            if (_session?.LocalCar is { } local && _visuals.VisualOf(local) == visual) _camera.Punch(9f);
        };
        _visuals.Impact += _audio.Impact;

        _speedLines = new SpeedLines { Name = "SpeedLines" };
        AddChild(_speedLines);

        _showcase = new Showcase { Name = "Showcase" };
        AddChild(_showcase);

        var fpsLayer = new CanvasLayer { Name = "FpsLayer", Layer = 20 };
        AddChild(fpsLayer);
        _fps = new Label
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, OffsetLeft = -200, OffsetRight = 200, OffsetTop = 6,
            HorizontalAlignment = HorizontalAlignment.Center,
            LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 16, OutlineSize = 5, OutlineColor = UiTheme.Ink },
            Visible = false,
        };
        fpsLayer.AddChild(_fps);

        _camera = new FollowCamera { Name = "Camera" };
        AddChild(_camera);
        _camera.Current = true;
        _camera.AddChild(Toon.CreateOutlinePass());
        _camera.Snap(_menuTrack.SampleAt(0f).Position.ToGodot());

        _hud = new Hud { Name = "Hud", Visible = false };
        AddChild(_hud);
        _hud.SetTrack(_menuTrack);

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

        Effects.Disabled = HasArg("--no-fx");
        if (HasArg("--no-skids")) skids.ProcessMode = ProcessModeEnum.Disabled;
        if (HasArg("--no-outline")) _camera.GetNode<Node3D>("OutlinePass").Visible = false;
        if (HasArg("--no-shadows")) GetNode<DirectionalLight3D>("Sun").ShadowEnabled = false;
        if (HasArg("--no-audio")) _audio.ProcessMode = ProcessModeEnum.Disabled;
        if (HasArg("--no-vsync")) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        _screenshotDir = ArgValue("--screenshots");
        if (float.TryParse(ArgValue("--screenshot-interval"), System.Globalization.CultureInfo.InvariantCulture, out float interval)) _screenshotInterval = Math.Max(0.05f, interval);
        if (ArgValue("--dump-audio") is { } audioDir)
        {
            _audio.DumpTo(audioDir);
            GetTree().Quit();
            return;
        }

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
        if (_autopilot && HasArg("--autodrift") && MathF.Abs(input.Steer) > 0.5f) input = input with { Drift = true };
        _session.Tick(input, Input.IsActionJustPressed(GameInput.ResetCar));
        RunCrashTest();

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

        if (_session.LocalCar is { } local)
        {
            CarEvents events = local.State.Events;
            if ((events & (CarEvents.WallHit | CarEvents.CarHit)) != 0 && local.State.ImpactSpeed > 4f) _camera.AddShake(local.State.ImpactSpeed / 25f);
            if ((events & (CarEvents.Spun | CarEvents.HeadOnCrash | CarEvents.WallSlam)) != 0) _camera.AddShake(0.8f);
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
        if (Input.IsActionJustPressed(GameInput.ToggleMusic)) _audio.ToggleMusic();
        if (Input.IsActionJustPressed(GameInput.ToggleFps)) _fps.Visible = !_fps.Visible;
        UpdateFpsCounter((float)delta);
        _audio.SetMusicForRace(_session?.LocalCar != null && _session.View?.Phase == RacePhase.Racing, (float)delta);
        SaveScreenshotIfDue((float)delta);
        LogPerformance((float)delta);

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
            ShowcaseCamera((float)delta);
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

        _showcase.Clear();
        if (_visuals.Sync(session))
        {
            _camera.Snap(local.State.Position.ToGodot());
            _podiumShown = false;
            _localFinishedShown = false;
            _lastLaps = 0;
        }

        _audio.SyncCars(_visuals.Visuals, _visuals.VisualOf(local));
        _audio.UpdateCars(delta);
        PlayRaceCues(session.View!, local);

        IRaceView view = session.View!;
        bool finished = view.Phase == RacePhase.Finished;
        float alpha = (float)Engine.GetPhysicsInterpolationFraction();
        _visuals.UpdateCars(session, alpha, delta, finished ? view.Standings() : null);

        if (local.Finished && !_localFinishedShown)
        {
            _localFinishedShown = true;
            _audio.Finish();
            _audio.Cheer();
            _effects.Confetti(_visuals.PositionOf(local) + new Vector3(0, 1f, 0), 120);
        }

        if (finished)
        {
            if (!_podiumShown)
            {
                _podiumShown = true;
                _audio.Cheer();
                _effects.Confetti(Playroom.PodiumCenter + new Vector3(-6, 0, -3));
                _effects.Confetti(Playroom.PodiumCenter + new Vector3(6, 0, -3));
            }

            _camera.Frame(Playroom.PodiumCenter + new Vector3(5f, 2.5f, 0), new Vector3(0, 10, 22), delta);
            _speedLines.SetTarget(0f, delta);
        }
        else if (view.Phase == RacePhase.Countdown && view.CountdownRemaining > 3f && session.Track is { } track)
        {
            // Intro: glide backwards along the track towards the grid, high up.
            float t = (view.CountdownRemaining - 3f) / 2f;
            (System.Numerics.Vector2 p, _) = track.SampleAt(track.Length - 8f + 150f * t);
            _camera.Frame(p.ToGodot(), new Vector3(0, 34, 26), delta, 3f);
            _speedLines.SetTarget(0f, delta);
        }
        else
        {
            _podiumShown = false;
            bool boosting = _visuals.VisualOf(local)?.Boosting == true;
            _camera.Follow(_visuals.PositionOf(local), local.State.Velocity.ToGodot(), delta, boosting ? 0.12f : 0f);
            _speedLines.SetTarget(boosting ? 1f : 0f, delta);
        }
        _hud.UpdateFrom(session.View!, local, session.RematchHint, session);
        UpdateStartLights(session.View!);
    }

    /// <summary>Countdown beeps, the start signal and the lap chime.</summary>
    private void PlayRaceCues(IRaceView view, RaceCar local)
    {
        if (view.Phase == RacePhase.Countdown)
        {
            int number = Mathf.CeilToInt(view.CountdownRemaining);
            if (number <= 3 && number >= 1 && number != _lastCountdownNumber) _audio.CountdownBeep();
            _lastCountdownNumber = number;
        }
        else if (view.Phase == RacePhase.Racing && _lastPhase == RacePhase.Countdown)
        {
            _audio.Go();
            _lastCountdownNumber = -1;
        }

        _lastPhase = view.Phase;

        int laps = local.Laps.LapsCompleted;
        if (laps > _lastLaps && !local.Finished) _audio.Lap();
        _lastLaps = laps;
    }

    private void UpdateStartLights(IRaceView view)
    {
        switch (view.Phase)
        {
            case RacePhase.Countdown:
                float left = view.CountdownRemaining;
                _playroom.SetStartLights(left <= 3f ? Math.Clamp(4 - Mathf.CeilToInt(left), 0, 3) : 0, false);
                break;
            case RacePhase.Racing when view.PhaseTime < 2f:
                _playroom.SetStartLights(0, true);
                break;
            default:
                _playroom.SetStartLights(0, false);
                break;
        }
    }

    /// <summary>Test aid (<c>--crash-test</c>): a second after the start, a bot T-bones the player's car.</summary>
    private void RunCrashTest()
    {
        if (_crashTestDone || !HasArg("--crash-test") || _session is not OfflineSession offline) return;
        if (offline.View.Phase != RacePhase.Racing || offline.View.PhaseTime < 1.5f) return;

        _crashTestDone = true;
        RaceCar target = offline.LocalCar;
        RaceCar bot = offline.Cars[1];
        System.Numerics.Vector2 right = target.State.Right;
        bot.State.Position = target.State.Position + right * 5.5f + target.State.Velocity * 0.1f;
        bot.State.Velocity = target.State.Velocity - right * 20f;
        bot.State.Heading = MathF.Atan2(-right.Y, -right.X);
        bot.PreviousState = bot.State;
    }

    private float _perfTimer;

    /// <summary>F3: frames per second and the slowest frame in the last second, to spot stutter.</summary>
    private void UpdateFpsCounter(float delta)
    {
        _fpsTimer += delta;
        _fpsFrames++;
        _fpsWorst = Math.Max(_fpsWorst, delta);
        if (_fpsTimer < 1f) return;
        string net = _client is { } c && _server == null ? "  ·  online" : "";
        _fps.Text = $"{_fpsFrames} FPS  ·  tregeste bilde {_fpsWorst * 1000:0.0} ms{net}";
        _fps.LabelSettings.FontColor = _fpsWorst > 0.034f ? new Color(1f, 0.45f, 0.35f) : Colors.White;
        _fpsTimer = 0f;
        _fpsFrames = 0;
        _fpsWorst = 0f;
    }
    private float _worstFrame;
    private int _frames;
    private int _gcCount;
    private TimeSpan _gcPause;
    private long _allocated;
    private readonly List<string> _perfLines = [];

    /// <summary>Test aid (<c>--perf</c>): prints frame rate and where the time goes, once a second.</summary>
    private void LogPerformance(float delta)
    {
        if (!HasArg("--perf")) return;
        _perfTimer += delta;
        _worstFrame = Math.Max(_worstFrame, delta);
        _frames++;
        if (_perfTimer < 1f) return;
        _perfTimer = 0f;
        TimeSpan pause = GC.GetTotalPauseDuration();
        _perfLines.Add($"frames {_frames} worst {_worstFrame * 1000:0.0}ms gc {(pause - _gcPause).TotalMilliseconds:0.0}ms");
        if (_perfLines.Count >= 10)
        {
            // Printing is slow on Windows consoles, so print rarely to keep it out of the measurements.
            GD.Print("[perf] " + string.Join(" | ", _perfLines));
            _perfLines.Clear();
        }
        _gcCount = GC.CollectionCount(0);
        _gcPause = pause;
        _allocated = GC.GetTotalAllocatedBytes();
        _worstFrame = 0f;
        _frames = 0;
    }

    private void SaveScreenshotIfDue(float delta)
    {
        if (_screenshotDir == null) return;
        _screenshotTimer += delta;
        if (_screenshotTimer < _screenshotInterval) return;
        _screenshotTimer = 0f;
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(_screenshotDir, $"shot_{_screenshotIndex++:000}.png"));
    }

    /// <summary>Menu and lobby: the camera frames the podium, where your car (or everyone's) is on show.</summary>
    private void ShowcaseCamera(float delta)
    {
        _visuals.Clear();
        _audio.StopCars();
        _speedLines.SetTarget(0f, delta);
        _playroom.SetStartLights(0, false);

        if (_client != null && _client.Players.Count > 0)
        {
            _showcase.ShowLobby(_client.Players.Select(p => (p.Name, (int)p.Color, p.Ready)).ToList(), delta);
            _camera.Frame(Playroom.PodiumCenter + new Vector3(8f, 2f, 3f), new Vector3(0, 9, 19), delta);
        }
        else
        {
            string name = _menu.PlayerName.Length > 0 ? _menu.PlayerName : PlayerName();
            _showcase.ShowMenuCar(name, delta);
            _camera.Frame(Playroom.PodiumCenter + new Vector3(5.5f, 3f, 0), new Vector3(0, 7, 17), delta);
        }
    }

    private void StartOffline()
    {
        RememberName();
        int laps = int.TryParse(ArgValue("--laps"), out int l) ? Math.Clamp(l, 1, 20) : 3;
        _session = new OfflineSession(PlayerName(), _tuningParams, laps);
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
            BackgroundColor = new Color(0.96f, 0.88f, 0.76f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.72f, 0.76f, 0.95f),
            AmbientLightEnergy = 0.42f,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
            SsaoEnabled = false,
            GlowEnabled = true,
            GlowIntensity = 0.5f,
            GlowHdrThreshold = 1.4f,
        },
    };

    private static DirectionalLight3D CreateSun() => new()
    {
        Name = "Sun",
        RotationDegrees = new Vector3(-58, -32, 0),
        LightColor = new Color(1f, 0.95f, 0.86f),
        LightEnergy = 0.78f,
        ShadowEnabled = true,
        ShadowBias = 0.06f,
        ShadowNormalBias = 1.2f,
        DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
        DirectionalShadowMaxDistance = 90f,
    };
}
