using CrashCade.Net;
using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// The race HUD in cartoon style: a bouncy position badge (gold/silver/bronze), lap counter, big comic
/// countdown, "LAST LAP" banner, minimap and the results panel. Bottom centre is the driving cluster: speed,
/// the stored boosts (up to three), the boost meter and the drift meter; a new boost is announced mid-screen.
/// </summary>
public partial class Hud : CanvasLayer
{
    private static readonly Color Tier0 = new(0.75f, 0.75f, 0.8f);
    private static readonly Color Tier1 = new(0.35f, 0.85f, 1f);
    private static readonly Color Tier2 = new(1f, 0.6f, 0.15f);

    private Label _position = null!;
    private Label _positionTotal = null!;
    private Label _gaps = null!;
    private ThreatArrows _threats = null!;
    private float _gapAhead = -1f, _gapBehind = -1f;
    private float _gapSpeed = 25f;

    /// <summary>Balls and magnets coming for the player (where on screen); shown as arrows at the edge or marks over them.</summary>
    public void SetThreats(IReadOnlyList<Vector2> onScreen) => _threats.Set(onScreen);
    private Label _lap = null!;
    private Label _times = null!;
    private Label _speed = null!;
    private Label _speedUnit = null!;
    private readonly Panel[] _boostSlots = new Panel[CarState.MaxBoostCharges];
    private StyleBoxFlat _slotFull = null!;
    private StyleBoxFlat _slotEmpty = null!;
    private Label _boostKey = null!;
    private Panel _boostMeter = null!;
    private ColorRect _boostFill = null!;
    private int _shownCharges = -1;
    private Label _center = null!;
    private Label _subCenter = null!;
    private Panel _driftMeter = null!;
    private ColorRect _driftFill = null!;
    private PanelContainer _results = null!;
    private GridContainer _resultsGrid = null!;
    private Label _resultsFooter = null!;
    private VBoxContainer _awards = null!;
    private Label _seriesLabel = null!;
    private Button _rematch = null!;
    private Button _toMenu = null!;
    private Control _resultButtons = null!;

    /// <summary>Rematch / next race / ready, from the results screen.</summary>
    public event Action? RematchRequested;

    /// <summary>Back to the main menu from the results screen.</summary>
    public event Action? MenuRequested;

    /// <summary>"Lagre banen" on the results screen of a generated track.</summary>
    public event Action<TrackCode>? SaveTrackRequested;

    /// <summary>Whether a track is among the player's saved ones (for the save button).</summary>
    public Func<TrackCode, bool>? IsTrackSaved { get; set; }
    private Button _saveTrack = null!;
    private Label _breakdown = null!;
    private Minimap _minimap = null!;
    private readonly Panel[] _giftSlots = new Panel[CarState.MaxItems];
    private readonly ItemKind[] _shownGifts = [ItemKind.None, ItemKind.None, ItemKind.None];
    private bool _giftsShown;
    private Label _giftKey = null!;
    private VBoxContainer _notices = null!;
    private Label _catchUp = null!;
    private Panel _slipMeter = null!;
    private ColorRect _slipFill = null!;
    private Label _help = null!;
    private Label _points = null!;
    private int _shownPoints = -1;
    private int _keysVersion = -1;

    private int _shownPosition;
    private int _pendingPosition;
    private float _pendingTime;
    private int _shownLap;
    private string _shownCenter = "";
    private bool _resultsShown;

    public override void _Ready()
    {
        _position = new Label { Position = new Vector2(26, 6), LabelSettings = UiTheme.Shout(84, UiTheme.Gold, comic: true) };
        AddChild(_position);
        _positionTotal = new Label { Position = new Vector2(30, 98), LabelSettings = UiTheme.Shout(24, Colors.White) };
        AddChild(_positionTotal);
        _gaps = new Label { Position = new Vector2(30, 136), LabelSettings = UiTheme.Shout(20, Colors.White) };
        AddChild(_gaps);
        _threats = new ThreatArrows { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_threats);

        _lap = new Label { Position = new Vector2(130, 18), LabelSettings = UiTheme.Shout(36, Colors.White) };
        AddChild(_lap);
        _times = new Label { Position = new Vector2(132, 62), LabelSettings = UiTheme.Shout(18, new Color(0.9f, 0.92f, 1f)) };
        AddChild(_times);
        _points = new Label { Position = new Vector2(132, 88), LabelSettings = UiTheme.Shout(22, UiTheme.Gold) };
        AddChild(_points);


        _minimap = new Minimap
        {
            AnchorLeft = 1, AnchorRight = 1,
            OffsetLeft = -250, OffsetRight = -20, OffsetTop = 18, OffsetBottom = 218,
        };
        AddChild(_minimap);

        BuildCameraPicker();

        _center = CenteredLabel(UiTheme.Shout(150, Colors.White, comic: true), -330, -130);
        _subCenter = CenteredLabel(UiTheme.Shout(34, UiTheme.Gold), -130, -80);

        // Key hints along the top, clear of the driving cluster at the bottom.
        _help = new Label
        {
            LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 14, OutlineSize = 5, OutlineColor = UiTheme.Ink, FontColor = new Color(1, 1, 1, 0.85f) },
            AnchorLeft = 0.5f, AnchorRight = 0.5f, OffsetLeft = -460, OffsetRight = 460, OffsetTop = 4,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        AddChild(_help);

        BuildDriveCluster();
        BuildItemSlot();
        BuildResults();
    }

    /// <summary>A camera button was clicked (a <see cref="CameraView"/>).</summary>
    public event Action<int>? CameraChosen;

    private readonly List<Button> _cameraButtons = [];
    private Control _cameraPicker = null!;
    private Label _cameraHint = null!;
    private int _shownCamera = -1;
    private StyleBoxFlat _cameraOn = null!;
    private StyleBoxFlat _cameraOff = null!;
    private StyleBoxFlat _cameraHover = null!;

