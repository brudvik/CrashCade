using CrashCade.Net;
using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// The race HUD in cartoon style: a bouncy position badge (gold/silver/bronze), lap counter, big comic
/// countdown, "LAST LAP" banner, drift/boost meter, minimap and the results panel.
/// </summary>
public partial class Hud : CanvasLayer
{
    private static readonly Color Tier0 = new(0.75f, 0.75f, 0.8f);
    private static readonly Color Tier1 = new(0.35f, 0.85f, 1f);
    private static readonly Color Tier2 = new(1f, 0.6f, 0.15f);

    private Label _position = null!;
    private Label _positionTotal = null!;
    private Label _lap = null!;
    private Label _times = null!;
    private Label _speed = null!;
    private Label _center = null!;
    private Label _subCenter = null!;
    private Panel _driftMeter = null!;
    private ColorRect _driftFill = null!;
    private PanelContainer _results = null!;
    private GridContainer _resultsGrid = null!;
    private Label _resultsFooter = null!;
    private VBoxContainer _awards = null!;
    private Minimap _minimap = null!;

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

        _lap = new Label { Position = new Vector2(130, 18), LabelSettings = UiTheme.Shout(36, Colors.White) };
        AddChild(_lap);
        _times = new Label { Position = new Vector2(132, 62), LabelSettings = UiTheme.Shout(18, new Color(0.9f, 0.92f, 1f)) };
        AddChild(_times);

        _speed = new Label
        {
            AnchorLeft = 1, AnchorRight = 1, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = -300, OffsetRight = -28, OffsetTop = -96, OffsetBottom = -24,
            HorizontalAlignment = HorizontalAlignment.Right,
            LabelSettings = UiTheme.Shout(46, Colors.White, comic: true),
        };
        AddChild(_speed);

        _minimap = new Minimap
        {
            AnchorLeft = 1, AnchorRight = 1,
            OffsetLeft = -250, OffsetRight = -20, OffsetTop = 18, OffsetBottom = 218,
        };
        AddChild(_minimap);

        _center = CenteredLabel(UiTheme.Shout(150, Colors.White, comic: true), -330, -130);
        _subCenter = CenteredLabel(UiTheme.Shout(34, UiTheme.Gold), -130, -80);

