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
    private Label _seriesLabel = null!;
    private Button _rematch = null!;
    private Button _toMenu = null!;
    private Control _resultButtons = null!;

    /// <summary>Rematch / next race / ready, from the results screen.</summary>
    public event Action? RematchRequested;

    /// <summary>Back to the main menu from the results screen.</summary>
    public event Action? MenuRequested;
    private Label _breakdown = null!;
    private Minimap _minimap = null!;
    private PanelContainer _itemSlot = null!;
    private Label _itemName = null!;
    private Label _catchUp = null!;
    private Panel _slipMeter = null!;
    private ColorRect _slipFill = null!;
    private ItemKind _shownItem;
    private Label _help = null!;
    private Label _points = null!;
    private int _shownPoints = -1;
    private Label _itemHint = null!;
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

        _lap = new Label { Position = new Vector2(130, 18), LabelSettings = UiTheme.Shout(36, Colors.White) };
        AddChild(_lap);
        _times = new Label { Position = new Vector2(132, 62), LabelSettings = UiTheme.Shout(18, new Color(0.9f, 0.92f, 1f)) };
        AddChild(_times);
        _points = new Label { Position = new Vector2(132, 88), LabelSettings = UiTheme.Shout(22, UiTheme.Gold) };
        AddChild(_points);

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

        _help = new Label
        {
            LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 15, OutlineSize = 5, OutlineColor = UiTheme.Ink, FontColor = new Color(1, 1, 1, 0.9f) },
            AnchorTop = 1, AnchorBottom = 1, OffsetTop = -50, OffsetLeft = 24,
        };
        AddChild(_help);

        BuildDriftMeter();
        BuildItemSlot();
        BuildResults();
    }

    public void SetTrack(Track track) => _minimap.SetTrack(track);

    public void UpdateFrom(IRaceView race, RaceCar player, IRaceSession session)
    {
        UpdateRematchButton(session);
        if (_keysVersion != GameInput.Version) RefreshKeyHints();
        CarState s = player.State;
        _speed.Text = Loc.F("{0} KM/T", Mathf.RoundToInt(s.Velocity.Length() * 3.6f));

        int count = race.Standings().Count;
        int position = StablePosition(race.PositionOf(player));
        _position.Text = position.ToString();
        _position.LabelSettings.FontColor = UiTheme.PositionColor(position);
        _positionTotal.Text = Loc.F("AV {0}", count);

        int lap = Math.Min(player.Laps.LapsCompleted + 1, race.Laps);
        if (lap != _shownLap)
        {
            _shownLap = lap;
            Pop(_lap, 1.35f);
        }

        _lap.Text = Loc.F("RUNDE {0}/{1}", lap, race.Laps);
        _times.Text = Loc.F("{0}   Beste: {1}", FormatTime(race.RaceTime), FormatTime(player.BestLapTime));

        UpdatePoints(player);
        UpdateCenterText(race, player, position);
        UpdateDriftMeter(player);
        UpdateItemSlot(player);
        UpdateResults(race, player, session);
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

    /// <summary>The carried gift (bottom left), the catch-up tailwind (above the speed) and the slipstream meter.</summary>
    private void BuildItemSlot()
    {
        var style = new StyleBoxFlat { BgColor = new Color(0.08f, 0.06f, 0.14f, 0.85f), BorderColor = UiTheme.Ink };
        style.SetCornerRadiusAll(16);
        style.SetBorderWidthAll(5);
        style.ContentMarginLeft = 18;
        style.ContentMarginRight = 18;
        style.ContentMarginTop = 6;
        style.ContentMarginBottom = 8;
        _itemSlot = new PanelContainer
        {
            AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = 24, OffsetTop = -150, OffsetBottom = -70,
            Visible = false,
        };
        _itemSlot.AddThemeStyleboxOverride("panel", style);
        AddChild(_itemSlot);
        var column = new VBoxContainer();
        _itemSlot.AddChild(column);
        _itemName = new Label { LabelSettings = UiTheme.Shout(34, UiTheme.Gold, comic: true) };
        column.AddChild(_itemName);
        _itemHint = new Label { LabelSettings = UiTheme.Shout(15, new Color(0.85f, 0.88f, 1f)) };
        column.AddChild(_itemHint);

        _catchUp = new Label
        {
            AnchorLeft = 1, AnchorRight = 1, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = -300, OffsetRight = -30, OffsetTop = -130, OffsetBottom = -96,
            HorizontalAlignment = HorizontalAlignment.Right,
            LabelSettings = UiTheme.Shout(24, new Color(0.45f, 0.9f, 1f)),
        };
        AddChild(_catchUp);

        var meterStyle = new StyleBoxFlat { BgColor = new Color(0.08f, 0.06f, 0.14f, 0.85f), BorderColor = UiTheme.Ink };
        meterStyle.SetCornerRadiusAll(8);
        meterStyle.SetBorderWidthAll(3);
        _slipMeter = new Panel
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 1, AnchorBottom = 1,
            OffsetLeft = -110, OffsetRight = 110, OffsetTop = -78, OffsetBottom = -64,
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
        if (s.Item != _shownItem)
        {
            _shownItem = s.Item;
            _itemSlot.Visible = s.Item != ItemKind.None;
            _itemName.Text = Loc.T(s.Item switch
            {
                ItemKind.Marbles => "KLINKEKULER",
                ItemKind.Spring => "FJÆRSPRETT",
                ItemKind.Turbo => "TURBO!",
                ItemKind.Joker => "JOKER!",
                _ => "",
            });
            _itemName.LabelSettings.FontColor = s.Item switch
            {
                ItemKind.Marbles => new Color(0.55f, 0.8f, 1f),
                ItemKind.Spring => new Color(0.6f, 1f, 0.45f),
                ItemKind.Joker => new Color(0.85f, 0.5f, 1f),
                _ => UiTheme.Gold,
            };
            if (s.Item != ItemKind.None) Pop(_itemSlot, 1.3f);
        }

        int bonus = Mathf.RoundToInt(s.CatchUp * 100f);
        _catchUp.Text = bonus >= 2 && !player.Finished ? Loc.F("MEDVIND +{0} %", bonus) : "";

        float slip = player.Params.SlipstreamTime > 0f ? s.SlipCharge / player.Params.SlipstreamTime : 0f;
        _slipMeter.Visible = slip > 0.05f;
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
                center = Loc.T("LEKEROMMET");
                sub = Loc.T("Gjør deg klar!");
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
        _driftMeter.Visible = s.Drifting || s.BoostTime > 0f;
        float fill = s.Drifting ? Mathf.Clamp(s.DriftTime / p.DriftTier2Time, 0f, 1f) : s.BoostTime / Mathf.Max(p.BoostDurationTier2, 0.01f);
        _driftFill.AnchorRight = fill;
        _driftFill.OffsetRight = -4f * (1f - fill);
        _driftFill.Color = s.Drifting
            ? s.DriftTier(p) switch { 2 => Tier2, 1 => Tier1, _ => Tier0 }
            : new Color(1f, 0.45f, 0.2f);
    }

    private void UpdateResults(IRaceView race, RaceCar player, IRaceSession session)
    {
        bool finished = race.Phase == RacePhase.Finished;
        _results.Visible = finished;
        _speed.Visible = !finished;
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
    public void SetInteractive(bool interactive) =>
        _resultButtons.FocusBehaviorRecursive = interactive ? Control.FocusBehaviorRecursiveEnum.Inherited : Control.FocusBehaviorRecursiveEnum.Disabled;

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
            "{0} gass   {1} brems   {2}/{3} styr   {4} drift (eller brems + sving)   {5} bruk gave\n{6} tilbake på banen   M musikk   F3 FPS   Esc pause   •   Håndkontroller: RT/LT, venstre stikke, RB drift, X gave, Start pause",
            GameInput.Describe(GameInput.Accelerate),
            GameInput.Describe(GameInput.Brake),
            GameInput.Describe(GameInput.SteerLeft),
            GameInput.Describe(GameInput.SteerRight),
            GameInput.Describe(GameInput.Drift),
            GameInput.Describe(GameInput.UseItem),
            GameInput.Describe(GameInput.ResetCar));
        _itemHint.Text = Loc.F("{0}: bruk", GameInput.Describe(GameInput.UseItem).Replace("/", " / ") + " / X");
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