    /// <summary>The three cameras side by side under the minimap: the one in use lit up, the key to switch under them.</summary>
    private void BuildCameraPicker()
    {
        _cameraPicker = new VBoxContainer
        {
            AnchorLeft = 1, AnchorRight = 1,
            OffsetLeft = -250, OffsetRight = -20, OffsetTop = 222, OffsetBottom = 282,
        };
        _cameraPicker.AddThemeConstantOverride("separation", 2);
        AddChild(_cameraPicker);
        var bar = new PanelContainer();
        var barStyle = new StyleBoxFlat { BgColor = new Color(0.08f, 0.06f, 0.14f, 0.82f), BorderColor = UiTheme.Ink };
        barStyle.SetCornerRadiusAll(10);
        barStyle.SetBorderWidthAll(2);
        barStyle.SetContentMarginAll(3);
        bar.AddThemeStyleboxOverride("panel", barStyle);
        _cameraPicker.AddChild(bar);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 3);
        bar.AddChild(row);
        _cameraOn = new StyleBoxFlat { BgColor = UiTheme.Gold };
        _cameraOn.SetCornerRadiusAll(7);
        _cameraOff = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0f) };
        _cameraOff.SetCornerRadiusAll(7);
        _cameraHover = new StyleBoxFlat { BgColor = new Color(1, 1, 1, 0.12f) };
        _cameraHover.SetCornerRadiusAll(7);
        string[] shortNames = ["Ovenfra", "Bakfra", "Fører"];
        for (int i = 0; i < shortNames.Length; i++)
        {
            int view = i;
            var button = new Button
            {
                Text = Loc.T(shortNames[i]),
                FocusMode = Control.FocusModeEnum.None,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 28),
                TooltipText = Loc.T(FollowCamera.ViewNames[i]),
            };
            button.AddThemeFontSizeOverride("font_size", 15);
            button.Pressed += () => CameraChosen?.Invoke(view);
            row.AddChild(button);
            _cameraButtons.Add(button);
        }

        _cameraHint = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 13, OutlineSize = 4, OutlineColor = UiTheme.Ink, FontColor = new Color(1, 1, 1, 0.8f) },
        };
        _cameraPicker.AddChild(_cameraHint);
    }

    /// <summary>Shows which camera is in use (called every frame; only changes the buttons when it changes).</summary>
    public void SetCamera(int view)
    {
        _cameraHint.Text = Loc.F("{0} / R3 bytter kamera", GameInput.Describe(GameInput.CycleCamera));
        if (view == _shownCamera) return;
        bool first = _shownCamera < 0;
        _shownCamera = view;
        for (int i = 0; i < _cameraButtons.Count; i++)
        {
            bool on = i == view;
            Button button = _cameraButtons[i];
            button.AddThemeStyleboxOverride("normal", on ? _cameraOn : _cameraOff);
            button.AddThemeStyleboxOverride("hover", on ? _cameraOn : _cameraHover);
            button.AddThemeStyleboxOverride("pressed", _cameraOn);
            foreach (string colour in new[] { "font_color", "font_hover_color", "font_pressed_color" })
            {
                button.AddThemeColorOverride(colour, on ? UiTheme.Ink : new Color(0.85f, 0.87f, 1f));
            }

            button.AddThemeConstantOverride("outline_size", on ? 0 : 4);
            if (on && !first) Pop(_cameraButtons[i], 1.3f);
        }
    }

    /// <summary>The player's best lap on this track (from earlier races), shown next to this race's best; null if none.</summary>
    public float? TrackRecord { get; set; }

    private readonly List<Trophy> _pendingTrophies = [];

    /// <summary>Trophies just earned: a notice now, and a line on the results screen.</summary>
    public void AnnounceTrophies(IReadOnlyList<Trophy> trophies)
    {
        foreach (Trophy trophy in trophies)
        {
            Notice(Loc.F("TROFÉ: {0}!", Loc.T(trophy.Title).ToUpperInvariant()), UiTheme.Gold);
            _pendingTrophies.Add(trophy);
        }

        if (_resultsShown) ShowPendingTrophies();
    }

    private void ShowPendingTrophies()
    {
        foreach (Trophy trophy in _pendingTrophies)
        {
            string text = Loc.F("Nytt trofé: {0}!", Loc.T(trophy.Title));
            if (trophy.Hat != HatKind.None) text += "  " + Loc.F("Du har låst opp: {0}", Loc.T(CarHats.NameOf(trophy.Hat)));
            _awards.AddChild(new Label { Text = "★ " + text, HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(22, UiTheme.Go) });
        }

        _pendingTrophies.Clear();
    }

    /// <summary>The race camera was changed: its name mid-screen for a moment.</summary>
    public void CameraChanged(string name) => Notice(Loc.F("KAMERA: {0}", Loc.T(name).ToUpperInvariant()), Colors.White);

    /// <summary>A lap better than the player's earlier best on this track.</summary>
    public void NewRecord(float lap, float previous) =>
        Notice(Loc.F("BANEREKORD! {0}", FormatTime(lap)), new Color(0.55f, 1f, 0.6f));

    public void SetTrack(Track track)
    {
        _trackCode = track.Code;
        _minimap.SetTrack(track);
    }

    private TrackCode _trackCode;

    /// <summary>A generated track can be saved from the results screen to drive it again; the button shows its code.</summary>
    private void RefreshSaveTrack()
    {
        _saveTrack.Visible = !_trackCode.IsClassic;
        bool saved = IsTrackSaved?.Invoke(_trackCode) ?? false;
        _saveTrack.Text = saved ? Loc.F("Lagret: {0}", _trackCode) : Loc.F("★ Lagre {0}", _trackCode);
        _saveTrack.Disabled = saved;
    }

    public void UpdateFrom(IRaceView race, RaceCar player, IRaceSession session)
    {
        UpdateRematchButton(session);
        if (_keysVersion != GameInput.Version) RefreshKeyHints();
        CarState s = player.State;
        _speed.Text = Mathf.RoundToInt(s.Velocity.Length() * 3.6f).ToString();
        _speed.LabelSettings.FontColor = s.BoostTime > 0f ? new Color(1f, 0.75f, 0.3f) : Colors.White;

        int count = race.Standings().Count;
        int position = StablePosition(race.PositionOf(player));
        _position.Text = position.ToString();
        _position.LabelSettings.FontColor = UiTheme.PositionColor(position);
        _positionTotal.Text = Loc.F("AV {0}", count);

        UpdateGaps(race, player);

        int lap = Math.Min(player.Laps.LapsCompleted + 1, race.Laps);
        if (lap != _shownLap)
        {
            _shownLap = lap;
            Pop(_lap, 1.35f);
        }

        _lap.Text = Loc.F("RUNDE {0}/{1}", lap, race.Laps);
        _times.Text = Loc.F("{0}   Beste: {1}", FormatTime(race.RaceTime), FormatTime(player.BestLapTime))
            + (TrackRecord is { } record ? "   " + Loc.F("Rekord: {0}", FormatTime(record)) : "");

        // The key hints are for the start: well into the race they step back, so the track shows through.
        float hintAlpha = race.Phase == RacePhase.Racing && race.RaceTime > 20f ? 0.35f : 1f;
        _help.Modulate = _help.Modulate.Lerp(new Color(1, 1, 1, hintAlpha), 0.05f);

        UpdatePoints(player);
        UpdateCenterText(race, player, position);
        UpdateDriftMeter(player);
        UpdateBoosts(player);
        UpdateItemSlot(player);
        UpdateInk(player);
        UpdateResults(race, player, session);
        _minimap.UpdateDots(session, player);
    }

    /// <summary>
    /// Bottom centre, from the bottom up: the boost meter, the speed, the three boost slots with the key to fire
    /// them, and the drift meter (only while drifting). The mid-screen notice for a new boost sits below the car.
    /// </summary>
    private void BuildDriveCluster()
    {
        Panel Meter(float left, float right, float top, float bottom, int radius, out ColorRect fill)
        {
            var style = new StyleBoxFlat { BgColor = new Color(0.08f, 0.06f, 0.14f, 0.85f), BorderColor = UiTheme.Ink };
            style.SetCornerRadiusAll(radius);
            style.SetBorderWidthAll(4);
            var meter = new Panel
            {
                AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
                OffsetLeft = left, OffsetRight = right, OffsetTop = top, OffsetBottom = bottom,
                ClipContents = true,
            };
            meter.AddThemeStyleboxOverride("panel", style);
            AddChild(meter);
            fill = new ColorRect { AnchorBottom = 1, OffsetLeft = 4, OffsetTop = 4, OffsetBottom = -4 };
            meter.AddChild(fill);
            return meter;
        }

        _boostMeter = Meter(-190, 190, -46, -18, 12, out _boostFill);
        _boostFill.Color = new Color(1f, 0.5f, 0.15f);
        _boostMeter.AddChild(new Label
        {
            Text = Loc.T("BOOST"),
            AnchorRight = 1, AnchorBottom = 1,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            LabelSettings = UiTheme.Shout(16, Colors.White),
        });

        _speed = new Label
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = -220, OffsetRight = 40, OffsetTop = -128, OffsetBottom = -44,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            LabelSettings = UiTheme.Shout(76, Colors.White, comic: true),
        };
        AddChild(_speed);
        _speedUnit = new Label
        {
            Text = Loc.T("KM/T"),
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = 48, OffsetRight = 200, OffsetTop = -100, OffsetBottom = -56,
            VerticalAlignment = VerticalAlignment.Bottom,
            LabelSettings = UiTheme.Shout(26, new Color(0.85f, 0.88f, 1f)),
        };
        AddChild(_speedUnit);

        _slotFull = new StyleBoxFlat { BgColor = new Color(1f, 0.58f, 0.15f), BorderColor = UiTheme.Ink };
        _slotFull.SetCornerRadiusAll(10);
        _slotFull.SetBorderWidthAll(4);
        _slotEmpty = new StyleBoxFlat { BgColor = new Color(0.08f, 0.06f, 0.14f, 0.7f), BorderColor = new Color(0.45f, 0.45f, 0.55f) };
        _slotEmpty.SetCornerRadiusAll(10);
        _slotEmpty.SetBorderWidthAll(3);
        for (int i = 0; i < _boostSlots.Length; i++)
        {
            float left = 60 + i * 82;
            var slot = new Panel
            {
                AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
                OffsetLeft = left, OffsetRight = left + 74, OffsetTop = -192, OffsetBottom = -146,
            };
            slot.AddThemeStyleboxOverride("panel", _slotEmpty);
            slot.AddChild(new Label
            {
                Text = "\u00bb",
                AnchorRight = 1, AnchorBottom = 1,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                LabelSettings = UiTheme.Shout(38, Colors.White, comic: true),
                Visible = false,
            });
            AddChild(slot);
            _boostSlots[i] = slot;
        }

        _boostKey = SlotCaption(60, 60 + 2 * 82 + 74);

        for (int i = 0; i < _giftSlots.Length; i++)
        {
            float left = -360 + i * 98;
            var slot = new Panel
            {
                AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
                OffsetLeft = left, OffsetRight = left + 90, OffsetTop = -192, OffsetBottom = -146,
            };
            slot.AddThemeStyleboxOverride("panel", _slotEmpty);
            slot.AddChild(new Label
            {
                AnchorRight = 1, AnchorBottom = 1,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                LabelSettings = UiTheme.Shout(17, Colors.White),
            });
            AddChild(slot);
            _giftSlots[i] = slot;
        }

        _giftKey = SlotCaption(-360, -360 + 2 * 98 + 90);

        _driftMeter = Meter(-150, 150, -222, -200, 10, out _driftFill);

        // Mid-screen notices below the car: newest on top, at most three at a time.
        _notices = new VBoxContainer
        {
            AnchorLeft = 0, AnchorRight = 1, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetTop = 100, OffsetBottom = 330,
            Alignment = BoxContainer.AlignmentMode.Begin,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _notices.AddThemeConstantOverride("separation", -6);
        AddChild(_notices);
    }

    /// <summary>The key hint under a row of slots.</summary>
    private Label SlotCaption(float left, float right)
    {
        var label = new Label
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = left, OffsetRight = right, OffsetTop = -144, OffsetBottom = -122,
            HorizontalAlignment = HorizontalAlignment.Center,
            LabelSettings = UiTheme.Shout(16, new Color(0.85f, 0.88f, 1f)),
        };
        AddChild(label);
        return label;
    }

    /// <summary>A mid-screen notice: pops in, holds a moment and fades. They stack, newest on top, at most three.</summary>
    private void Notice(string text, Color color)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            LabelSettings = UiTheme.Shout(text.Length > 16 ? 44 : 58, color, comic: true),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _notices.AddChild(label);
        _notices.MoveChild(label, 0);
        while (_notices.GetChildCount() > 3)
        {
            Node oldest = _notices.GetChild(_notices.GetChildCount() - 1);
            _notices.RemoveChild(oldest);
            oldest.QueueFree();
        }

        Callable.From(() => Pop(label, 1.5f)).CallDeferred();
        Tween tween = label.CreateTween();
        tween.TweenInterval(1.3f);
        tween.TweenProperty(label, "modulate:a", 0f, 0.35f);
        tween.TweenCallback(Callable.From(label.QueueFree));
    }

    /// <summary>
    /// Seconds to the car ahead and to the one behind, from the distance between them at the player's own
    /// (smoothed) speed: enough to know whether to attack or to defend.
    /// </summary>
    private void UpdateGaps(IRaceView race, RaceCar player)
    {
        if (race.Phase != RacePhase.Racing || player.Finished)
        {
            _gaps.Text = "";
            return;
        }

        IReadOnlyList<RaceStanding> standings = race.Standings();
        int index = standings.ToList().FindIndex(s => s.Car == player);
        _gapSpeed = Mathf.Lerp(_gapSpeed, Mathf.Max(player.State.Velocity.Length(), 15f), 0.02f);
        float Gap(RaceCar other) => MathF.Abs(other.Laps.RaceDistance - player.Laps.RaceDistance) / _gapSpeed;
        RaceCar? ahead = index > 0 && !standings[index - 1].Car.Finished ? standings[index - 1].Car : null;
        RaceCar? behind = index >= 0 && index + 1 < standings.Count ? standings[index + 1].Car : null;
        _gapAhead = ahead == null ? -1f : _gapAhead < 0f ? Gap(ahead) : Mathf.Lerp(_gapAhead, Gap(ahead), 0.1f);
        _gapBehind = behind == null ? -1f : _gapBehind < 0f ? Gap(behind) : Mathf.Lerp(_gapBehind, Gap(behind), 0.1f);
        string text = "";
        if (_gapAhead >= 0f) text += Loc.F("↑ {0:0.0} s", _gapAhead);
        if (_gapBehind >= 0f) text += (text.Length > 0 ? "\n" : "") + Loc.F("↓ {0:0.0} s", _gapBehind);
        _gaps.Text = text;
        // Someone right behind: the gap goes red, time to defend.
        _gaps.LabelSettings.FontColor = _gapBehind is >= 0f and < 0.6f ? new Color(1f, 0.5f, 0.45f) : new Color(0.9f, 0.93f, 1f);
    }

    /// <summary>The first car over the line: its name big at the top for a moment.</summary>
    public void WinnerBanner(string name, Color color)
    {
        var label = new Label
        {
            Text = Loc.F("{0} VINNER!", name.ToUpperInvariant()),
            HorizontalAlignment = HorizontalAlignment.Center,
            AnchorLeft = 0, AnchorRight = 1, OffsetTop = 120, OffsetBottom = 230,
            LabelSettings = UiTheme.Shout(name.Length > 12 ? 64 : 84, color, comic: true),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(label);
        Callable.From(() => Pop(label, 1.8f)).CallDeferred();
        Tween tween = label.CreateTween();
        tween.TweenInterval(2.2f);
        tween.TweenProperty(label, "modulate:a", 0f, 0.5f);
        tween.TweenCallback(Callable.From(label.QueueFree));
    }

    /// <summary>Drove through a gift box with no room for another gift (called by the game from the car's events).</summary>
    public void ItemStoreFull() => Notice(Loc.T("GAVELAGERET ER FULLT!"), new Color(1f, 0.55f, 0.5f));

    private static string GiftName(ItemKind item) => Loc.T(item switch
    {
        ItemKind.Marbles => "KLINKEKULER",
        ItemKind.Spring => "FJÆRSPRETT",
        ItemKind.Turbo => "TURBO",
        ItemKind.Joker => "JOKER",
        ItemKind.Bubble => "SÅPEBOBLE",
        ItemKind.Butter => "SMØRKLATT",
        ItemKind.Bouncer => "GUMMIBALL",
        ItemKind.FakeBox => "FALSK GAVE",
        ItemKind.Magnet => "MAGNET",
        ItemKind.Ink => "BLEKKSPRUT",
        ItemKind.Shrink => "KRYMPESTRÅLE",
        ItemKind.SandBucket => "SANDBØTTE",
        _ => "",
    });

    private static string GiftShortName(ItemKind item) => Loc.T(item switch
    {
        ItemKind.Magnet => "MAGNET",
        ItemKind.Ink => "BLEKK",
        ItemKind.Shrink => "KRYMP",
        ItemKind.SandBucket => "BØTTE",
        ItemKind.Marbles => "KULER",
        ItemKind.Spring => "FJÆR",
        ItemKind.Turbo => "TURBO",
        ItemKind.Joker => "JOKER",
        ItemKind.Bubble => "BOBLE",
        ItemKind.Butter => "SMØR",
        ItemKind.Bouncer => "BALL",
        ItemKind.FakeBox => "FALSK",
        _ => "",
    });

    private static Color GiftColor(ItemKind item) => item switch
    {
        ItemKind.Marbles => new Color(0.3f, 0.6f, 1f),
        ItemKind.Spring => new Color(0.4f, 0.8f, 0.3f),
        ItemKind.Joker => new Color(0.7f, 0.35f, 0.95f),
        ItemKind.Bubble => new Color(0.4f, 0.85f, 0.95f),
        ItemKind.Butter => new Color(0.95f, 0.8f, 0.25f),
        ItemKind.Bouncer => new Color(1f, 0.3f, 0.4f),
        ItemKind.FakeBox => new Color(0.95f, 0.45f, 0.7f),
        ItemKind.Magnet => new Color(0.85f, 0.2f, 0.25f),
        ItemKind.Ink => new Color(0.25f, 0.2f, 0.45f),
        ItemKind.Shrink => new Color(0.3f, 0.9f, 0.6f),
        ItemKind.SandBucket => new Color(0.95f, 0.7f, 0.35f),
        _ => new Color(1f, 0.58f, 0.15f),
    };

    private CanvasGroup? _ink;
    private float _inkShown;

    /// <summary>
    /// Ink on the windscreen: big dark blots over the middle of the screen that slowly run and fade. Built when
    /// the ink lands (new blots each time), faded out over the last second.
    /// </summary>
    private void UpdateInk(RaceCar player)
    {
        float ink = player.State.InkTime;
        if (ink > 0f && (_ink == null || ink > _inkShown + 0.5f))
        {
            _ink?.QueueFree();
            _ink = BuildInk();
            AddChild(_ink);
            MoveChild(_ink, 0);
            Vector2 middle = GetViewport().GetVisibleRect().Size / 2f;
            _ink.Position = middle * -0.15f;
            _ink.Scale = Vector2.One * 1.15f;
            Tween splash = _ink.CreateTween().SetParallel();
            splash.TweenProperty(_ink, "scale", Vector2.One, 0.35f).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
            splash.TweenProperty(_ink, "position", Vector2.Zero, 0.35f).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
        }

        _inkShown = ink;
        if (_ink == null) return;
        if (ink <= 0f)
        {
            _ink.QueueFree();
            _ink = null;
            return;
        }

        _ink.Modulate = new Color(1, 1, 1, Mathf.Clamp(ink, 0f, 1f) * 0.92f);
        // The blots run slowly down the glass.
        foreach (Node child in _ink.GetChildren())
        {
            if (child is Node2D blot) blot.Position += new Vector2(0, (float)GetProcessDeltaTime() * 6f);
        }
    }

    private CanvasGroup BuildInk()
    {
        // A canvas group fades the blots as one picture, so overlaps don't show darker.
        var root = new CanvasGroup();
        Vector2 size = GetViewport().GetVisibleRect().Size;
        var rng = new Random();
        var ink = new Color(0.06f, 0.04f, 0.14f);
        for (int i = 0; i < 7; i++)
        {
            float radius = size.Y * (0.12f + rng.NextSingle() * 0.12f);
            var center = new Vector2(size.X * (0.2f + rng.NextSingle() * 0.6f), size.Y * (0.15f + rng.NextSingle() * 0.55f));
            root.AddChild(new InkBlot(radius, ink, rng.Next()) { Position = center });
        }

        return root;
    }

    /// <summary>One splat: a lumpy disc with a few drops around it and a shine, drawn in code.</summary>
    private sealed partial class InkBlot(float radius, Color color, int seed) : Node2D
    {
        public InkBlot() : this(10f, Colors.Black, 0)
        {
        }

        public override void _Draw()
        {
            var rng = new Random(seed);
            var points = new Vector2[28];
            for (int i = 0; i < points.Length; i++)
            {
                float a = Mathf.Tau * i / points.Length;
                float r = radius * (0.8f + rng.NextSingle() * 0.35f);
                points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            }

            DrawColoredPolygon(points, color);
            for (int i = 0; i < 6; i++)
            {
                float a = rng.NextSingle() * Mathf.Tau;
                float d = radius * (1.05f + rng.NextSingle() * 0.45f);
                DrawCircle(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d, radius * (0.06f + rng.NextSingle() * 0.12f), color);
            }

            // A drip running down.
            float x = (rng.NextSingle() - 0.5f) * radius;
            float length = radius * (1.1f + rng.NextSingle() * 0.4f);
            DrawColoredPolygon([new Vector2(x - radius * 0.16f, radius * 0.5f), new Vector2(x + radius * 0.16f, radius * 0.5f), new Vector2(x + radius * 0.06f, length), new Vector2(x - radius * 0.06f, length)], color);
            DrawCircle(new Vector2(x, length), radius * 0.1f, color);
            DrawCircle(new Vector2(-radius * 0.35f, -radius * 0.35f), radius * 0.12f, new Color(1, 1, 1, 0.25f));
        }
    }

    /// <summary>The three gift slots (the next one used on the left, with a gold rim) and a notice for each new gift.</summary>
    private void UpdateGifts(RaceCar player)
    {
        CarState s = player.State;
        int count = s.ItemCount;
        int shownCount = _shownGifts.Count(g => g != ItemKind.None);
        bool changed = false;
        for (int i = 0; i < _giftSlots.Length; i++) changed |= s.ItemAt(i) != _shownGifts[i];
        if (!changed && _giftsShown) return;

        if (_giftsShown && count > shownCount)
        {
            ItemKind newest = s.ItemAt(count - 1);
            string text = GiftName(newest) + "!";
            if (count == _giftSlots.Length) text += "  " + Loc.T("(FULLT)");
            Notice(text, GiftColor(newest).Lightened(0.35f));
        }

        for (int i = 0; i < _giftSlots.Length; i++)
        {
            ItemKind item = s.ItemAt(i);
            Panel slot = _giftSlots[i];
            if (item == ItemKind.None)
            {
                slot.AddThemeStyleboxOverride("panel", _slotEmpty);
            }
            else
            {
                var style = new StyleBoxFlat { BgColor = GiftColor(item), BorderColor = i == 0 ? UiTheme.Gold : UiTheme.Ink };
                style.SetCornerRadiusAll(10);
                style.SetBorderWidthAll(i == 0 ? 5 : 4);
                slot.AddThemeStyleboxOverride("panel", style);
            }

            slot.GetChild<Label>(0).Text = GiftShortName(item);
            if (_giftsShown && item != ItemKind.None && i >= shownCount) Pop(slot, 1.4f);
            _shownGifts[i] = item;
        }

        _giftsShown = true;
    }

    /// <summary>A drift or slipstream was earned with the store full (called by the game from the car's events).</summary>
    public void BoostWasted() => Notice(Loc.T("BOOSTLAGERET ER FULLT!"), new Color(1f, 0.55f, 0.5f));

    private float _boostIdleSince = -1f;
    private float _lastBoostNudge = -100f;

    /// <summary>Boosts saved up and not fired for a while (sooner with a full store): the boost slots and their key blink.</summary>
    private void RemindOfBoosts(CarState s, int charges, bool fired)
    {
        float now = Time.GetTicksMsec() / 1000f;
        if (charges == 0 || fired || s.BoostTime > 0f || _boostIdleSince < 0f) _boostIdleSince = now;
        float wait = charges >= _boostSlots.Length ? 5f : 9f;
        if (charges == 0 || now - _boostIdleSince < wait || now - _lastBoostNudge < wait) return;

        _lastBoostNudge = now;
        var glow = new Color(1.9f, 1.7f, 0.55f);
        foreach (Control control in _boostSlots.Cast<Control>().Append(_boostKey))
        {
            Tween tween = control.CreateTween();
            for (int k = 0; k < 3; k++)
            {
                tween.TweenProperty(control, "modulate", glow, 0.12f);
                tween.TweenProperty(control, "modulate", Colors.White, 0.2f);
            }
        }

        if (charges >= _boostSlots.Length) Wave();
        else for (int i = 0; i < charges; i++) Pop(_boostSlots[i], 1.25f);
    }

    /// <summary>A wave from left to right over the gift and boost slots: each grows to 1.5× and back, one after the other.</summary>
    private void Wave()
    {
        Control[] slots = [.. _giftSlots, .. _boostSlots];
        for (int i = 0; i < slots.Length; i++)
        {
            Control slot = slots[i];
            slot.PivotOffset = slot.Size / 2f;
            Tween tween = slot.CreateTween();
            tween.TweenInterval(i * 0.09f);
            tween.TweenProperty(slot, "scale", Vector2.One * 1.5f, 0.16f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(slot, "scale", Vector2.One, 0.26f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }

    private void UpdateBoosts(RaceCar player)
    {
        CarState s = player.State;
        int charges = Math.Clamp(s.BoostCharges, 0, _boostSlots.Length);
        RemindOfBoosts(s, charges, fired: _shownCharges >= 0 && charges < _shownCharges);
        if (_shownCharges >= 0 && charges > _shownCharges)
        {
            int added = charges - _shownCharges;
            string text = Loc.F("BOOST +{0}!", added);
            if (charges == _boostSlots.Length) text += "  " + Loc.T("(FULLT)");
            Notice(text, s.LastBoostTier >= 2 ? Tier2 : Tier1);
        }

        if (charges != _shownCharges)
        {
            // The store just filled up: the wave says so right away.
            if (_shownCharges >= 0 && charges == _boostSlots.Length && _shownCharges < charges) Wave();
            for (int i = 0; i < _boostSlots.Length; i++)
            {
                bool full = i < charges;
                _boostSlots[i].AddThemeStyleboxOverride("panel", full ? _slotFull : _slotEmpty);
                _boostSlots[i].GetChild<Label>(0).Visible = full;
                if (full && _shownCharges >= 0 && i >= _shownCharges) Pop(_boostSlots[i], 1.4f);
            }

            _shownCharges = charges;
        }

        float most = Mathf.Max(player.Params.BoostChargeTime * CarState.MaxBoostCharges, 0.01f);
        float fill = Mathf.Clamp(s.BoostTime / most, 0f, 1f);
        _boostFill.AnchorRight = fill;
        _boostFill.OffsetRight = -4f * (1f - fill);
        _boostMeter.Modulate = s.BoostTime > 0f ? Colors.White : new Color(1, 1, 1, 0.55f);
    }

    /// <summary>The catch-up tailwind (bottom right) and the slipstream meter.</summary>
    private void BuildItemSlot()
    {
        _catchUp = new Label
        {
            AnchorLeft = 1, AnchorRight = 1, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = -340, OffsetRight = -30, OffsetTop = -90, OffsetBottom = -26,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            LabelSettings = UiTheme.Shout(24, new Color(0.45f, 0.9f, 1f)),
        };
        AddChild(_catchUp);

        var meterStyle = new StyleBoxFlat { BgColor = new Color(0.08f, 0.06f, 0.14f, 0.85f), BorderColor = UiTheme.Ink };
        meterStyle.SetCornerRadiusAll(8);
        meterStyle.SetBorderWidthAll(3);
        _slipMeter = new Panel
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = -110, OffsetRight = 110, OffsetTop = -250, OffsetBottom = -232,
            ClipContents = true,
            Visible = false,
        };
        _slipMeter.AddThemeStyleboxOverride("panel", meterStyle);
        AddChild(_slipMeter);
        _slipFill = new ColorRect { AnchorBottom = 1, OffsetLeft = 3, OffsetTop = 3, OffsetBottom = -3, Color = new Color(0.55f, 0.95f, 1f) };
        _slipMeter.AddChild(_slipFill);
        _slipMeter.AddChild(new Label
        {
            Text = Loc.T("SLIPSTRØM"),
            AnchorRight = 1, AnchorBottom = 1, OffsetTop = -22,
            HorizontalAlignment = HorizontalAlignment.Center,
            LabelSettings = UiTheme.Shout(15, Colors.White),
        });
    }

    private void UpdateItemSlot(RaceCar player)
    {
        CarState s = player.State;
        UpdateGifts(player);

        // The catch-up help in the open: tailwind for those behind, headwind for a leader far ahead, and the
        // guaranteed turbo when far behind.
        int bonus = Mathf.RoundToInt(s.CatchUp * 100f);
        int headwind = Mathf.RoundToInt(s.Headwind * 100f);
        CarParams p = player.Params;
        bool turbo = p.CatchUpMaxBonus > 0f && s.CatchUp >= p.CatchUpMaxBonus * p.TurboGuaranteeShare;
        string wind = player.Finished ? ""
            : headwind >= 1 ? Loc.F("«« MOTVIND -{0} %", headwind)
            : bonus >= 2 ? Loc.F("»» MEDVIND +{0} %", bonus) + (turbo ? "\n" + Loc.T("Neste gave: TURBO") : "")
            : "";
        _catchUp.Text = wind;
        _catchUp.LabelSettings.FontColor = headwind >= 1 ? new Color(1f, 0.6f, 0.45f) : new Color(0.45f, 0.9f, 1f);
        float pulse = wind.Length > 0 ? 1f + 0.06f * Mathf.Sin(Time.GetTicksMsec() / 1000f * (6f + bonus * 0.3f)) : 1f;
        _catchUp.PivotOffset = new Vector2(_catchUp.Size.X, _catchUp.Size.Y / 2f);
        _catchUp.Scale = new Vector2(pulse, pulse);

        float slip = player.Params.SlipstreamTime > 0f ? s.SlipCharge / player.Params.SlipstreamTime : 0f;
        _slipMeter.Visible = slip > 0.05f && !player.Finished;
        _slipFill.OffsetRight = 3f + (220f - 6f) * Mathf.Clamp(slip, 0f, 1f);
    }

    private void BuildResults()
    {
        _results = new PanelContainer
        {
            AnchorLeft = 1, AnchorRight = 1, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -640, OffsetRight = -40, OffsetTop = -310, OffsetBottom = 310,
            Visible = false,
            Theme = UiTheme.Shared,
        };
        AddChild(_results);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 14);
        _results.AddChild(layout);
        layout.AddChild(new Label { Text = Loc.T("RESULTATER"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(48, UiTheme.Gold, comic: true) });
        _seriesLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(24, new Color(0.85f, 0.88f, 1f)) };
        layout.AddChild(_seriesLabel);
        _resultsGrid = new GridContainer { Columns = 5, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _resultsGrid.AddThemeConstantOverride("h_separation", 24);
        _resultsGrid.AddThemeConstantOverride("v_separation", 6);
        layout.AddChild(_resultsGrid);
        _breakdown = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = UiTheme.Shout(17, UiTheme.Accent) };
        layout.AddChild(_breakdown);
        _awards = new VBoxContainer();
        layout.AddChild(_awards);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 14);
        _resultButtons = buttons;
        layout.AddChild(buttons);
        _rematch = new Button { CustomMinimumSize = new Vector2(260, 48) };
        _rematch.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            RematchRequested?.Invoke();
        };
        buttons.AddChild(_rematch);
        _toMenu = new Button { Text = Loc.T("Til menyen"), CustomMinimumSize = new Vector2(180, 48) };
        _toMenu.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            MenuRequested?.Invoke();
        };
        buttons.AddChild(_toMenu);

        // A generated track can be kept to drive again: on its own row, so the panel stays as wide as before.
        var saveRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        layout.AddChild(saveRow);
        _saveTrack = new Button { CustomMinimumSize = new Vector2(260, 40) };
        _saveTrack.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            SaveTrackRequested?.Invoke(_trackCode);
            RefreshSaveTrack();
        };
        saveRow.AddChild(_saveTrack);

        _resultsFooter = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = UiTheme.Shout(16, new Color(0.8f, 0.83f, 0.95f)) };
        layout.AddChild(_resultsFooter);
    }

    /// <summary>Only shows a new race position once it has held for a moment, so side-by-side racing doesn't flicker.</summary>
    private int StablePosition(int position)
    {
        if (_shownPosition == 0 || position == _shownPosition)
        {
            if (_shownPosition == 0) Pop(_position, 1.3f);
            _shownPosition = position;
            _pendingPosition = position;
            _pendingTime = 0f;
            return position;
        }

        if (position != _pendingPosition)
        {
            _pendingPosition = position;
            _pendingTime = 0f;
        }

        _pendingTime += (float)GetProcessDeltaTime();
        if (_pendingTime >= 0.4f)
        {
            _shownPosition = position;
            Pop(_position, 1.4f);
        }

        return _shownPosition;
    }

    private void UpdateCenterText(IRaceView race, RaceCar player, int position)
    {
        string center = "";
        string sub = "";
        Color color = Colors.White;

        switch (race.Phase)
        {
            case RacePhase.Countdown when race.CountdownRemaining > 3f:
                center = TrackNames.Shout(_trackCode);
                sub = player.RottenEgg ? Loc.T("Du kom sist: du kjører med det råtne egget!")
                    : _trackCode.IsClassic ? Loc.T("Gjør deg klar!") : Loc.F("Bane {0} – gjør deg klar!", _trackCode);
                color = UiTheme.Accent;
                break;
            case RacePhase.Countdown:
                center = Mathf.CeilToInt(race.CountdownRemaining).ToString();
                color = Mathf.CeilToInt(race.CountdownRemaining) switch { 3 => new Color(1f, 0.35f, 0.3f), 2 => UiTheme.Accent, _ => UiTheme.Gold };
                break;
            case RacePhase.Racing when race.PhaseTime < 1f:
                center = Loc.T("KJØR!");
                color = UiTheme.Go;
                break;
            case RacePhase.Racing when player.Finished:
                center = position == 1 ? Loc.T("SEIER!") : Loc.Place(position);
                color = UiTheme.PositionColor(position);
                sub = race.GraceRemaining is { } wait ? Loc.F("Venter på de andre … {0}", Mathf.CeilToInt(wait)) : "";
                break;
            case RacePhase.Racing when race.GraceRemaining is { } left:
                sub = Loc.F("Løpet avsluttes om {0}!", Mathf.CeilToInt(left));
                break;
            case RacePhase.Racing when player.Laps.LapsCompleted == race.Laps - 1 && race.Laps > 1 && race.PhaseTime > 1f:
                center = player.CurrentLapTime < 2f ? Loc.T("SISTE RUNDE!") : "";
                color = new Color(1f, 0.35f, 0.3f);
                break;
        }

        if (center != _shownCenter)
        {
            _shownCenter = center;
            if (center.Length > 0) Pop(_center, 1.6f);
        }

        _center.Text = center;
        _center.LabelSettings.FontColor = color;
        _center.LabelSettings.FontSize = center.Length > 6 ? 110 : 150;
        _subCenter.Text = sub;
    }

    private void UpdateDriftMeter(RaceCar player)
    {
        CarState s = player.State;
        CarParams p = player.Params;
        _driftMeter.Visible = s.Drifting && !player.Finished;
        float fill = Mathf.Clamp(s.DriftTime / p.DriftTier2Time, 0f, 1f);
        _driftFill.AnchorRight = fill;
        _driftFill.OffsetRight = -4f * (1f - fill);
        _driftFill.Color = s.DriftTier(p) switch { 2 => Tier2, 1 => Tier1, _ => Tier0 };
    }

    private void UpdateResults(IRaceView race, RaceCar player, IRaceSession session)
    {
        bool finished = race.Phase == RacePhase.Finished;
        _results.Visible = finished;
        _speed.Visible = !finished;
        _speedUnit.Visible = !finished;
        _boostMeter.Visible = !finished;
        _boostKey.Visible = !finished;
        _giftKey.Visible = !finished;
        _notices.Visible = !finished;
        foreach (Panel slot in _giftSlots) slot.Visible = !finished;
        foreach (Panel slot in _boostSlots) slot.Visible = !finished;
        _cameraPicker.Visible = !finished;
        _gaps.Visible = !finished;
        _threats.Visible = !finished;
        _help.Visible = !finished;
        _minimap.Visible = !finished;
        _lap.Visible = !finished;
        _times.Visible = !finished;
        _points.Visible = !finished;
        _position.Visible = !finished;
        _positionTotal.Visible = !finished;
        if (!finished)
        {
            _resultsShown = false;
            return;
        }

        _center.Text = "";
        _subCenter.Text = "";
        if (_resultsShown) return;
        _resultsShown = true;
        Pop(_results, 1.08f);
        Callable.From(() => _rematch.GrabFocus()).CallDeferred();
        RefreshSaveTrack();

        foreach (Node child in _resultsGrid.GetChildren()) child.QueueFree();
        foreach (Node child in _awards.GetChildren()) child.QueueFree();
        foreach (RaceAward award in RaceAwards.Compute(session.Cars))
        {
            _awards.AddChild(new Label
            {
                Text = $"★ {AwardText(award)}",
                HorizontalAlignment = HorizontalAlignment.Center,
                LabelSettings = UiTheme.Shout(20, UiTheme.Gold),
            });
        }

        if (Race.RottenEggFor(race.Standings()) is { } loser)
        {
            _awards.AddChild(new Label
            {
                Text = Loc.F("Råttent egg neste løp: {0}", loser.Name),
                HorizontalAlignment = HorizontalAlignment.Center,
                LabelSettings = UiTheme.Shout(20, new Color(0.7f, 0.9f, 0.4f)),
            });
        }

        ShowPendingTrophies();

        // Ranked by points: the first over the line doesn't necessarily win.
        SeriesInfo series = session.Series;
        bool championship = series.Length > 1;
        IReadOnlyList<RaceStanding> standings = race.Standings();
        IReadOnlyList<RaceCar> order = Race.ScoreOrder(standings);
        var faint = new Color(0.75f, 0.78f, 0.9f);
        foreach (string header in new[] { "", "", "Tid", "Poeng", championship ? "Totalt" : "" })
        {
            _resultsGrid.AddChild(new Label { Text = Loc.T(header), LabelSettings = UiTheme.Shout(18, faint), HorizontalAlignment = HorizontalAlignment.Right });
        }

        for (int i = 0; i < order.Count; i++)
        {
            RaceCar car = order[i];
            RaceStanding st = standings.First(s => s.Car == car);
            bool me = car == player;
            Color color = me ? UiTheme.Accent : Colors.White;
            string time = st.FinishTime is { } t ? FormatTime(t) : $"DNF ({st.LapsCompleted}/{race.Laps})";
            _resultsGrid.AddChild(new Label { Text = $"{i + 1}.", LabelSettings = UiTheme.Shout(30, UiTheme.PositionColor(i + 1), comic: true) });
            _resultsGrid.AddChild(new Label { Text = car.Name + (car.Score.Joker ? "  x2" : ""), LabelSettings = UiTheme.Shout(26, color) });
            _resultsGrid.AddChild(new Label { Text = time, LabelSettings = UiTheme.Shout(22, faint), HorizontalAlignment = HorizontalAlignment.Right });
            _resultsGrid.AddChild(new Label { Text = car.Score.Rounded.ToString(), LabelSettings = UiTheme.Shout(28, UiTheme.Gold, comic: true), HorizontalAlignment = HorizontalAlignment.Right });
            _resultsGrid.AddChild(new Label { Text = championship ? Mathf.RoundToInt(car.SeriesTotal).ToString() : "", LabelSettings = UiTheme.Shout(28, color, comic: true), HorizontalAlignment = HorizontalAlignment.Right });
        }

        _breakdown.Text = Breakdown(player.Score);
        if (!championship)
        {
            _seriesLabel.Text = "";
        }
        else if (series.Over)
        {
            RaceCar champion = session.Cars.OrderByDescending(c => c.SeriesTotal).First();
            _seriesLabel.Text = Loc.F("MESTER: {0}!", champion.Name);
            _seriesLabel.LabelSettings.FontColor = UiTheme.Gold;
        }
        else
        {
            _seriesLabel.Text = Loc.F("Løp {0} av {1}", series.Race, series.Length);
            _seriesLabel.LabelSettings.FontColor = new Color(0.85f, 0.88f, 1f);
        }
    }

    /// <summary>Your points this race, live; bounces when they go up.</summary>
    private void UpdatePoints(RaceCar player)
    {
        int points = player.Score.Rounded;
        string text = Loc.F("★ {0} POENG", points);
        if (player.Score.Joker) text += "   " + Loc.T("JOKER x2");
        else if (player.JokerCooldown > 0) text += "   " + Loc.F("Joker igjen om {0} løp", player.JokerCooldown);
        _points.Text = text;
        if (points > _shownPoints && _shownPoints >= 0) Pop(_points, 1.3f);
        _shownPoints = points;
    }

    /// <summary>"Plassering +11 · Dult +4 · Hopp +2 …" for one car.</summary>
    private static string Breakdown(ScoreSheet s)
    {
        string[] labels = ["Dult", "Gaver", "Hopp", "Boost", "Slipstrøm", "Over bil", "Ren runde", "Comeback"];
        var parts = new List<string>();
        if (s.Placement > 0) parts.Add($"{Loc.T("Plassering")} +{s.Placement}");
        for (int i = 0; i < labels.Length; i++)
        {
            if (s.Points[i] > 0.01f) parts.Add($"{Loc.T(labels[i])} +{s.Points[i]:0.#}");
        }

        if (s.DidNotFinish) parts.Add(Loc.T("Ikke i mål: halve stilpoeng"));
        if (s.Joker) parts.Add(Loc.T("JOKER x2"));
        return string.Join("  ·  ", parts);
    }

    private static string AwardText(RaceAward award)
    {
        (string title, string detail) = award.Kind switch
        {
            AwardKind.BumpKing => (Loc.T("Dultekongen"), Loc.Count(award.Count, "spant 1 bil", "spant {0} biler")),
            AwardKind.Unluckiest => (Loc.T("Uheldigste sjåfør"), Loc.Count(award.Count, "spant rundt 1 gang", "spant rundt {0} ganger")),
            _ => (Loc.T("Kamikaze"), Loc.Count(award.Count, "1 front mot front", "{0} front mot front")),
        };
        return $"{title}: {award.Car.Name} ({detail})";
    }

    /// <summary>Locks the results buttons while the pause menu is on top.</summary>
    public void SetInteractive(bool interactive)
    {
        var focus = interactive ? Control.FocusBehaviorRecursiveEnum.Inherited : Control.FocusBehaviorRecursiveEnum.Disabled;
        _resultButtons.FocusBehaviorRecursive = focus;
        _saveTrack.FocusBehaviorRecursive = focus;
    }

    /// <summary>The rematch button's text: next race, new championship, or ready / waiting online.</summary>
    private void UpdateRematchButton(IRaceSession session)
    {
        SeriesInfo series = session.Series;
        _resultsFooter.Text = Loc.T("Tab / piltaster flytter   ·   Enter velger");
        if (session is RaceClient client)
        {
            int ready = client.Players.Count(p => p.Ready);
            _rematch.Disabled = client.LocalReady;
            _rematch.Text = client.LocalReady
                ? Loc.F("Venter ({0}/{1})", ready, client.Players.Count)
                : Loc.F("Klar! ({0}/{1})", ready, client.Players.Count);
            return;
        }

        _rematch.Disabled = false;
        _rematch.Text = series.Length <= 1 ? Loc.T("Omkamp")
            : series.Over ? Loc.T("Nytt mesterskap")
            : Loc.F("Neste løp ({0} av {1})", series.Race + 1, series.Length);
    }

    /// <summary>The key help line and the gift hint, from the player's own keys.</summary>
    private void RefreshKeyHints()
    {
        _keysVersion = GameInput.Version;
        _help.Text = Loc.F(
            "{0} gass   {1} brems   {2}/{3} styr   {4} drift   {7} boost   {5} gave   {8} horn   {9} kamera   {6} tilbake på banen   Esc pause\nHåndkontroller: RT gass · LT brems · stikke styr · RB drift · LB boost · X gave · ↑ horn · R3 kamera · Start pause",
            GameInput.Describe(GameInput.Accelerate),
            GameInput.Describe(GameInput.Brake),
            GameInput.Describe(GameInput.SteerLeft),
            GameInput.Describe(GameInput.SteerRight),
            GameInput.Describe(GameInput.Drift),
            GameInput.Describe(GameInput.UseItem),
            GameInput.Describe(GameInput.ResetCar),
            GameInput.Describe(GameInput.Boost),
            GameInput.Describe(GameInput.Horn),
            GameInput.Describe(GameInput.CycleCamera));
        _boostKey.Text = Loc.F("BOOST  ·  {0} / LB", GameInput.Describe(GameInput.Boost).Replace("/", " / "));
        _giftKey.Text = Loc.F("GAVER  ·  {0} / X", GameInput.Describe(GameInput.UseItem).Replace("/", " / "));
    }

    /// <summary>A quick scale bounce for UI elements.</summary>
    private static void Pop(Control control, float amount)
    {
        control.PivotOffset = control.Size / 2f;
        control.Scale = Vector2.One * amount;
        Tween tween = control.CreateTween();
        tween.TweenProperty(control, "scale", Vector2.One, 0.35f).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
    }

    private Label CenteredLabel(LabelSettings settings, float top, float bottom)
    {
        var label = new Label
        {
            AnchorLeft = 0, AnchorRight = 1, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetTop = top, OffsetBottom = bottom,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            LabelSettings = settings,
        };
        AddChild(label);
        return label;
    }

    private static string FormatTime(float? seconds) =>
        seconds is { } t ? $"{(int)(t / 60)}:{t % 60:00.00}" : "–";
}

