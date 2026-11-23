using Godot;

namespace CrashCade.Game;

public partial class MainMenu : CanvasLayer
{
    private LineEdit _name = null!;
    private LineEdit _address = null!;
    private Label _status = null!;
    private Label _steam = null!;

    public event Action? OfflineRequested;
    public event Action? HostRequested;
    public event Action? JoinRequested;
    public event Action? SettingsRequested;

    /// <summary>The bot difficulty was changed (0 easy, 1 normal, 2 hard).</summary>
    public event Action<int>? DifficultyChanged;

    /// <summary>The catch-up level was changed (a <see cref="CrashCade.Sim.CatchUpLevel"/>).</summary>
    public event Action<int>? CatchUpChanged;

    /// <summary>The number of cars in a race was changed (1 = drive alone, up to 8).</summary>
    public event Action<int>? CarCountChanged;

    /// <summary>"Trofeer" was pressed.</summary>
    public event Action? TrophiesRequested;
    public event Action? GarageRequested;

    /// <summary>Norwegian name (a <see cref="Loc"/> key) of a time-of-day choice.</summary>
    public static string TimeName(CrashCade.Sim.TimeOfDay time) => time switch
    {
        CrashCade.Sim.TimeOfDay.Night => "Natt",
        CrashCade.Sim.TimeOfDay.Evening => "Kveld",
        CrashCade.Sim.TimeOfDay.Random => "Tilfeldig tid",
        _ => "Dag",
    };

    /// <summary>Day, night or random was chosen (a <see cref="CrashCade.Sim.TimeOfDay"/>).</summary>
    public event Action<int>? TimeOfDayChanged;

    /// <summary>The track choice was changed (see <see cref="ClientSettings.Track"/>).</summary>
    public event Action<int>? TrackChanged;

    /// <summary>A track code was typed (choice "Banekode").</summary>
    public event Action<string>? TrackCodeEdited;

    /// <summary>"Ny": roll another random track.</summary>
    public event Action? NewTrackRequested;

    /// <summary>"★": save the track shown.</summary>
    public event Action? SaveTrackRequested;

    /// <summary>A saved track was picked from the list.</summary>
    public event Action<string>? SavedTrackPicked;

    /// <summary>The number of track choices before the code choice (the code choice is index <see cref="CodeChoice"/>).</summary>
    public const int CodeChoice = 4;

    /// <summary>Random bathroom: appended after the code choice in the settings, listed before it in the menu.</summary>
    public const int RandomBathroomChoice = 5;

    /// <summary>Random sandbox: appended after random bathroom in the settings, listed before the code in the menu.</summary>
    public const int RandomSandboxChoice = 6;

    /// <summary>The highest track choice there is.</summary>
    public const int LastTrackChoice = RandomSandboxChoice;

    /// <summary>The track choices (see <see cref="ClientSettings.Track"/>) in the order the menu lists them.</summary>
    private static readonly int[] TrackMenuOrder = [0, 1, 2, 3, RandomBathroomChoice, RandomSandboxChoice, CodeChoice];

    /// <summary>The theme of a "random" track choice, or null for a classic or a code.</summary>
    public static CrashCade.Sim.TrackTheme? RandomTheme(int choice) => choice switch
    {
        2 => CrashCade.Sim.TrackTheme.Playroom,
        3 => CrashCade.Sim.TrackTheme.Kitchen,
        RandomBathroomChoice => CrashCade.Sim.TrackTheme.Bathroom,
        RandomSandboxChoice => CrashCade.Sim.TrackTheme.Sandbox,
        _ => null,
    };

    /// <summary>The car's colour or hat was changed.</summary>
    public event Action<CrashCade.Sim.CarLook>? LookChanged;

    /// <summary>Races per championship was changed (1, 3 or 5).</summary>
    public event Action<int>? SeriesLengthChanged;
    public event Action? QuitRequested;
    public event Action? HowToRequested;

    private Button _play = null!;
    private TextureRect _logo = null!;

    /// <summary>Where the logo is drawn on screen (the intro's logo lands there).</summary>
    public Rect2 LogoRect
    {
        get
        {
            Rect2 rect = _logo.GetGlobalRect();
            // The menu may still be sliding in: where it will be once in place.
            rect.Position -= new Vector2(_panel.Position.X - _panelX, 0f);
            return rect;
        }
    }

    private float _panelX;

