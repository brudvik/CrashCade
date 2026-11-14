using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

public partial class Hud : CanvasLayer
{
    private static readonly Color Tier0 = new(0.7f, 0.7f, 0.75f);
    private static readonly Color Tier1 = new(0.35f, 0.8f, 1f);
    private static readonly Color Tier2 = new(1f, 0.55f, 0.15f);

    private Label _speed = null!;
    private Label _laps = null!;
    private ColorRect _driftFill = null!;
    private Control _driftMeter = null!;

    public override void _Ready()
    {
        var big = new LabelSettings { FontSize = 34, OutlineSize = 8, OutlineColor = new Color(0, 0, 0, 0.8f) };
        var normal = new LabelSettings { FontSize = 20, OutlineSize = 6, OutlineColor = new Color(0, 0, 0, 0.8f) };
        var small = new LabelSettings { FontSize = 15, OutlineSize = 5, OutlineColor = new Color(0, 0, 0, 0.8f) };

        _speed = new Label { Position = new Vector2(24, 16), LabelSettings = big };
        AddChild(_speed);

        _laps = new Label { Position = new Vector2(24, 64), LabelSettings = normal };
        AddChild(_laps);

        var help = new Label
        {
            Text = "W/↑ gass   S/↓ brems   A D/← → styr   Mellomrom/Shift drift (eller brems + sving)\nR tilbake på banen   F1/Tab tuning   Esc avslutt   •   Håndkontroller: RT/LT, venstre stikke, RB drift",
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
    }

    public void UpdateFrom(RaceCar car)
    {
        CarState s = car.State;
        _speed.Text = $"{Mathf.RoundToInt(s.Velocity.Length() * 3.6f)} km/t";

        string current = car.LapTimerRunning ? FormatTime(car.CurrentLapTime) : "kjør over startstreken";
        _laps.Text = $"Runde {car.Laps.LapsCompleted + 1}   {current}\n"
                   + $"Forrige {FormatTime(car.LastLapTime)}   Beste {FormatTime(car.BestLapTime)}";

        CarParams p = car.Params;
        _driftMeter.Visible = s.Drifting || s.BoostTime > 0f;
        float fill = s.Drifting ? Mathf.Clamp(s.DriftTime / p.DriftTier2Time, 0f, 1f) : s.BoostTime / Mathf.Max(p.BoostDurationTier2, 0.01f);
        _driftFill.AnchorRight = fill;
        _driftFill.OffsetRight = 0;
        _driftFill.Color = s.Drifting
            ? s.DriftTier(p) switch { 2 => Tier2, 1 => Tier1, _ => Tier0 }
            : new Color(1f, 0.4f, 0.2f);
    }

    private static string FormatTime(float? seconds) =>
        seconds is { } t ? $"{(int)(t / 60)}:{t % 60:00.000}" : "–";
}