/// <summary>A small map of the track with a coloured dot per car.</summary>
public partial class Minimap : Control
{
    private Vector2[] _points = [];
    private Vector2 _start;
    private Track? _track;
    private readonly List<Vector2[]> _upper = [];
    private readonly List<Vector2[]> _tunnels = [];
    private Func<System.Numerics.Vector2, Vector2> _map = _ => Vector2.Zero;
    private readonly List<(Vector2 Position, Color Color, bool Local)> _dots = [];

    public void SetTrack(Track track)
    {
        if (track == _track) return;
        _track = track;
        ReadOnlySpan<System.Numerics.Vector2> pts = track.Points;
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (System.Numerics.Vector2 p in pts)
        {
            minX = MathF.Min(minX, p.X); maxX = MathF.Max(maxX, p.X);
            minY = MathF.Min(minY, p.Y); maxY = MathF.Max(maxY, p.Y);
        }

        const float pad = 18f;
        Vector2 size = new(230, 200);
        float scale = MathF.Min((size.X - pad * 2) / (maxX - minX), (size.Y - pad * 2) / (maxY - minY));
        Vector2 offset = new(pad + ((size.X - pad * 2) - (maxX - minX) * scale) / 2f, pad + ((size.Y - pad * 2) - (maxY - minY) * scale) / 2f);
        _map = p => offset + new Vector2((p.X - minX) * scale, (p.Y - minY) * scale);

        var mapped = new Vector2[pts.Length + 1];
        for (int i = 0; i < pts.Length; i += 1) mapped[i] = _map(pts[i]);
        mapped[^1] = mapped[0];
        _points = mapped;
        _start = _map(track.SampleAt(0f).Position);

        // The upper pass of each overpass is drawn again on top so the crossing reads as one road over the other;
        // tunnels are drawn darker.
        Vector2[] Stretch(float from, float length)
        {
            var line = new Vector2[Math.Max(2, (int)(length / 3f) + 1)];
            for (int i = 0; i < line.Length; i++) line[i] = _map(track.SampleAt(from + length * i / (line.Length - 1)).Position);
            return line;
        }

        _upper.Clear();
        _tunnels.Clear();
        foreach (Overpass o in track.Features.Overpasses) _upper.Add(Stretch(o.Center - o.HalfLength * 0.6f, o.HalfLength * 1.2f));
        foreach (Tunnel t in track.Features.Tunnels) _tunnels.Add(Stretch(t.Start, t.End - t.Start));
        QueueRedraw();
    }

