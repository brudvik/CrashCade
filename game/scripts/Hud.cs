using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

public partial class Hud : CanvasLayer
{
    private static readonly Color Tier0 = new(0.7f, 0.7f, 0.75f);
    private static readonly Color Tier1 = new(0.35f, 0.8f, 1f);
    private static readonly Color Tier2 = new(1f, 0.55f, 0.15f);

    private Label _position = null!;
    private int _shownPosition;
    private int _pendingPosition;
    private float _pendingTime;
    private Label _speed = null!;
    private Label _laps = null!;
    private Label _center = null!;
    private Label _subCenter = null!;
    private ColorRect _driftFill = null!;
    private Control _driftMeter = null!;
    private PanelContainer _results = null!;
    private Label _resultsFooter = null!;
    private GridContainer _resultsGrid = null!;
    private bool _resultsShown;

    public override void _Ready()
    {
        var outline = new Color(0, 0, 0, 0.8f);
        var huge = new LabelSettings { FontSize = 120, OutlineSize = 24, OutlineColor = outline };
        var big = new LabelSettings { FontSize = 34, OutlineSize = 8, OutlineColor = outline };
        var normal = new LabelSettings { FontSize = 20, OutlineSize = 6, OutlineColor = outline };
        var small = new LabelSettings { FontSize = 15, OutlineSize = 5, OutlineColor = outline };

        _position = new Label { Position = new Vector2(24, 12), LabelSettings = new LabelSettings { FontSize = 56, OutlineSize = 12, OutlineColor = outline } };
        AddChild(_position);

        _laps = new Label { Position = new Vector2(24, 86), LabelSettings = normal };
        AddChild(_laps);

        _speed = new Label { AnchorLeft = 1, AnchorRight = 1, OffsetLeft = -240, OffsetRight = -24, OffsetTop = 16, HorizontalAlignment = HorizontalAlignment.Right, LabelSettings = big };
        AddChild(_speed);

        _center = CenteredLabel(huge, -300, -140);
        _subCenter = CenteredLabel(normal, -140, -100);

        var help = new Label
        {
            Text = "W/↑ gass   S/↓ brems   A D/← → styr   Mellomrom/Shift drift (eller brems + sving)\nR tilbake på banen   F1/Tab tuning   Esc til menyen   •   Håndkontroller: RT/LT, venstre stikke, RB drift",
            LabelSettings = small,
            AnchorTop = 1, AnchorBottom = 1, OffsetTop = -56, OffsetLeft = 24,
        };
        AddChild(help);

        _driftMeter = new Control
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = -160, OffsetRight = 160, OffsetTop = -100, OffsetBottom = -84,
        };
        AddChild(_driftMeter);
        _driftMeter.AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.5f), AnchorRight = 1, AnchorBottom = 1 });
        _driftFill = new ColorRect { AnchorBottom = 1 };
        _driftMeter.AddChild(_driftFill);

        _results = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -240, OffsetRight = 240, OffsetTop = -150, OffsetBottom = 110,
            Visible = false,
        };
        AddChild(_results);
        var resultsLayout = new VBoxContainer();
        _results.AddChild(resultsLayout);
        resultsLayout.AddChild(new Label { Text = "Resultater", HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = big });
        _resultsGrid = new GridContainer { Columns = 3, SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _resultsGrid.AddThemeConstantOverride("h_separation", 28);
        resultsLayout.AddChild(_resultsGrid);
        _resultsFooter = new Label { HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = normal };
        resultsLayout.AddChild(_resultsFooter);
    }

    public void UpdateFrom(IRaceView race, RaceCar player, string rematchHint)
    {
        _resultsFooter.Text = rematchHint;
        CarState s = player.State;
        _speed.Text = $"{Mathf.RoundToInt(s.Velocity.Length() * 3.6f)} km/t";

        int position = StablePosition(race.PositionOf(player));
        _position.Text = $"{position}/{race.Standings().Count}";

        int lap = Math.Min(player.Laps.LapsCompleted + 1, race.Laps);
        _laps.Text = $"Runde {lap}/{race.Laps}   {FormatTime(race.RaceTime)}\n"
                   + $"Forrige {FormatTime(player.LastLapTime)}   Beste {FormatTime(player.BestLapTime)}";

        UpdateCenterText(race, player, position);
        UpdateDriftMeter(player);
        UpdateResults(race, player);
    }

    /// <summary>Only shows a new race position once it has held for a moment, so side-by-side racing doesn't flicker.</summary>
    private int StablePosition(int position)
    {
        if (_shownPosition == 0 || position == _shownPosition)
        {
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
        if (_pendingTime >= 0.4f) _shownPosition = position;
        return _shownPosition;
    }

    private void UpdateCenterText(IRaceView race, RaceCar player, int position)
    {
        string center = "";
        string sub = "";

        switch (race.Phase)
        {
            case RacePhase.Countdown:
                center = Mathf.CeilToInt(race.CountdownRemaining).ToString();
                break;
            case RacePhase.Racing when race.PhaseTime < 1f:
                center = "KJØR!";
                break;
            case RacePhase.Racing when player.Finished:
                center = position == 1 ? "SEIER!" : $"{position}. plass";
                sub = race.GraceRemaining is { } wait ? $"Venter på de andre … {Mathf.CeilToInt(wait)}" : "";
                break;
            case RacePhase.Racing when race.GraceRemaining is { } left:
                sub = $"Løpet avsluttes om {Mathf.CeilToInt(left)}";
                break;
            case RacePhase.Racing when player.Laps.LapsCompleted == race.Laps - 1 && race.Laps > 1:
                sub = "SISTE RUNDE";
                break;
        }

        _center.Text = center;
        _subCenter.Text = sub;
    }

    private void UpdateDriftMeter(RaceCar player)
    {
        CarState s = player.State;
        CarParams p = player.Params;
        _driftMeter.Visible = s.Drifting || s.BoostTime > 0f;
        float fill = s.Drifting ? Mathf.Clamp(s.DriftTime / p.DriftTier2Time, 0f, 1f) : s.BoostTime / Mathf.Max(p.BoostDurationTier2, 0.01f);
        _driftFill.AnchorRight = fill;
        _driftFill.OffsetRight = 0;
        _driftFill.Color = s.Drifting
            ? s.DriftTier(p) switch { 2 => Tier2, 1 => Tier1, _ => Tier0 }
            : new Color(1f, 0.4f, 0.2f);
    }

    private void UpdateResults(IRaceView race, RaceCar player)
    {
        bool finished = race.Phase == RacePhase.Finished;
        _results.Visible = finished;
        if (!finished)
        {
            _resultsShown = false;
            return;
        }

        _center.Text = "";
        _subCenter.Text = "";
        if (_resultsShown) return;
        _resultsShown = true;

        foreach (Node child in _resultsGrid.GetChildren()) child.QueueFree();

        foreach (RaceStanding st in race.Standings())
        {
            var settings = new LabelSettings
            {
                FontSize = 24,
                FontColor = st.Car == player ? new Color(1f, 0.8f, 0.3f) : Colors.White,
            };
            string time = st.FinishTime is { } t ? FormatTime(t) : $"DNF ({st.LapsCompleted}/{race.Laps})";
            _resultsGrid.AddChild(new Label { Text = $"{st.Position}.", LabelSettings = settings });
            _resultsGrid.AddChild(new Label { Text = st.Car.Name, LabelSettings = settings });
            _resultsGrid.AddChild(new Label { Text = time, LabelSettings = settings, HorizontalAlignment = HorizontalAlignment.Right });
        }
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
        seconds is { } t ? $"{(int)(t / 60)}:{t % 60:00.000}" : "–";
}
