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
        var panel = new PanelContainer
        {
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -560, OffsetRight = -50, OffsetTop = -430, OffsetBottom = 430,
        };
        panel.Theme = UiTheme.Shared;
        AddChild(panel);
        _panel = panel;

        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 20);
        panel.AddChild(margin);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 9);
        margin.AddChild(layout);

        var logo = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://assets/logo/crashcade-logo.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(0, 112),
            RotationDegrees = -2f,
        };
        layout.AddChild(logo);
        layout.AddChild(new Label { Text = Loc.T("Kaosracing i lekerommet!"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(20, UiTheme.Gold) });
        layout.AddChild(new Label { Text = Loc.T("Spill og musikk av Kjell Arne Brudvik"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(16, new Color(0.85f, 0.88f, 1f)) });
        logo.Resized += () => logo.PivotOffset = logo.Size / 2f;
        logo.Ready += () =>
        {
            Tween tween = logo.CreateTween().SetLoops();
            tween.TweenProperty(logo, "scale", new Vector2(1.06f, 1.06f), 0.6f).SetTrans(Tween.TransitionType.Sine);
            tween.TweenProperty(logo, "scale", Vector2.One, 0.6f).SetTrans(Tween.TransitionType.Sine);
        };

        _nameLabel = new Label { Text = Loc.T("Navn") };
        layout.AddChild(_nameLabel);
        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 8);
        _name = new LineEdit { Text = settings.Name, PlaceholderText = Loc.T("Hva skal de andre se?"), MaxLength = 16, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        nameRow.AddChild(_name);
        Button trophies = MakeButton(Loc.T("★ Trofeer"), () => TrophiesRequested?.Invoke());
        trophies.TooltipText = Loc.T("Titler og hatter du kan låse opp");
        nameRow.AddChild(trophies);
        layout.AddChild(nameRow);

        layout.AddChild(LookRow(settings.Look));
        layout.AddChild(TrackRows(settings));
        HBoxContainer bots = Choice("Bots:", ["Lett", "Normal", "Vanskelig"], settings.BotDifficulty, level => DifficultyChanged?.Invoke(level));
        var cars = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40), TooltipText = Loc.T("Hvor mange biler i løpet (bots fyller opp)") };
        cars.AddItem(Loc.T("Bare meg"));
        for (int n = 2; n <= CrashCade.Net.Protocol.MaxPlayers; n++) cars.AddItem(Loc.F("{0} biler", n));
        cars.Selected = Math.Clamp(settings.CarCount, 1, CrashCade.Net.Protocol.MaxPlayers) - 1;
        cars.ItemSelected += index =>
        {
            GameAudio.Instance?.Click();
            CarCountChanged?.Invoke((int)index + 1);
        };
        bots.AddChild(cars);
        layout.AddChild(bots);
        CrashCade.Sim.CatchUpLevel[] catchUpOrder = CrashCade.Sim.CatchUpPresets.MenuOrder;
        int catchUpIndex = Math.Max(0, Array.IndexOf(catchUpOrder, CrashCade.Sim.CatchUpPresets.From(settings.CatchUp)));
        layout.AddChild(Choice("Innhenting:", ["Av", "Litt", "Normal", "Mye"], catchUpIndex, index => CatchUpChanged?.Invoke((int)catchUpOrder[index])));
        int[] lengths = [1, 3, 5];
        layout.AddChild(Choice("Løp:", ["1", "3", "5"], Math.Max(0, Array.IndexOf(lengths, settings.SeriesLength)), index => SeriesLengthChanged?.Invoke(lengths[index])));

        _play = MakeButton(Loc.T("Spill"), () => OfflineRequested?.Invoke());
        layout.AddChild(_play);
        layout.AddChild(MakeButton(Loc.T("Spill med venner"), () => HostRequested?.Invoke()));

        var join = new HBoxContainer();
        _address = new LineEdit { Text = settings.Address, PlaceholderText = Loc.T("Romkode eller IP-adresse"), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        join.AddChild(_address);
        join.AddChild(MakeButton(Loc.T("Bli med"), () => JoinRequested?.Invoke()));
        layout.AddChild(join);

        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 10);
        Button howTo = MakeButton(Loc.T("Slik spiller du"), () => HowToRequested?.Invoke());
        howTo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        bottom.AddChild(howTo);
        Button settingsButton = MakeButton(Loc.T("Innstillinger"), () => SettingsRequested?.Invoke());
        settingsButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        bottom.AddChild(settingsButton);
        Button quit = MakeButton(Loc.T("Avslutt"), () => QuitRequested?.Invoke());
        quit.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        bottom.AddChild(quit);
        layout.AddChild(bottom);

        _steam = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = new LabelSettings { FontSize = 13, FontColor = new Color(0.7f, 0.8f, 0.9f) } };
        layout.AddChild(_steam);

        _status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = new LabelSettings { FontSize = 15, FontColor = new Color(1f, 0.75f, 0.4f) } };
        layout.AddChild(_status);

        string version = ProjectSettings.GetSetting("application/config/version", "0").AsString();
        layout.AddChild(new Label
        {
            Text = Loc.F("v{0}  ·  protokoll {1}", version, CrashCade.Net.Protocol.Version),
            HorizontalAlignment = HorizontalAlignment.Right,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Bottom,
            LabelSettings = new LabelSettings { FontSize = 12, FontColor = new Color(0.6f, 0.62f, 0.75f) },
        });
    }

    public void SetStatus(string text) => _status.Text = Loc.T(text);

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

        _nameLabel.Text = stats.Title is { } title ? Loc.F("Navn  ·  «{0}»", Loc.T(title)) : Loc.T("Navn");
    }

    public void SetSteamStatus(string text) => _steam.Text = Loc.T(text);

    /// <summary>"Bil:" with a colour drop-down (a swatch for each colour) and a hat drop-down.</summary>
    private HBoxContainer LookRow(CrashCade.Sim.CarLook look)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(new Label { Text = Loc.T("Bil:"), CustomMinimumSize = new Vector2(130, 0) });

        var colors = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
        for (int i = 0; i < CrashCade.Sim.CarLook.ColorCount; i++)
        {
            Image swatch = Image.CreateEmpty(22, 22, false, Image.Format.Rgba8);
            swatch.Fill(UiTheme.Ink);
            swatch.FillRect(new Rect2I(2, 2, 18, 18), Palette.Car(i));
            colors.AddIconItem(ImageTexture.CreateFromImage(swatch), Loc.T(Palette.Names[i]));
        }

        var hats = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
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
        rows.AddChild(Choice("Bane:", ["Lekerommet", "Kjøkkenet", "Tilfeldig lekerom", "Tilfeldig kjøkken", "Tilfeldig bad", "Tilfeldig sandkasse", "Banekode"], trackIndex, index =>
        {
            TrackChanged?.Invoke(TrackMenuOrder[index]);
        }));
        _trackChoice = (OptionButton)rows.GetChild(0).GetChild(1);

        _codeRow = new HBoxContainer();
        _codeRow.AddThemeConstantOverride("separation", 8);
        _codeRow.AddChild(new Control { CustomMinimumSize = new Vector2(130, 0) });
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

    /// <summary>A label and a drop-down with a few choices.</summary>
    private static HBoxContainer Choice(string label, string[] levels, int selected, Action<int> changed)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(new Label { Text = Loc.T(label), CustomMinimumSize = new Vector2(130, 0) });
        var options = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
        foreach (string level in levels) options.AddItem(Loc.T(level));
        options.Selected = Math.Clamp(selected, 0, levels.Length - 1);
        options.ItemSelected += index =>
        {
            GameAudio.Instance?.Click();
            changed((int)index);
        };
        row.AddChild(options);
        return row;
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 40) };
        button.Pressed += () => GameAudio.Instance?.Click();
        button.Pressed += onPressed;
        return button;
    }
}