    public void UpdateDots(IRaceSession session, RaceCar local)
    {
        _dots.Clear();
        foreach (RaceCar car in session.Cars)
        {
            if (car == local) continue;
            _dots.Add((_map(car.State.Position), Palette.Car(car.Look.Color), false));
        }

        _dots.Add((_map(local.State.Position), Palette.Car(local.Look.Color), true));
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_points.Length < 2) return;
        DrawPolyline(_points, UiTheme.Ink, 11f, true);
        DrawPolyline(_points, new Color(0.95f, 0.95f, 1f), 5f, true);
        foreach (Vector2[] tunnel in _tunnels) DrawPolyline(tunnel, new Color(0.55f, 0.42f, 0.28f), 5f, true);
        foreach (Vector2[] upper in _upper)
        {
            DrawPolyline(upper, UiTheme.Ink, 11f, true);
            DrawPolyline(upper, new Color(0.95f, 0.95f, 1f), 5f, true);
        }

        DrawCircle(_start, 5f, UiTheme.Ink);
        DrawCircle(_start, 3f, UiTheme.Gold);

        foreach ((Vector2 position, Color color, bool local) in _dots)
        {
            float r = local ? 8f : 6f;
            DrawCircle(position, r + 3f, local ? Colors.White : UiTheme.Ink);
            DrawCircle(position, r, color);
        }
    }
}

