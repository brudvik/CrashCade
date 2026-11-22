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
    private SettingsPanel? _settingsPanel;
    private PauseMenu? _pauseMenu;
    private HowToPlay? _howTo;
    private TrophyPanel? _trophyPanel;
    private bool _menuWasVisible;
    private bool _lobbyWasVisible;
    private bool _pauseOpenedForTest;
    private (bool Fullscreen, string Resolution, bool VSync)? _appliedDisplay;
    private readonly string[] _args = OS.GetCmdlineUserArgs();

    private CarParams _tuningParams = null!;
    private Track _menuTrack = null!;
    private RaceVisuals _visuals = null!;
    private Playroom _playroom = null!;
    private TrackCode _sceneTrack;

    /// <summary>The random track coming up for "Tilfeldig lekerom/kjøkken" (rolled again after each start and with "Ny").</summary>
    private TrackCode? _randomPreview;

    /// <summary>A track from <c>--track</c> (parsed once: a random choice must not reroll every frame).</summary>
    private TrackSelection? _argTracks;
    private bool _argTracksRead;
    private bool _autoDrifting;
    private Effects _effects = null!;
    private SpeedLines _speedLines = null!;
    private Showcase _showcase = null!;
    private bool _podiumShown;
    private bool _localFinishedShown;
    private GameAudio _audio = null!;
    private int _lastCountdownNumber = -1;
    private RacePhase _lastPhase = RacePhase.Finished;
    private int _lastLaps;
    private float _graterRattle;

    /// <summary>The race phase the stats last saw, so each race is counted once.</summary>
    private RacePhase? _statsPhase;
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
        CrashLog.Install();
        GameInput.RegisterActions();
        GameInput.ImportKeys(_settings.Keys);
        Loc.Language = Loc.FromSetting(_settings.Language);
        if (ArgValue("--lang") is { } lang) Loc.Language = lang == "en" ? Language.English : Language.Norwegian;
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
        _autopilot = HasArg("--autopilot");
        _autoReady = HasArg("--ready");

        AddChild(CreateEnvironment());
        AddChild(CreateSun());
        ShowTrack(SelectedTracks().Next);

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
        _visuals.Splashed += _audio.Splash;
        _visuals.BubblePopped += at => _audio.Pop(at);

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

        CreateHud();

        _tuning = new TuningPanel { Name = "Tuning" };
        AddChild(_tuning);
        _tuning.Setup(_tuningParams);

        InitSteam();
        if (ArgValue("--name") is { } name) _settings.Name = name;
        else if (_settings.Name.Length == 0 && SteamService.IsAvailable) _settings.Name = SteamService.PersonaName;

        CreateMenu();
        CreateLobby();
        ApplySettings();
        _menu.FocusDefault();
        if (int.TryParse(ArgValue("--settings-tab"), out int settingsTab)) OpenSettings(settingsTab);
        bool skipIntro = HasArg("--no-intro") || HasArg("--howto") || HasArg("--trophies") || HasArg("--offline") || HasArg("--host") || HasArg("--autopilot") || ArgValue("--join") != null
            || ArgValue("--settings-tab") != null || DisplayServer.GetName() == "headless";
        if (!skipIntro) AddChild(new LogoIntro { Name = "Intro" });
        if (HasArg("--howto")) OpenHowTo(beforeRace: false, then: null);
        if (HasArg("--trophies")) OpenTrophies();

        Effects.Disabled = HasArg("--no-fx");
        TrackProps.ForceShower = HasArg("--shower-on");
        TrackProps.ForceDigger = HasArg("--digger-on");
        if (ArgValue("--camera") is { } camera) _settings.Camera = Math.Max(0, Array.FindIndex(["above", "behind", "driver"], c => c == camera));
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

        if (_pauseMenu != null && _session is OfflineSession) return;

        CarInput input = _autopilot && _session.LocalCar is { } car && _session.World is { } world
            ? AutoPilot.Drive(car, world)
            : _pauseMenu != null ? default : GameInput.Read();
        if (_autopilot && HasArg("--autodrift"))
        {
            // Start a drift in a sharp bit and hold it through the rest of the corner, like a player would.
            _autoDrifting = MathF.Abs(input.Steer) > (_autoDrifting ? 0.12f : 0.5f);
            input = input with { Drift = _autoDrifting };
        }

        if (_autopilot && HasArg("--hold-boosts")) input = input with { Boost = false, UseItem = false };
        GiveTestGifts();
        _session.Tick(input, Input.IsActionJustPressed(GameInput.ResetCar));
        ReactToCarEvents();
        TrackProgress();
        RunCrashTest();

        if (_client is { Status: ClientStatus.Disconnected } client)
        {
            Leave(Loc.T(client.DisconnectReason ?? "Mistet forbindelsen."));
            return;
        }

        if (_autoReady && _client is { PlayerId: not 0, LocalReady: false } && (_client.LocalCar == null || _client.View?.Phase == RacePhase.Finished))
        {
            _client.SetReady(true);
        }


        if (_session.LocalCar is { } local)
        {
            CarEvents events = local.State.Events;
            if ((events & (CarEvents.WallHit | CarEvents.CarHit | CarEvents.HazardHit)) != 0 && local.State.ImpactSpeed > 4f) _camera.AddShake(local.State.ImpactSpeed / 25f);
            if ((events & (CarEvents.Spun | CarEvents.HeadOnCrash | CarEvents.WallSlam)) != 0) _camera.AddShake(0.8f);
            if ((events & CarEvents.Grater) != 0 && local.State.Velocity.Length() > 3f)
            {
                _camera.AddShake(0.025f);
                _graterRattle -= (float)GetPhysicsProcessDeltaTime();
                if (_graterRattle <= 0f)
                {
                    _audio.Marbles(local.State.Position.ToGodot());
                    _graterRattle = 0.3f;
                }
            }
            else
            {
                _graterRattle = 0f;
            }
        }
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed(GameInput.Pause)) Back();

        if (Input.IsActionJustPressed(GameInput.ToggleTuning)) ToggleTuning();
        if (Input.IsActionJustPressed(GameInput.ToggleMusic) && GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            _audio.ToggleMusic();
            _settings.MusicOn = !_audio.MusicMuted;
            _settings.Save();
        }

        if (Input.IsActionJustPressed(GameInput.CycleCamera) && _session?.LocalCar != null && GetViewport().GuiGetFocusOwner() is not LineEdit) CycleCamera();

        if (Input.IsActionJustPressed(GameInput.ToggleFps) && GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            _fps.Visible = !_fps.Visible;
            _settings.ShowFps = _fps.Visible;
            _settings.Save();
        }
        UpdateFpsCounter((float)delta);
        _audio.SetMusicForRace(_session?.LocalCar != null && _session.View?.Phase == RacePhase.Racing, (float)delta);
        SaveScreenshotIfDue((float)delta);
        LogPerformance((float)delta);

        bool inRace = _session?.LocalCar != null && _session.View != null;
        if (!inRace && _pauseMenu != null) ClosePause();
        _menu.SetInteractive(_settingsPanel == null && _howTo == null && _trophyPanel == null);
        _hud.SetInteractive(_pauseMenu == null && _settingsPanel == null);
        _menu.Visible = _session == null;
        if (_menu.Visible && !_menuWasVisible && _settingsPanel == null && _howTo == null && _trophyPanel == null) _menu.FocusDefault();
        _menuWasVisible = _menu.Visible;
        bool lobbyVisible = _session != null && !inRace;
        if (lobbyVisible && !_lobbyWasVisible) _lobby.FocusDefault();
        _lobbyWasVisible = lobbyVisible;
        _lobby.Visible = _session != null && !inRace;
        _hud.Visible = inRace;

        if (inRace)
        {
            UpdateRace((float)delta);
        }
        else
        {
            // The menu shows the track you picked; a lobby shows the host's.
            ShowTrack(_client is { Players.Count: > 0 } ? _client.HostTrack.Next : SelectedTracks().Next);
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
        if (session.Track is { } raceTrack)
        {
            ShowTrack(raceTrack);
            _hud.SetTrack(raceTrack);
            _hud.TrackRecord = _settings.BestLaps.TryGetValue(raceTrack.Code.ToString(), out float record) ? record : null;
        }

        if (_visuals.Sync(session))
        {
            _camera.Snap(local.State.Position.ToGodot());
            _podiumShown = false;
            _localFinishedShown = false;
            _lastLaps = 0;
        }

        // The results screen is calm: no engines, boosts or crash cues.
        bool resultsShowing = session.View?.Phase == RacePhase.Finished;
        _visuals.Quiet = resultsShowing;
        _playroom.Props.Quiet = resultsShowing;
        if (resultsShowing)
        {
            _audio.StopCars();
        }
        else
        {
            _audio.SyncCars(_visuals.Visuals, _visuals.VisualOf(local));
            _audio.UpdateCars(delta);
        }
        PlayRaceCues(session.View!, local);

        IRaceView view = session.View!;
        bool finished = view.Phase == RacePhase.Finished;
        float alpha = (float)Engine.GetPhysicsInterpolationFraction();
        _visuals.UpdateCars(session, alpha, delta, finished ? PointsStandings(view) : null);
        _playroom.Props.Update(session.World, alpha, delta);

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
            ShowLocalCar(local, true, true);
            Effects.WordScale = 1f;
            CarVisual.LabelScale = 1f;
        }
        else if (view.Phase == RacePhase.Countdown && view.CountdownRemaining > 3f && session.Track is { } track)
        {
            ShowLocalCar(local, true, true);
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
            float tunnel = session.Track is { } followTrack ? TunnelBlend(followTrack, local) : 0f;
            CameraView cameraView = RaceCamera;
            Effects.WordScale = cameraView == CameraView.Above ? 1f : 0.4f;
            CarVisual.LabelScale = cameraView == CameraView.Above ? 1f : 0.45f;
            // From behind, the camera also goes low under an overpass, or it would sit inside the deck.
            float low = cameraView == CameraView.Behind && session.Track is { } underTrack ? MathF.Max(tunnel, UnderpassBlend(underTrack, local)) : tunnel;
            _camera.Follow(_visuals.PositionOf(local), local.State.Velocity.ToGodot(), delta, boosting ? 0.12f : 0f, low, local.State.Forward.ToGodot(), cameraView);
            ShowLocalCar(local, cameraView != CameraView.Driver, tunnel < 0.2f && cameraView == CameraView.Above);
            _speedLines.SetTarget(boosting ? 1f : 0f, delta);
        }
        if (HasArg("--open-pause") && !_pauseOpenedForTest && view.Phase == RacePhase.Racing && view.RaceTime > 2f)
        {
            _pauseOpenedForTest = true;
            OpenPause();
        }

        _hud.UpdateFrom(session.View!, local, session);
        UpdateStartLights(session.View!);
    }

    private void CreateHud()
    {
        _hud = new Hud { Name = "Hud", Visible = false };
        AddChild(_hud);
        _hud.SetTrack(_menuTrack);
        _hud.RematchRequested += () => _session?.RequestRematch();
        _hud.MenuRequested += () => Leave(null);
        _hud.SaveTrackRequested += SaveTrack;
        _hud.IsTrackSaved = IsSaved;
    }

    private void CreateMenu()
    {
        _menu = new MainMenu { Name = "Menu" };
        AddChild(_menu);
        _menu.Setup(_settings);
        _menu.OfflineRequested += () => FirstTimeHowTo(StartOffline);
        _menu.HostRequested += () => FirstTimeHowTo(StartHost);
        _menu.JoinRequested += () => FirstTimeHowTo(() => StartJoin(_menu.Address));
        _menu.HowToRequested += () => OpenHowTo(beforeRace: false, then: null);
        _menu.SettingsRequested += () => OpenSettings();
        _menu.DifficultyChanged += level =>
        {
            _settings.BotDifficulty = level;
            _settings.Save();
        };
        _menu.CatchUpChanged += level =>
        {
            _settings.CatchUp = level;
            _settings.Save();
        };
        _menu.CarCountChanged += count =>
        {
            _settings.CarCount = count;
            _settings.Save();
        };
        _menu.TrophiesRequested += OpenTrophies;
        _menu.ShowProgress(_settings.Stats);
        _menu.LookChanged += look =>
        {
            _settings.CarColor = look.Color;
            _settings.Hat = (int)look.Hat;
            _settings.Save();
        };
        _menu.TrackChanged += choice =>
        {
            _settings.Track = choice;
            _settings.Save();
            RefreshMenuTrack();
        };
        _menu.TrackCodeEdited += text =>
        {
            _settings.TrackCode = text.Trim().ToUpperInvariant();
            _settings.Save();
            RefreshMenuTrack();
        };
        _menu.NewTrackRequested += RollNewTrack;
        _menu.SaveTrackRequested += () =>
        {
            if (TrackChoice() >= 2) SaveTrack(SelectedTracks().Next);
        };
        _menu.SavedTrackPicked += code =>
        {
            _settings.Track = MainMenu.CodeChoice;
            _settings.TrackCode = code;
            _settings.Save();
            RefreshMenuTrack();
        };
        RefreshMenuTrack();
        _menu.SeriesLengthChanged += length =>
        {
            _settings.SeriesLength = length;
            _settings.Save();
        };
        _menu.QuitRequested += () => GetTree().Quit();
        _menu.SetSteamStatus(SteamService.IsAvailable
            ? Loc.F("Steam: innlogget som {0}. Romkoder og invitasjoner er på.", SteamService.PersonaName)
            : Loc.F("Uten Steam: bare direkte IP. {0}", SteamService.Error ?? ""));
    }

    private void CreateLobby()
    {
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
    }

    private void OpenTrophies()
    {
        if (_trophyPanel != null) return;
        _trophyPanel = new TrophyPanel { Name = "Trophies" };
        AddChild(_trophyPanel);
        _trophyPanel.Setup(_settings.Stats);
        _trophyPanel.Closed += CloseTrophies;
    }

    private void CloseTrophies()
    {
        _trophyPanel?.QueueFree();
        _trophyPanel = null;
        if (_session == null) _menu.FocusDefault();
    }

    /// <summary>Esc / Start: close the topmost panel, or pause the race. Never quits from the main menu.</summary>
    private void Back()
    {
        if (_trophyPanel != null)
        {
            CloseTrophies();
        }
        else if (_howTo != null)
        {
            CloseHowTo(start: false);
        }
        else if (_settingsPanel != null)
        {
            if (!_settingsPanel.Busy) CloseSettings();
        }
        else if (_pauseMenu != null)
        {
            if (_pauseMenu.Confirming) _pauseMenu.ShowConfirm(false);
            else ClosePause();
        }
        else if (_session?.LocalCar != null && _session.View != null)
        {
            OpenPause();
        }
        else if (_session != null)
        {
            Leave(null);
        }
    }

    /// <summary>The very first race starts with "Slik spiller du".</summary>
    private void FirstTimeHowTo(Action start)
    {
        if (_settings.SeenHowTo)
        {
            start();
            return;
        }

        _settings.SeenHowTo = true;
        _settings.Save();
        OpenHowTo(beforeRace: true, then: start);
    }

    private Action? _afterHowTo;

    private void OpenHowTo(bool beforeRace, Action? then)
    {
        if (_howTo != null) return;
        RememberName();
        _afterHowTo = then;
        _howTo = new HowToPlay { Name = "HowTo" };
        AddChild(_howTo);
        _howTo.Setup(beforeRace);
        _howTo.Closed += start => CloseHowTo(start);
    }

    private void CloseHowTo(bool start)
    {
        _howTo?.QueueFree();
        _howTo = null;
        Action? then = _afterHowTo;
        _afterHowTo = null;
        if (start && then != null) then();
        else if (_session == null) _menu.FocusDefault();
    }

    private void OpenPause()
    {
        _pauseMenu = new PauseMenu { Name = "Pause" };
        AddChild(_pauseMenu);
        _pauseMenu.Setup(online: _session is not OfflineSession);
        _pauseMenu.ResumeRequested += ClosePause;
        _pauseMenu.SettingsRequested += () => OpenSettings();
        _pauseMenu.LeaveRequested += () =>
        {
            ClosePause();
            Leave(null);
        };
    }

    private void ClosePause()
    {
        _pauseMenu?.QueueFree();
        _pauseMenu = null;
    }

    private void OpenSettings(int tab = 0)
    {
        if (_settingsPanel != null) return;
        _settingsPanel = new SettingsPanel { Name = "Settings" };
        AddChild(_settingsPanel);
        _settingsPanel.Setup(_settings, tab);
        _settingsPanel.Changed += () =>
        {
            ApplySettings();
            _settings.Save();
        };
        _settingsPanel.LanguageChanged += () => Callable.From(RebuildForLanguage).CallDeferred();
        _settingsPanel.Closed += CloseSettings;
    }

    private void CloseSettings()
    {
        _settingsPanel?.QueueFree();
        _settingsPanel = null;
        if (_pauseMenu != null) _pauseMenu.Refocus();
        else if (_session == null) _menu.FocusDefault();
    }

    /// <summary>Menus are built with their text, so a language change builds them again (only possible from the menu).</summary>
    private void RebuildForLanguage()
    {
        RememberName();
        Loc.Language = Loc.FromSetting(_settings.Language);
        int tab = _settingsPanel?.CurrentTab ?? 0;
        CloseSettings();

        _menu.QueueFree();
        _lobby.QueueFree();
        _hud.QueueFree();
        CreateMenu();
        CreateLobby();
        CreateHud();
        _playroom.Props.RefreshTexts();
        OpenSettings(tab);
    }

    /// <summary>
    /// 1 while the car is about to drive under an overpass or is under it (the camera 10 m behind is then under the
    /// deck too), easing to 0 within 10 m either side.
    /// </summary>
    private static float UnderpassBlend(Track track, RaceCar car)
    {
        float best = 0f;
        foreach (Overpass o in track.Features.Overpasses)
        {
            float d = TrackFeatures.Delta(track, o.LowerCenter, car.State.TrackDistance);
            float blend = d < -28f ? 1f + (d + 28f) / 10f : d > 14f ? 1f - (d - 14f) / 10f : 1f;
            best = MathF.Max(best, Mathf.SmoothStep(0f, 1f, Mathf.Clamp(blend, 0f, 1f)));
        }

        return best;
    }

    /// <summary>The race camera from the settings.</summary>
    private CameraView RaceCamera => (CameraView)Math.Clamp(_settings.Camera, 0, FollowCamera.ViewNames.Length - 1);

    /// <summary>The own car is hidden in the driver's view (the camera sits in it); its name only shows from above.</summary>
    private void ShowLocalCar(RaceCar local, bool car, bool name)
    {
        if (_visuals.VisualOf(local) is not { } visual) return;
        visual.Visible = car;
        visual.SetNameVisible(name);
    }

    /// <summary>The camera key in a race: the next view, saved, and its name on screen.</summary>
    private void CycleCamera()
    {
        _settings.Camera = ((int)RaceCamera + 1) % FollowCamera.ViewNames.Length;
        _settings.Save();
        _hud.CameraChanged(FollowCamera.ViewNames[_settings.Camera]);
    }

    /// <summary>
    /// How far the camera has gone down behind the car for a tunnel (0 = up above as usual, 1 = low behind it):
    /// down over the last 18 m before the mouth, back up over the first 12 m after the exit.
    /// </summary>
    private static float TunnelBlend(Track track, RaceCar car)
    {
        float best = 0f;
        float d = car.State.TrackDistance;
        foreach (Tunnel tunnel in track.Features.Tunnels)
        {
            float into = TrackFeatures.Delta(track, tunnel.Start, d);
            float past = TrackFeatures.Delta(track, tunnel.End, d);
            float blend = into < -18f || past > 12f ? 0f
                : into < 0f ? 1f + into / 18f
                : past > 0f ? 1f - past / 12f
                : 1f;
            best = MathF.Max(best, Mathf.SmoothStep(0f, 1f, blend));
        }

        return best;
    }

    private int _appliedGraphics = -1;

    /// <summary>
    /// Graphics quality from the settings. Low: no ink outlines, no shadows, no glow, 3D at 75 % resolution
    /// (FSR upscaled) and fewer particles. Medium: smaller, shorter shadows and no glow. High: everything.
    /// The <c>--no-outline/--no-shadows/--no-skids</c> test flags still switch things off on top.
    /// </summary>
    private void ApplyGraphics()
    {
        int quality = Math.Clamp(_settings.Graphics, 0, 2);
        if (quality == _appliedGraphics) return;
        _appliedGraphics = quality;
        bool low = quality == 0;
        bool high = quality == 2;

        _camera.GetNode<Node3D>("OutlinePass").Visible = !low && !HasArg("--no-outline");
        var sun = GetNode<DirectionalLight3D>("Sun");
        sun.ShadowEnabled = !low && !HasArg("--no-shadows");
        sun.DirectionalShadowMaxDistance = high ? 90f : 60f;
        RenderingServer.DirectionalShadowAtlasSetSize(high ? 4096 : 2048, true);
        if (GetNodeOrNull<WorldEnvironment>("Environment") is { Environment: { } environment }) environment.GlowEnabled = !low;

        Viewport viewport = GetViewport();
        viewport.Scaling3DMode = low ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        viewport.Scaling3DScale = low ? 0.75f : 1f;
        Effects.Reduced = low;
        skids.ProcessMode = low || HasArg("--no-skids") ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        if (low) skids.Clear();
    }

    /// <summary>Sound, HUD and display settings from <see cref="ClientSettings"/>.</summary>
    private void ApplySettings()
    {
        _audio.ApplyVolumes(_settings.MasterVolume, _settings.MusicVolume, _settings.SfxVolume, _settings.MusicOn);
        _fps.Visible = _settings.ShowFps;
        FollowCamera.ShakeEnabled = _settings.CameraShake;
        ApplyGraphics();

        // Recordings and headless runs pick their own window; don't fight them.
        string[] engineArgs = OS.GetCmdlineArgs();
        bool scripted = DisplayServer.GetName() == "headless" || engineArgs.Any(a => a is "--resolution" or "--write-movie" or "--fullscreen" or "--windowed");
        var display = (_settings.Fullscreen, _settings.Resolution, _settings.VSync);
        if (scripted || display == _appliedDisplay) return;
        bool first = _appliedDisplay == null;
        _appliedDisplay = display;

        if (!HasArg("--no-vsync")) DisplayServer.WindowSetVsyncMode(_settings.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        if (_settings.Fullscreen)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            return;
        }

        if (DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Windowed) DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        string[] parts = _settings.Resolution.Split('x');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int w) || !int.TryParse(parts[1], out int h)) return;
        var size = new Vector2I(w, h);
        if (first && DisplayServer.WindowGetSize() == size) return;
        int screen = DisplayServer.WindowGetCurrentScreen();
        Rect2I usable = DisplayServer.ScreenGetUsableRect(screen);
        size = new Vector2I(Math.Min(size.X, usable.Size.X), Math.Min(size.Y, usable.Size.Y));
        DisplayServer.WindowSetSize(size);
        DisplayServer.WindowSetPosition(usable.Position + (usable.Size - size) / 2);
    }

    /// <summary>
    /// Counts what the player does for the trophies (falls, jumps, butter, eggs; places and wins when a race
    /// ends; the rotten egg when a race starts) and keeps the best lap on each track. Runs every tick.
    /// </summary>
    private void TrackProgress()
    {
        if (_session?.LocalCar is not { } local || _session.View is not { } view || _session.Track is not { } track) return;
        PlayerStats stats = _settings.Stats;
        RacePhase phase = view.Phase;
        bool changed = false;

        if (phase == RacePhase.Countdown && _statsPhase is not RacePhase.Countdown && local.RottenEgg)
        {
            stats.RottenEggs++;
            changed = true;
        }

        if (phase == RacePhase.Racing)
        {
            CarEvents e = local.State.Events;
            if ((e & CarEvents.FellIn) != 0) stats.Falls++;
            if ((e & CarEvents.Jumped) != 0) stats.Jumps++;
            if ((e & CarEvents.Butter) != 0) stats.ButterSlides++;
            if ((e & CarEvents.EggCracked) != 0) stats.CrackedEggs++;
            changed |= (e & (CarEvents.FellIn | CarEvents.EggCracked)) != 0;
            if ((e & CarEvents.LapCompleted) != 0 && local.LastLapTime is { } lap) KeepBestLap(track.Code, lap);
        }

        if (phase == RacePhase.Finished && _statsPhase is RacePhase.Racing)
        {
            IReadOnlyList<RaceCar> order = Race.ScoreOrder(view.Standings());
            int place = 1 + order.ToList().IndexOf(local);
            int cars = order.Count;
            stats.Races++;
            if (cars >= 2 && place == 1) stats.Wins++;
            if (cars >= 2 && place <= 3 && place < cars) stats.Podiums++;
            stats.SpinsCaused += local.SpinsCaused;
            SeriesInfo series = _session.Series;
            if (series.Over && series.Length > 1 && cars >= 2 && _session.Cars.OrderByDescending(c => c.SeriesTotal).First() == local) stats.Championships++;
            changed = true;
        }

        _statsPhase = phase;
        if (!changed) return;

        List<Trophy> fresh = Trophies.TakeNew(stats);
        if (fresh.Count > 0) _hud.AnnounceTrophies(fresh);
        _settings.Save();
        _menu.ShowProgress(stats);
    }

    /// <summary>A lap better than the player's best on this track becomes the new record (announced if there was one).</summary>
    private void KeepBestLap(TrackCode code, float lap)
    {
        string key = code.ToString();
        bool had = _settings.BestLaps.TryGetValue(key, out float best);
        if (had && lap >= best) return;
        _settings.BestLaps[key] = lap;
        _settings.Save();
        if (had) _hud.NewRecord(lap, best);
    }

    private readonly Dictionary<int, (bool Horn, bool Ink, bool Shrink, bool Magnet)> _carFlags = [];
    private bool _wasShowered;

    /// <summary>
    /// Horns, ink, shrink rays and magnets, picked up from the car states rather than events so they work the same
    /// for other players' cars online (only a flag travels). Runs in every phase: the horn works on the podium too.
    /// </summary>
    private void ReactToCarFlags()
    {
        if (_session == null) return;
        foreach (RaceCar car in _session.Cars)
        {
            CarState s = car.State;
            (bool Horn, bool Ink, bool Shrink, bool Magnet) now = (s.HornTime > 0f, s.InkTime > 0f, s.ShrinkTime > 0f, s.MagnetTime > 0f);
            _carFlags.TryGetValue(car.Id, out var was);
            _carFlags[car.Id] = now;
            if (now == was) continue;

            bool local = car == _session.LocalCar;
            Vector3 at = _visuals.PositionOf(car);
            if (now.Horn && !was.Horn)
            {
                int variant = Horns.VariantFor(car.Look.Hat);
                _audio.CarHorn(at, variant, local);
                _effects.Word(at + new Vector3(0, 2.4f, 0), Loc.T(Horns.Word(variant)), Palette.Car(car.Look.Color).Lightened(0.35f), 0.9f);
                _visuals.VisualOf(car)?.Honk();
            }

            if (now.Ink && !was.Ink)
            {
                _audio.Splat(at);
                _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("SPLÆSJ!"), new Color(0.55f, 0.45f, 0.9f), 1.4f);
            }

            if (now.Shrink && !was.Shrink)
            {
                _audio.Zap(at);
                _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("KRYMP!"), new Color(0.45f, 1f, 0.7f), 1.4f);
            }

            if (now.Magnet && !was.Magnet)
            {
                _audio.Magnet(at);
                _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("MAGNET!"), new Color(1f, 0.4f, 0.4f));
            }
        }
    }

    /// <summary>Sounds and comic words for what happened to the cars this tick: gifts, items, the ball, marbles.</summary>
    private void ReactToCarEvents()
    {
        ReactToCarFlags();
        if (_session?.World is not { } world || _session.View?.Phase == RacePhase.Finished) return;
        foreach (RaceCar car in _session.Cars)
        {
            CarEvents events = car.State.Events;
            if (events == CarEvents.None) continue;
            bool local = car == _session.LocalCar;
            Vector3 at = _visuals.PositionOf(car);

            if (local && (events & CarEvents.BoostEarned) != 0) _audio.BoostStored();
            if (local && (events & CarEvents.BoostWasted) != 0) _hud.BoostWasted();
            if (local && (events & CarEvents.ItemStoreFull) != 0) _hud.ItemStoreFull();

            if ((events & CarEvents.ItemPickup) != 0)
            {
                ItemBoxRow row = world.Track.Features.ItemBoxRows[car.State.LastBox / 16];
                Vector3 box = TrackFeatures.BoxPosition(world.Track, row, car.State.LastBox % 16).ToGodot(1.2f);
                _effects.Confetti(box, 28);
                if (local) _audio.Pickup();
            }

            if ((events & CarEvents.ItemUsed) != 0)
            {
                switch (car.PreviousState.Item)
                {
                    case ItemKind.Marbles:
                        _audio.Marbles(at);
                        break;
                    case ItemKind.Spring:
                        _audio.Spring(at);
                        _effects.Word(at + new Vector3(0, 1.5f, 0), Loc.T("SPRETT!"), new Color(0.6f, 1f, 0.45f));
                        break;
                    case ItemKind.Turbo:
                        _effects.Word(at + new Vector3(0, 1.5f, 0), "TURBO!", UiTheme.Gold);
                        break;
                    case ItemKind.Bubble:
                        _audio.Pop(at, 0.55f);
                        _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("BOBLE!"), new Color(0.65f, 0.92f, 1f));
                        break;
                    case ItemKind.Butter:
                        _audio.Splat(at);
                        _effects.Word(at + new Vector3(0, 1.5f, 0), Loc.T("SMØR!"), new Color(1f, 0.9f, 0.45f));
                        break;
                    case ItemKind.Bouncer:
                        _audio.Spring(at);
                        _effects.Word(at + new Vector3(0, 1.5f, 0), "BOING!", new Color(1f, 0.35f, 0.4f));
                        break;
                    case ItemKind.Joker:
                        _effects.Word(at + new Vector3(0, 1.5f, 0), Loc.T("JOKER x2"), new Color(0.85f, 0.5f, 1f), 1.4f);
                        _audio.Pickup();
                        break;
                }
            }

            if ((events & CarEvents.MarbleHit) != 0) _audio.Marbles(at);
            if ((events & CarEvents.CastleSmashed) != 0)
            {
                _audio.Splat(at);
                _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("SMULDER!"), new Color(1f, 0.85f, 0.55f), 1.3f);
            }

            if ((events & CarEvents.ChannelSplash) != 0)
            {
                _audio.Splash(at);
                _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("PLASK!"), new Color(0.55f, 0.85f, 1f), 1.3f);
            }

            if ((events & CarEvents.DrainSwirled) != 0)
            {
                _audio.Splash(at);
                _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("GLUGG!"), new Color(0.55f, 0.85f, 1f), 1.4f);
            }

            bool showered = (events & CarEvents.Showered) != 0;
            if (local && showered && !_wasShowered) _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("PLASK!"), new Color(0.6f, 0.9f, 1f));
            if ((events & CarEvents.FakeBoxHit) != 0)
            {
                _audio.BallHit(at);
                _effects.Confetti(at + new Vector3(0, 1f, 0), 20);
                _effects.Word(at + new Vector3(0, 1.5f, 0), Loc.T("LURT!"), new Color(1f, 0.45f, 0.75f), 1.4f);
            }

            if ((events & CarEvents.EggCracked) != 0)
            {
                _audio.Splat(at);
                _effects.Word(at + new Vector3(0, 1.8f, 0), Loc.T("KNAS!"), new Color(1f, 0.8f, 0.2f), 1.4f);
            }
            if ((events & CarEvents.BouncerHit) != 0)
            {
                _audio.BallHit(at);
                _effects.Word(at + new Vector3(0, 1.5f, 0), "BONK!", new Color(1f, 0.35f, 0.4f), 1.4f);
            }
            if ((events & CarEvents.HazardHit) != 0 && (events & CarEvents.EggCracked) == 0 && car.State.ImpactSpeed > 5f && world.Ball is { } ball
                && (car.State.Position - ball.Position).Length() < ball.Radius + car.Params.Radius + 0.5f)
            {
                _audio.BallHit(at);
                _effects.Word(at + new Vector3(0, 1.5f, 0), "BOING!", new Color(1f, 0.5f, 0.2f), 1.4f);
            }

            if (local && (events & CarEvents.SlipstreamBoost) != 0) _effects.Word(at + new Vector3(0, 1.5f, 0), Loc.T("SLIPSTRØM!"), new Color(0.55f, 0.95f, 1f));
            if (local && (events & CarEvents.PadBoost) != 0) _camera.Punch(6f);
        }

        _wasShowered = _session.LocalCar is { } me && (me.State.Events & CarEvents.Showered) != 0;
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

    /// <summary>Test aid (<c>--gift bubble|butter|bouncer|…</c>, offline): cars with an empty gift store get that gift now and then.</summary>
    private void GiveTestGifts()
    {
        // Test aid (--rotten-egg, offline): the player and the first bot wear the rotten egg from the start.
        if (HasArg("--rotten-egg") && _session is OfflineSession eggs)
        {
            eggs.LocalCar.RottenEgg = true;
            if (eggs.Cars.Count > 1) eggs.Cars[1].RottenEgg = true;
        }

        if (_session is not OfflineSession offline || offline.View.Phase != RacePhase.Racing) return;
        if (ArgValue("--gift") is not { } arg || !Enum.TryParse(arg, ignoreCase: true, out ItemKind kind) || kind == ItemKind.None) return;
        foreach (RaceCar car in offline.Cars)
        {
            // Every four seconds or so per car, so there is time to see what each gift does.
            if (car.State.ItemCount == 0 && (offline.World.Tick + car.Id * 60) % 240 == 0) car.State.AddItem(kind);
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
        _fps.Text = Loc.F("{0} FPS  ·  tregeste bilde {1} ms{2}", _fpsFrames, (_fpsWorst * 1000).ToString("0.0"), net);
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
        _playroom.Props.Quiet = false;
        _playroom.Props.Update(null, 0f, delta);
        _visuals.Clear();
        _audio.StopCars();
        _speedLines.SetTarget(0f, delta);
        _playroom.SetStartLights(0, false);

        if (_client != null && _client.Players.Count > 0)
        {
            _showcase.ShowLobby(_client.Players.Select(p => (p.Name, p.Look, p.Ready)).ToList(), delta);
            _camera.Frame(Playroom.PodiumCenter + new Vector3(8f, 2f, 3f), new Vector3(0, 9, 19), delta);
        }
        else
        {
            string name = _menu.PlayerName.Length > 0 ? _menu.PlayerName : PlayerName();
            _showcase.ShowMenuCar(name, _settings.Look, delta);
            _camera.Frame(Playroom.PodiumCenter + new Vector3(5.5f, 3f, 0), new Vector3(0, 7, 17), delta);
        }
    }

    private void StartOffline()
    {
        RememberName();
        int laps = int.TryParse(ArgValue("--laps"), out int l) ? Math.Clamp(l, 1, 20) : 3;
        int? seed = int.TryParse(ArgValue("--seed"), out int s) ? s : null;
        ApplyCatchUp();
        _session = new OfflineSession(PlayerName(), _tuningParams, laps, seed, BotName, Difficulty(), SeriesLength(), SelectedTracks(), _settings.Look,
            bots: CarCount() - 1);
        TrackStarted();
    }

    /// <summary>
    /// Hosts on every transport available: Steam (room code + invites) and direct UDP. The host's own player
    /// joins through an in-memory loopback.
    /// </summary>
    private void StartHost()
    {
        RememberName();
        ApplyCatchUp();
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
            ipNote = Loc.F("Direkte IP er av: {0}", Loc.T(e.Message));
        }

        _steamNote = ipNote;
        if (SteamService.IsAvailable && _steamLobby != null)
        {
            transports.Add(new SteamServerTransport());
            _steamNote = JoinLines(ipNote, Loc.T("Lager Steam-rom …"));
            _steamLobby.Host(code =>
            {
                _steamNote = ipNote;
                GD.Print($"[CrashCade] Romkode: {code}");
            }, error => _steamNote = JoinLines(ipNote, error));
        }

        _server = new RaceServer(new CompositeServerTransport(transports.ToArray()), new ServerOptions { CarParams = _tuningParams, BotNames = _settings.BotName, BotDifficulty = Difficulty(), SeriesLength = SeriesLength(), Track = SelectedTracks(),
            CatchUpLevel = CatchUpPresets.From(_settings.CatchUp), BotFillTarget = CarCount() });
        _client = new RaceClient(_hostLoopback.CreateClient(), PlayerName(), _settings.Look) { BotNames = BotName };
        _session = _client;
        _menu.SetStatus("");
        TrackStarted();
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
            _menu.SetStatus(Loc.F("Romkoder krever Steam. {0}", SteamService.Error));
            return;
        }

        if (_steamJoinPending) return;
        _steamJoinPending = true;
        _settings.Address = code.ToUpperInvariant();
        _settings.Save();
        _menu.SetStatus(Loc.F("Leter etter rom {0} …", code.ToUpperInvariant()));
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
        _client = new RaceClient(new SteamClientTransport(host), PlayerName(), _settings.Look) { BotNames = BotName };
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
            _client = new RaceClient(new LiteNetClientTransport(host, port), PlayerName(), _settings.Look) { BotNames = BotName };
            _session = _client;
            _menu.SetStatus("");
        }
        catch (Exception e)
        {
            Leave(Loc.F("Kunne ikke koble til: {0}", Loc.T(e.Message)));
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

    /// <summary>The tuning panel is a developer tool: only in the editor, or with --tuning.</summary>
    private bool TuningAvailable => OS.HasFeature("editor") || HasArg("--tuning");

    private void ToggleTuning()
    {
        if (!TuningAvailable) return;
        if (_client != null && _server == null)
        {
            return; // Only the host decides how the cars drive.
        }

        _tuning.Toggle();
        if (_server != null) _tuning.SetNote(Loc.T("Du hoster: endringer gjelder alle, fra neste løp."));
    }

    private string HostInfo()
    {
        if (_server == null) return "";
        var lines = new List<string>();
        if (_steamNote != null) lines.Add(_steamNote);
        if (_ports != null)
        {
            lines.Add(Loc.F("Direkte IP (reserve): port {0}, samme nettverk: {1}", Protocol.DefaultPort, string.Join(", ", PortOpener.LocalAddresses())));
            lines.Add(Loc.T(_ports.Status));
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

    /// <summary>The chosen catch-up level goes into the car tuning, which the host sends to everyone.</summary>
    private void ApplyCatchUp()
    {
        CatchUpPresets.Apply(_tuningParams, CatchUpPresets.From(_settings.CatchUp));
        _tuning.RefreshSliders();
    }

    /// <summary>The podium goes by points, not by who crossed the line first.</summary>
    private static IReadOnlyList<RaceStanding> PointsStandings(IRaceView view)
    {
        IReadOnlyList<RaceStanding> standings = view.Standings();
        return Race.ScoreOrder(standings)
            .Select((car, i) => standings.First(s => s.Car == car) with { Position = i + 1 })
            .ToList();
    }

    private int SeriesLength() => _settings.SeriesLength is 1 or 3 or 5 ? _settings.SeriesLength : 3;

    /// <summary>Cars in a race (the menu's "Biler"): offline the player and the bots, when hosting what bots fill up to.</summary>
    private int CarCount() => Math.Clamp(_settings.CarCount, 1, Math.Min(Protocol.MaxPlayers, OfflineSession.MaxBots + 1));

    /// <summary>The menu's track choice (see <see cref="ClientSettings.Track"/>).</summary>
    private int TrackChoice() => Math.Clamp(_settings.Track, 0, MainMenu.LastTrackChoice);

    /// <summary>
    /// The tracks from the menu: a classic, a random one per race (starting with <see cref="_randomPreview"/>) or a
    /// typed code; or from <c>--track toybox|kitchen|random-playroom|random-kitchen|random-bathroom|random-sandbox|CODE</c> (for tests, not saved).
    /// </summary>
    private TrackSelection SelectedTracks()
    {
        if (!_argTracksRead)
        {
            _argTracksRead = true;
            _argTracks = ArgValue("--track") is { } arg ? TrackSelection.Parse(arg) : null;
        }

        if (_argTracks is { } fromArgs) return fromArgs;
        int choice = TrackChoice();
        if (MainMenu.RandomTheme(choice) is { } theme)
        {
            if (_randomPreview is not { } preview || preview.Theme != theme) _randomPreview = TrackCode.Random(theme);
            return new TrackSelection(TrackSource.Random, _randomPreview.Value);
        }

        switch (choice)
        {
            case MainMenu.CodeChoice:
                return TrackCode.TryParse(_settings.TrackCode, out TrackCode? code) && TrackCatalog.CanBuild(code.Value)
                    ? TrackSelection.Fixed(code.Value)
                    : TrackSelection.Fixed(TrackCode.Classic(TrackId.Toybox));
            default:
                return TrackSelection.Fixed(TrackCode.Classic((TrackId)choice));
        }
    }

    /// <summary>A race has been started on the coming random track: the menu gets a fresh one for next time.</summary>
    private void TrackStarted()
    {
        if (MainMenu.RandomTheme(TrackChoice()) != null) _randomPreview = null;
        _argTracks = _argTracks?.Advance();
        RefreshMenuTrack();
    }

    /// <summary>"Ny": another random track of the same theme (for a typed code: replaces it).</summary>
    private void RollNewTrack()
    {
        int choice = TrackChoice();
        if (MainMenu.RandomTheme(choice) is { } randomTheme)
        {
            _randomPreview = TrackCode.Random(randomTheme);
        }
        else if (choice == MainMenu.CodeChoice)
        {
            TrackTheme theme = TrackCode.TryParse(_settings.TrackCode, out TrackCode? current) ? current.Value.Theme : TrackTheme.Playroom;
            _settings.TrackCode = TrackCode.Random(theme).ToString();
            _settings.Save();
        }

        RefreshMenuTrack();
    }

    private bool IsSaved(TrackCode code) => _settings.SavedTracks.Contains(code.ToString());

    /// <summary>Keeps a generated track's code to drive it again (newest first).</summary>
    private void SaveTrack(TrackCode code)
    {
        if (code.IsClassic) return;
        string text = code.ToString();
        _settings.SavedTracks.Remove(text);
        _settings.SavedTracks.Insert(0, text);
        int extra = _settings.SavedTracks.Count - ClientSettings.MaxSavedTracks;
        if (extra > 0) _settings.SavedTracks.RemoveRange(ClientSettings.MaxSavedTracks, extra);
        _settings.Save();
        RefreshMenuTrack();
    }

    /// <summary>Shows the track choice, the code of the coming track and the saved tracks in the menu.</summary>
    private void RefreshMenuTrack()
    {
        int choice = TrackChoice();
        TrackSelection selection = SelectedTracks();
        string code = choice == MainMenu.CodeChoice ? _settings.TrackCode ?? "" : choice >= 2 ? selection.Next.ToString() : "";
        bool saved = TrackCode.TryParse(code, out TrackCode? parsed) && IsSaved(parsed.Value);
        var list = new List<(string, string)>();
        foreach (string text in _settings.SavedTracks)
        {
            if (TrackCode.TryParse(text, out TrackCode? savedCode)) list.Add((text, TrackNames.Of(savedCode.Value)));
        }

        _menu.ShowTrack(choice, code, editable: choice == MainMenu.CodeChoice, saved, list);
    }

    /// <summary>Builds the scenery for a track code (the menu, a lobby) unless it is already showing.</summary>
    private void ShowTrack(TrackCode code)
    {
        if (_playroom != null && code == _sceneTrack) return;
        BuildScene(TrackCatalog.Create(code), code);
    }

    /// <summary>Builds the scenery around the race's own track (online: the one the host sent) unless it is already showing.</summary>
    private void ShowTrack(Track track)
    {
        if (_playroom != null && track.Code == _sceneTrack && MathF.Abs(track.Length - _menuTrack.Length) < 0.01f) return;
        BuildScene(track, track.Code);
    }

    private void BuildScene(Track track, TrackCode code)
    {
        _sceneTrack = code;
        _menuTrack = track;
        if (_playroom != null)
        {
            RemoveChild(_playroom);
            _playroom.QueueFree();
        }

        _playroom = new Playroom { Name = "Playroom" };
        AddChild(_playroom);
        _playroom.Build(_menuTrack);
        if (GetNodeOrNull<WorldEnvironment>("Environment") is { Environment: { } environment }) _playroom.ApplyAtmosphere(environment);
        _visuals?.SetPlayroom(_playroom);
        _hud?.SetTrack(_menuTrack);
        skids?.Clear();
    }

    private BotDifficulty Difficulty() => (BotDifficulty)Math.Clamp(_settings.BotDifficulty, 0, 2);

    /// <summary>What a bot is called here: the player's own name for it, or the default in their language.</summary>
    private string BotName(int index) => _settings.BotName(index) ?? Loc.DefaultBotName(index);

    private string PlayerName() => _settings.Name.Length > 0 ? _settings.Name : Loc.T("Spiller");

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
            // Base ambient for everything; toon materials add their own height-based ambient on top (Toon).
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.72f, 0.76f, 0.95f),
            AmbientLightEnergy = 0.3f,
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
        RotationDegrees = new Vector3(-50, -32, 0),
        LightColor = new Color(1f, 0.95f, 0.86f),
        LightEnergy = 0.78f,
        ShadowEnabled = true,
        ShadowBias = 0.06f,
        ShadowNormalBias = 1.2f,
        DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
        DirectionalShadowMaxDistance = 90f,
    };
}