    /// <summary>Hidden while the intro plays (the intro calls <see cref="Reveal"/> as its logo flies over).</summary>
    public void HoldForIntro()
    {
        _panel.Modulate = new Color(1, 1, 1, 0);
        _logo.SelfModulate = new Color(1, 1, 1, 0);
    }

    /// <summary>Fades and slides the menu in over <paramref name="duration"/>; the logo shows when the intro's lands.</summary>
    public void Reveal(float duration)
    {
        _panelX = _panel.Position.X;
        _panel.Position = _panel.Position with { X = _panelX + 70f };
        Tween t = _panel.CreateTween().SetParallel();
        t.TweenProperty(_panel, "modulate:a", 1f, duration * 0.8f).SetTrans(Tween.TransitionType.Sine);
        t.TweenProperty(_panel, "position:x", _panelX, duration).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        t.Chain().TweenCallback(Callable.From(() => _logo.SelfModulate = Colors.White));
    }
    private Control _panel = null!;
    private OptionButton _trackChoice = null!;
    private HBoxContainer _codeRow = null!;
    private LineEdit _trackCode = null!;
    private Button _saveTrack = null!;
    private MenuButton _savedTracks = null!;
    private readonly List<string> _savedCodes = [];
    private OptionButton _hats = null!;
    private Label _nameLabel = null!;

    /// <summary>While a window (settings, how to play) is on top, Tab mustn't wander into the menu behind it.</summary>
    public void SetInteractive(bool interactive) =>
        _panel.FocusBehaviorRecursive = interactive ? Control.FocusBehaviorRecursiveEnum.Inherited : Control.FocusBehaviorRecursiveEnum.Disabled;

    public string PlayerName => _name.Text.Trim();

    /// <summary>Puts the controller/keyboard focus on "Spill".</summary>
    public void FocusDefault() => Callable.From(() => _play.GrabFocus()).CallDeferred();
    public string Address => _address.Text.Trim();