/// <summary>
/// Warnings for things coming at the player: an arrow at the screen edge pointing at a ball or magnet car that is
/// off screen, or a pulsing "!" over it when it is in view.
/// </summary>
public partial class ThreatArrows : Control
{
    private readonly List<Vector2> _points = [];

    public void Set(IReadOnlyList<Vector2> points)
    {
        if (_points.Count == 0 && points.Count == 0) return;
        _points.Clear();
        _points.AddRange(points);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_points.Count == 0) return;
        Vector2 size = Size;
        Vector2 centre = size / 2f;
        float pulse = 1f + 0.15f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 12f);
        var red = new Color(1f, 0.3f, 0.25f);
        const float margin = 60f;
        foreach (Vector2 p in _points)
        {
            bool inside = p.X > margin && p.X < size.X - margin && p.Y > margin && p.Y < size.Y - margin;
            if (inside)
            {
                Vector2 at = p - new Vector2(0, 46f);
                DrawCircle(at, 17f * pulse, UiTheme.Ink);
                DrawCircle(at, 13f * pulse, red);
                DrawString(UiTheme.Comic, at + new Vector2(-5f, 9f), "!", HorizontalAlignment.Left, -1, 24, Colors.White);
                continue;
            }

            // Off screen: an arrow on the edge, pointing at it.
            // The arrow stays clear of the driving cluster at the bottom.
            Vector2 direction = (p - centre).Normalized();
            float down = size.Y / 2f - 150f;
            float scale = Mathf.Min((size.X / 2f - margin) / Mathf.Max(Mathf.Abs(direction.X), 0.001f),
                (direction.Y > 0f ? down : size.Y / 2f - margin) / Mathf.Max(Mathf.Abs(direction.Y), 0.001f));
            Vector2 tip = centre + direction * scale;
            Vector2 side = new Vector2(-direction.Y, direction.X);
            // A long, narrow arrowhead with a notch, so which way it points is plain.
            Vector2[] arrow = [tip + direction * 30f * pulse, tip - direction * 14f + side * 15f, tip - direction * 4f, tip - direction * 14f - side * 15f];
            DrawColoredPolygon(arrow, UiTheme.Ink);
            Vector2[] inner = [tip + direction * 23f * pulse, tip - direction * 9f + side * 10f, tip - direction * 1f, tip - direction * 9f - side * 10f];
            DrawColoredPolygon(inner, red);
        }

        QueueRedraw();
    }
}