        AddChild(new Label
        {
            Text = "W/↑ gass   S/↓ brems   A D/← → styr   Mellomrom/Shift drift (eller brems + sving)\nR tilbake på banen   F1/Tab tuning   M musikk   F3 FPS   Esc til menyen   •   Håndkontroller: RT/LT, venstre stikke, RB drift",
            LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 15, OutlineSize = 5, OutlineColor = UiTheme.Ink, FontColor = new Color(1, 1, 1, 0.9f) },
            AnchorTop = 1, AnchorBottom = 1, OffsetTop = -50, OffsetLeft = 24,
        });

        BuildDriftMeter();
        BuildResults();
    }

    public void SetTrack(Track track) => _minimap.SetTrack(track);

    public void UpdateFrom(IRaceView race, RaceCar player, string rematchHint, IRaceSession session)
    {
        _resultsFooter.Text = rematchHint;
        CarState s = player.State;
        _speed.Text = $"{Mathf.RoundToInt(s.Velocity.Length() * 3.6f)} KM/T";

        int count = race.Standings().Count;
        int position = StablePosition(race.PositionOf(player));
        _position.Text = position.ToString();
        _position.LabelSettings.FontColor = UiTheme.PositionColor(position);
        _positionTotal.Text = $"AV {count}";

        int lap = Math.Min(player.Laps.LapsCompleted + 1, race.Laps);
        if (lap != _shownLap)
        {
            _shownLap = lap;
            Pop(_lap, 1.35f);
        }

        _lap.Text = $"RUNDE {lap}/{race.Laps}";
        _times.Text = $"{FormatTime(race.RaceTime)}   Beste: {FormatTime(player.BestLapTime)}";

        UpdateCenterText(race, player, position);
        UpdateDriftMeter(player);
        UpdateResults(race, player, session.Cars);
        _minimap.UpdateDots(session, player);
    }

    private void BuildDriftMeter()
    {
        var style = new StyleBoxFlat { BgColor = new Color(0.08f, 0.06f, 0.14f, 0.85f), BorderColor = UiTheme.Ink };
        style.SetCornerRadiusAll(12);
        style.SetBorderWidthAll(4);
        _driftMeter = new Panel
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = -170, OffsetRight = 170, OffsetTop = -112, OffsetBottom = -86,
            ClipContents = true,
        };
        _driftMeter.AddThemeStyleboxOverride("panel", style);
        AddChild(_driftMeter);
        _driftFill = new ColorRect { AnchorBottom = 1, OffsetLeft = 4, OffsetTop = 4, OffsetBottom = -4 };
        _driftMeter.AddChild(_driftFill);
    }

    private void BuildResults()
    {
        _results = new PanelContainer
        {
            AnchorLeft = 1, AnchorRight = 1, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -520, OffsetRight = -40, OffsetTop = -250, OffsetBottom = 250,
            Visible = false,
            Theme = UiTheme.Shared,
        };
        AddChild(_results);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 14);
        _results.AddChild(layout);
        layout.AddChild(new Label { Text = "RESULTATER", HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(48, UiTheme.Gold, comic: true) });
        _resultsGrid = new GridContainer { Columns = 3, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _resultsGrid.AddThemeConstantOverride("h_separation", 24);
        _resultsGrid.AddThemeConstantOverride("v_separation", 6);
        layout.AddChild(_resultsGrid);
        _awards = new VBoxContainer();
        layout.AddChild(_awards);
        _resultsFooter = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = UiTheme.Shout(20, Colors.White) };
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
                center = "LEKEROMMET";
                sub = "Gjør deg klar!";
                color = UiTheme.Accent;
                break;
            case RacePhase.Countdown:
                center = Mathf.CeilToInt(race.CountdownRemaining).ToString();
                color = Mathf.CeilToInt(race.CountdownRemaining) switch { 3 => new Color(1f, 0.35f, 0.3f), 2 => UiTheme.Accent, _ => UiTheme.Gold };
                break;
            case RacePhase.Racing when race.PhaseTime < 1f:
                center = "KJØR!";
                color = UiTheme.Go;
                break;
            case RacePhase.Racing when player.Finished:
                center = position == 1 ? "SEIER!" : $"{position}. PLASS!";
                color = UiTheme.PositionColor(position);
                sub = race.GraceRemaining is { } wait ? $"Venter på de andre … {Mathf.CeilToInt(wait)}" : "";
                break;
            case RacePhase.Racing when race.GraceRemaining is { } left:
                sub = $"Løpet avsluttes om {Mathf.CeilToInt(left)}!";
                break;
            case RacePhase.Racing when player.Laps.LapsCompleted == race.Laps - 1 && race.Laps > 1 && race.PhaseTime > 1f:
                center = player.CurrentLapTime < 2f ? "SISTE RUNDE!" : "";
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
        _driftMeter.Visible = s.Drifting || s.BoostTime > 0f;
        float fill = s.Drifting ? Mathf.Clamp(s.DriftTime / p.DriftTier2Time, 0f, 1f) : s.BoostTime / Mathf.Max(p.BoostDurationTier2, 0.01f);
        _driftFill.AnchorRight = fill;
        _driftFill.OffsetRight = -4f * (1f - fill);
        _driftFill.Color = s.Drifting
            ? s.DriftTier(p) switch { 2 => Tier2, 1 => Tier1, _ => Tier0 }
            : new Color(1f, 0.45f, 0.2f);
    }

    private void UpdateResults(IRaceView race, RaceCar player, IReadOnlyList<RaceCar> cars)
    {
        bool finished = race.Phase == RacePhase.Finished;
        _results.Visible = finished;
        _speed.Visible = !finished;
        _minimap.Visible = !finished;
        _lap.Visible = !finished;
        _times.Visible = !finished;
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

        foreach (Node child in _resultsGrid.GetChildren()) child.QueueFree();
        foreach (Node child in _awards.GetChildren()) child.QueueFree();
        foreach (RaceAward award in RaceAwards.Compute(cars))
        {
            _awards.AddChild(new Label
            {
                Text = $"★ {award.Title}: {award.Car.Name} ({award.Detail})",
                HorizontalAlignment = HorizontalAlignment.Center,
                LabelSettings = UiTheme.Shout(20, UiTheme.Gold),
            });
        }

        foreach (RaceStanding st in race.Standings())
        {
            bool me = st.Car == player;
            Color color = me ? UiTheme.Accent : Colors.White;
            string time = st.FinishTime is { } t ? FormatTime(t) : $"DNF ({st.LapsCompleted}/{race.Laps})";
            _resultsGrid.AddChild(new Label { Text = $"{st.Position}.", LabelSettings = UiTheme.Shout(30, UiTheme.PositionColor(st.Position), comic: true) });
            _resultsGrid.AddChild(new Label { Text = st.Car.Name, LabelSettings = UiTheme.Shout(26, color) });
            _resultsGrid.AddChild(new Label { Text = time, LabelSettings = UiTheme.Shout(26, color), HorizontalAlignment = HorizontalAlignment.Right });
        }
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
        QueueRedraw();
    }

    public void UpdateDots(IRaceSession session, RaceCar local)
    {
        _dots.Clear();
        foreach (RaceCar car in session.Cars)
        {
            if (car == local) continue;
            _dots.Add((_map(car.State.Position), Palette.Car(session.ColorIndexOf(car)), false));
        }

        _dots.Add((_map(local.State.Position), Palette.Car(session.ColorIndexOf(local)), true));
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_points.Length < 2) return;
        DrawPolyline(_points, UiTheme.Ink, 11f, true);
        DrawPolyline(_points, new Color(0.95f, 0.95f, 1f), 5f, true);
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