    public void Setup(ClientSettings settings)
    {
        // The whole height of the screen on the right, wide enough for two settings side by side.
        var panel = new PanelContainer
        {
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0f, AnchorBottom = 1f,
            OffsetLeft = -630, OffsetRight = -28, OffsetTop = 18, OffsetBottom = -18,
        };
        panel.Theme = UiTheme.Shared;
        AddChild(panel);
        _panel = panel;

        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right" }) margin.AddThemeConstantOverride($"margin_{side}", 14);
        foreach (string side in new[] { "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 8);
        panel.AddChild(margin);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 8);
        margin.AddChild(layout);

        // Header: the logo with the tagline under it.
        var logo = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://assets/logo/crashcade-logo.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(0, 84),
            RotationDegrees = -2f,
        };
        layout.AddChild(logo);
        _logo = logo;
        logo.Resized += () => logo.PivotOffset = logo.Size / 2f;
        logo.Ready += () =>
        {
            Tween tween = logo.CreateTween().SetLoops();
            tween.TweenProperty(logo, "scale", new Vector2(1.05f, 1.05f), 0.6f).SetTrans(Tween.TransitionType.Sine);
            tween.TweenProperty(logo, "scale", Vector2.One, 0.6f).SetTrans(Tween.TransitionType.Sine);
        };
        layout.AddChild(new Label { Text = Loc.T("Kaosracing i lekerommet!"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(20, UiTheme.Gold) });

        // The driver: name, title, trophies; the car's colour, hat and the garage.
        VBoxContainer driver = Section(layout, "Sjåfør", out _nameLabel);
        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 8);
        _name = new LineEdit { Text = settings.Name, PlaceholderText = Loc.T("Hva skal de andre se?"), MaxLength = 16, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        nameRow.AddChild(_name);
        Button trophies = MakeButton(Loc.T("★ Trofeer"), () => TrophiesRequested?.Invoke());
        trophies.TooltipText = Loc.T("Titler og hatter du kan låse opp");
        nameRow.AddChild(trophies);
        driver.AddChild(nameRow);
        HBoxContainer lookRow = LookRow(settings.Look);
        Button garage = MakeButton(Loc.T("Garasje"), () => GarageRequested?.Invoke());
        garage.TooltipText = Loc.T("Bilklasse, lakkmønster, klistremerker og hjul");
        lookRow.AddChild(garage);
        driver.AddChild(lookRow);

        // The race: track (and code), then the rest two by two.
        VBoxContainer race = Section(layout, "Løpet", out _);
        race.AddChild(TrackRows(settings));
        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 8);
        race.AddChild(grid);

        void Setting(string label, Control option)
        {
            grid.AddChild(new Label { Text = Loc.T(label), CustomMinimumSize = new Vector2(LabelWidth, 0), LabelSettings = SettingLabel });
            option.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            grid.AddChild(option);
        }

        Setting("Bots", Options(["Lett", "Normal", "Vanskelig"], settings.BotDifficulty, level => DifficultyChanged?.Invoke(level), "Hvor flinke botene er"));
        var carCounts = new string[CrashCade.Net.Protocol.MaxPlayers];
        carCounts[0] = "Bare meg";
        for (int n = 2; n <= carCounts.Length; n++) carCounts[n - 1] = Loc.F("{0} biler", n);
        Setting("Biler", Options(carCounts, Math.Clamp(settings.CarCount, 1, carCounts.Length) - 1, index => CarCountChanged?.Invoke(index + 1), "Hvor mange biler i løpet (bots fyller opp)"));

        CrashCade.Sim.CatchUpLevel[] catchUpOrder = CrashCade.Sim.CatchUpPresets.MenuOrder;
        int catchUpIndex = Math.Max(0, Array.IndexOf(catchUpOrder, CrashCade.Sim.CatchUpPresets.From(settings.CatchUp)));
        Setting("Innhenting", Options(["Av", "Litt", "Normal", "Mye"], catchUpIndex, index => CatchUpChanged?.Invoke((int)catchUpOrder[index]), "Medvind for dem som ligger bak"));
        int[] lengths = [1, 3, 5];
        Setting("Løp", Options(["1", "3", "5"], Math.Max(0, Array.IndexOf(lengths, settings.SeriesLength)), index => SeriesLengthChanged?.Invoke(lengths[index]), "Løp i mesterskapet"));

        // Menu order differs from the enum (Evening was appended).
        CrashCade.Sim.TimeOfDay[] timeOrder = [CrashCade.Sim.TimeOfDay.Day, CrashCade.Sim.TimeOfDay.Evening, CrashCade.Sim.TimeOfDay.Night, CrashCade.Sim.TimeOfDay.Random];
        Setting("Tid", Options(timeOrder.Select(TimeName).ToArray(), Math.Max(0, Array.IndexOf(timeOrder, CrashCade.Sim.TimeOfDayRules.From((byte)settings.TimeOfDay))),
            index => TimeOfDayChanged?.Invoke((int)timeOrder[index]), "Tid på døgnet: om kvelden står sola lavt, om natta har bilene lykter og rommet er mørkt"));

        // Play: alone (big), or with friends: host, or join by room code / address.
        _play = MakeButton(Loc.T("Spill"), () => OfflineRequested?.Invoke());
        _play.ThemeTypeVariation = "PlayButton";
        _play.CustomMinimumSize = new Vector2(0, 58);
        layout.AddChild(_play);

        var friends = new HBoxContainer();
        friends.AddThemeConstantOverride("separation", 8);
        Button host = MakeButton(Loc.T("Spill med venner"), () => HostRequested?.Invoke());
        host.TooltipText = Loc.T("Lag et rom andre kan bli med i");
        friends.AddChild(host);
        _address = new LineEdit { Text = settings.Address, PlaceholderText = Loc.T("Romkode eller IP-adresse"), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        friends.AddChild(_address);
        friends.AddChild(MakeButton(Loc.T("Bli med"), () => JoinRequested?.Invoke()));
        layout.AddChild(friends);

        _status = new Label { Visible = false, AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = new LabelSettings { FontSize = 15, FontColor = new Color(1f, 0.75f, 0.4f) } };
        layout.AddChild(_status);

        // Pushes the footer to the bottom.
        layout.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });

        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 8);
        foreach ((string text, Action action) in new (string, Action)[]
                 {
                     ("Slik spiller du", () => HowToRequested?.Invoke()),
                     ("Innstillinger", () => SettingsRequested?.Invoke()),
                     ("Avslutt", () => QuitRequested?.Invoke()),
                 })
        {
            Button button = MakeButton(Loc.T(text), action);
            button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            button.AddThemeFontSizeOverride("font_size", 19);
            bottom.AddChild(button);
        }

        layout.AddChild(bottom);

        _steam = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = new LabelSettings { FontSize = 13, FontColor = new Color(0.7f, 0.8f, 0.9f) } };
        layout.AddChild(_steam);

        string version = ProjectSettings.GetSetting("application/config/version", "0").AsString();
        layout.AddChild(new Label
        {
            Text = Loc.F("Spill og musikk av Kjell Arne Brudvik") + "   ·   " + Loc.F("v{0}  ·  protokoll {1}", version, CrashCade.Net.Protocol.Version),
            HorizontalAlignment = HorizontalAlignment.Center,
            LabelSettings = new LabelSettings { FontSize = 13, FontColor = new Color(0.62f, 0.64f, 0.78f) },
        });
    }

    private const int LabelWidth = 104;

    private static readonly LabelSettings SettingLabel = new() { FontSize = 18, FontColor = new Color(0.85f, 0.87f, 1f), OutlineSize = 4, OutlineColor = UiTheme.Ink };

    /// <summary>A card with a heading; returns the box to put the section's rows in.</summary>
    private static VBoxContainer Section(VBoxContainer parent, string title, out Label heading)
    {
        var card = new PanelContainer { ThemeTypeVariation = "Card" };
        parent.AddChild(card);
        var inner = new MarginContainer();
        inner.AddThemeConstantOverride("margin_top", 4);
        inner.AddThemeConstantOverride("margin_bottom", 6);
        card.AddChild(inner);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        inner.AddChild(box);
        heading = new Label { Text = Loc.T(title), LabelSettings = UiTheme.Shout(18, UiTheme.Gold) };
        box.AddChild(heading);
        return box;
    }

    /// <summary>A settings drop-down that keeps its width whatever its longest choice is.</summary>
    private static OptionButton Options(string[] items, int selected, Action<int> changed, string? tooltip = null)
    {
        var options = new OptionButton
        {
            ThemeTypeVariation = "Select",
            FitToLongestItem = false,
            ClipText = true,
            CustomMinimumSize = new Vector2(0, 40),
            TooltipText = tooltip == null ? "" : Loc.T(tooltip),
        };
        foreach (string item in items) options.AddItem(Loc.T(item));
        options.Selected = Math.Clamp(selected, 0, items.Length - 1);
        options.ItemSelected += index =>
        {
            GameAudio.Instance?.Click();
            changed((int)index);
        };
        return options;
    }

    public void SetStatus(string text)
    {
        _status.Text = Loc.T(text);
        _status.Visible = text.Length > 0;
    }

    /// <summary>Hats a trophy hasn't unlocked yet are greyed out with what it takes; the title goes next to "Navn".</summary>
    public void ShowProgress(PlayerStats stats)
    {
        for (int i = 0; i < _hats.ItemCount; i++)
        {
            var hat = (CrashCade.Sim.HatKind)i;
            Trophy? unlock = Trophies.UnlockFor(hat);
            bool locked = unlock != null && !unlock.IsEarned(stats);
            _hats.SetItemText(i, locked ? Loc.F("{0} (låst)", Loc.T(CarHats.NameOf(hat))) : Loc.T(CarHats.NameOf(hat)));
            _hats.SetItemDisabled(i, locked);
            _hats.SetItemTooltip(i, locked ? Trophies.Describe(unlock!) : "");
        }

        _nameLabel.Text = stats.Title is { } title ? Loc.T("Sjåfør") + "  ·  «" + Loc.T(title) + "»" : Loc.T("Sjåfør");
    }

    public void SetSteamStatus(string text) => _steam.Text = Loc.T(text);

    /// <summary>"Bil:" with a colour drop-down (a swatch for each colour) and a hat drop-down.</summary>
    private HBoxContainer LookRow(CrashCade.Sim.CarLook look)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);

        var colors = new OptionButton { ThemeTypeVariation = "Select", FitToLongestItem = false, ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40), TooltipText = Loc.T("Farge") };
        for (int i = 0; i < CrashCade.Sim.CarLook.ColorCount; i++)
        {
            Image swatch = Image.CreateEmpty(22, 22, false, Image.Format.Rgba8);
            swatch.Fill(UiTheme.Ink);
            swatch.FillRect(new Rect2I(2, 2, 18, 18), Palette.Car(i));
            colors.AddIconItem(ImageTexture.CreateFromImage(swatch), Loc.T(Palette.Names[i]));
        }

        var hats = new OptionButton { ThemeTypeVariation = "Select", FitToLongestItem = false, ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40), TooltipText = Loc.T("Lue") };
        for (int i = 0; i < CrashCade.Sim.CarLook.HatCount; i++) hats.AddItem(Loc.T(CarHats.NameOf((CrashCade.Sim.HatKind)i)));
        _hats = hats;

        colors.Selected = look.Color;
        hats.Selected = (int)look.Hat;
        void Changed()
        {
            GameAudio.Instance?.Click();
            LookChanged?.Invoke(new CrashCade.Sim.CarLook((byte)colors.Selected, (CrashCade.Sim.HatKind)hats.Selected));
        }

        colors.ItemSelected += _ => Changed();
        hats.ItemSelected += _ => Changed();
        row.AddChild(colors);
        row.AddChild(hats);
        return row;
    }

    /// <summary>
    /// "Bane:" with the classics, a random track of each theme and a track code; under it, for the last three,
    /// the code of the track (typed, or the random one coming up), a button for a new random one, ★ to save it
    /// and the list of saved tracks.
    /// </summary>
    private VBoxContainer TrackRows(ClientSettings settings)
    {
        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 6);
        int trackIndex = Math.Max(0, Array.IndexOf(TrackMenuOrder, settings.Track));
        var trackRow = new HBoxContainer();
        trackRow.AddThemeConstantOverride("separation", 10);
        trackRow.AddChild(new Label { Text = Loc.T("Bane"), CustomMinimumSize = new Vector2(LabelWidth, 0), LabelSettings = SettingLabel });
        _trackChoice = Options(["Lekerommet", "Kjøkkenet", "Tilfeldig lekerom", "Tilfeldig kjøkken", "Tilfeldig bad", "Tilfeldig sandkasse", "Banekode"], trackIndex, index => TrackChanged?.Invoke(TrackMenuOrder[index]));
        _trackChoice.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        trackRow.AddChild(_trackChoice);
        rows.AddChild(trackRow);

        _codeRow = new HBoxContainer();
        _codeRow.AddThemeConstantOverride("separation", 8);
        _codeRow.AddChild(new Control { CustomMinimumSize = new Vector2(LabelWidth + 2, 0) });
        _trackCode = new LineEdit { PlaceholderText = "L1-7KQ2MX", MaxLength = 12, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
        _trackCode.TextChanged += text => TrackCodeEdited?.Invoke(text);
        _codeRow.AddChild(_trackCode);
        Button roll = MakeButton(Loc.T("Ny"), () => NewTrackRequested?.Invoke());
        roll.TooltipText = Loc.T("En ny tilfeldig bane");
        _codeRow.AddChild(roll);
        _saveTrack = MakeButton("★", () => SaveTrackRequested?.Invoke());
        _saveTrack.TooltipText = Loc.T("Lagre banen");
        _codeRow.AddChild(_saveTrack);
        _savedTracks = new MenuButton { Text = Loc.T("Lagrede"), Flat = false, CustomMinimumSize = new Vector2(0, 40), TooltipText = Loc.T("Baner du har lagret") };
        _savedTracks.GetPopup().IdPressed += id =>
        {
            GameAudio.Instance?.Click();
            if (id >= 0 && id < _savedCodes.Count) SavedTrackPicked?.Invoke(_savedCodes[(int)id]);
        };
        _codeRow.AddChild(_savedTracks);
        rows.AddChild(_codeRow);
        return rows;
    }

    /// <summary>Shows the track choice and, for the generated ones, its code and whether it is saved.</summary>
    public void ShowTrack(int choice, string code, bool editable, bool saved, IReadOnlyList<(string Code, string Label)> savedTracks)
    {
        int index = Math.Max(0, Array.IndexOf(TrackMenuOrder, choice));
        if (_trackChoice.Selected != index) _trackChoice.Selected = index;
        _codeRow.Visible = choice >= 2;
        if (_trackCode.Text != code && (!editable || !_trackCode.HasFocus())) _trackCode.Text = code;
        _trackCode.Editable = editable;
        _saveTrack.Disabled = saved || code.Length == 0;
        _saveTrack.Text = saved ? Loc.T("Lagret") : "★";

        _savedCodes.Clear();
        PopupMenu popup = _savedTracks.GetPopup();
        popup.Clear();
        foreach ((string savedCode, string label) in savedTracks)
        {
            popup.AddItem(label, _savedCodes.Count);
            _savedCodes.Add(savedCode);
        }

        _savedTracks.Disabled = _savedCodes.Count == 0;
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 40) };
        button.Pressed += () => GameAudio.Instance?.Click();
        button.Pressed += onPressed;
        return button;
    }
}
