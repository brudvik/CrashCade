using Godot;

namespace CrashCade.Game;

/// <summary>
/// The settings window: language and HUD options, sound levels, display mode and keyboard keys. Edits the
/// <see cref="ClientSettings"/> it was given in place and raises <see cref="Changed"/> after each change, so the
/// game can apply and save it. A language change also raises <see cref="LanguageChanged"/>: the menus are
/// built with their text, so the game rebuilds them.
/// </summary>
public partial class SettingsPanel : CanvasLayer
{
    private static readonly Vector2I[] Resolutions =
    [
        new(1280, 720), new(1366, 768), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3840, 2160),
    ];

    private ClientSettings _settings = null!;
    private TabContainer _tabs = null!;
    private readonly List<(string Action, int Slot, Button Button)> _keyButtons = [];
    private (string Action, int Slot, Button Button)? _capturing;
    private ulong _capturedFrame;

    public event Action? Changed;
    public event Action? LanguageChanged;
    public event Action? Closed;

    /// <summary>Waiting for a key, or took one this frame (so Esc doesn't also close the window).</summary>
    public bool Busy => _capturing != null || _capturedFrame == Engine.GetProcessFrames();

    public int CurrentTab => _tabs.CurrentTab;

    public void Setup(ClientSettings settings, int tab = 0)
    {
        _settings = settings;
        Layer = 15;

        var root = new Control { Theme = UiTheme.Shared, AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(root);
        root.AddChild(new ColorRect { Color = new Color(0.04f, 0.03f, 0.08f, 0.6f), AnchorRight = 1, AnchorBottom = 1 });

        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -400, OffsetRight = 400, OffsetTop = -330, OffsetBottom = 330,
        };
        root.AddChild(panel);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 22);
        panel.AddChild(margin);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 14);
        margin.AddChild(layout);

        layout.AddChild(new Label { Text = Loc.T("INNSTILLINGER"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(48, UiTheme.Gold, comic: true) });

        layout.AddChild(SmallLabel(Loc.T("Tab / piltaster: flytt   ·   Enter: velg   ·   PgUp / PgDn: bytt fane   ·   Esc: lukk")));

        _tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, TabFocusMode = Control.FocusModeEnum.All };
        layout.AddChild(_tabs);
        AddTab(GeneralTab(), "Generelt");
        AddTab(SoundTab(), "Lyd");
        AddTab(DisplayTab(), "Skjerm");
        AddTab(ControlsTab(), "Kontroller");
        AddTab(BotsTab(), "Bots");
        _tabs.CurrentTab = Math.Clamp(tab, 0, _tabs.GetTabCount() - 1);

        var close = new Button { Text = Loc.T("Lukk (Esc)"), CustomMinimumSize = new Vector2(220, 44), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        close.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            Closed?.Invoke();
        };
        layout.AddChild(close);
        Callable.From(() => close.GrabFocus()).CallDeferred();
    }

    public override void _Input(InputEvent e)
    {
        // PgUp / PgDn switch tabs from anywhere in the window.
        if (_capturing == null && e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Pagedown or Key.Pageup } page)
        {
            int count = _tabs.GetTabCount();
            _tabs.CurrentTab = (_tabs.CurrentTab + (page.Keycode == Key.Pagedown ? 1 : count - 1)) % count;
            _tabs.GetTabBar().GrabFocus();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_capturing is not { } capture || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        GetViewport().SetInputAsHandled();
        _capturing = null;
        _capturedFrame = Engine.GetProcessFrames();

        Key code = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
        if (code == Key.Escape)
        {
            RefreshKeys();
            return;
        }

        GameInput.SetKey(capture.Action, capture.Slot, code is Key.Delete or Key.Backspace ? Key.None : code);
        _settings.Keys = GameInput.ExportKeys();
        RefreshKeys();
        Changed?.Invoke();
    }

    private void AddTab(Control content, string title)
    {
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 18);
        margin.AddChild(content);
        _tabs.AddChild(margin);
        _tabs.SetTabTitle(_tabs.GetTabCount() - 1, Loc.T(title));
    }

    private Control GeneralTab()
    {
        GridContainer grid = Grid();

        var language = new OptionButton();
        language.AddItem("Norsk");
        language.AddItem("English");
        language.Selected = Loc.English ? 1 : 0;
        language.ItemSelected += index =>
        {
            _settings.Language = index == 1 ? "en" : "no";
            Changed?.Invoke();
            LanguageChanged?.Invoke();
        };
        Row(grid, "Språk", language);

        Row(grid, "Vis FPS", Toggle(_settings.ShowFps, on => _settings.ShowFps = on));
        Row(grid, "Kameraristing ved smell", Toggle(_settings.CameraShake, on => _settings.CameraShake = on));

        int logs = CrashLog.Count;
        var openLogs = new Button { Text = logs > 0 ? Loc.F("Åpne mappen ({0} logger)", logs) : Loc.T("Åpne mappen") };
        openLogs.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            CrashLog.OpenFolder();
        };
        Row(grid, "Feillogger", openLogs);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 14);
        column.AddChild(grid);
        column.AddChild(SmallLabel(Loc.T("Krasjer eller hakker spillet? Feil skrives til en loggfil. Send den nyeste til den som lagde spillet.")));
        return column;
    }

    private Control SoundTab()
    {
        GridContainer grid = Grid();
        Row(grid, "Hovedvolum", Volume(_settings.MasterVolume, v => _settings.MasterVolume = v));
        Row(grid, "Musikk", Toggle(_settings.MusicOn, on => _settings.MusicOn = on));
        Row(grid, "Musikkvolum", Volume(_settings.MusicVolume, v => _settings.MusicVolume = v));
        Row(grid, "Lydeffekter", Volume(_settings.SfxVolume, v => _settings.SfxVolume = v));
        var kind = new OptionButton();
        kind.AddItem(Loc.T("Innspilte"));
        kind.AddItem(Loc.T("Syntetiske"));
        kind.Selected = _settings.RecordedSounds ? 0 : 1;
        kind.TooltipText = Loc.T("Motor, smell og klikk: innspilte lyder eller de som lages i spillet");
        kind.ItemSelected += index =>
        {
            _settings.RecordedSounds = index == 0;
            Changed?.Invoke();
        };
        Row(grid, "Motor og smell", kind);
        return grid;
    }

    private Control DisplayTab()
    {
        GridContainer grid = Grid();
        Row(grid, "Fullskjerm", Toggle(_settings.Fullscreen, on => _settings.Fullscreen = on));

        Vector2I screen = DisplayServer.ScreenGetSize();
        List<Vector2I> sizes = Resolutions.Where(r => r.X <= screen.X && r.Y <= screen.Y).ToList();
        if (sizes.Count == 0) sizes.Add(Resolutions[0]);
        var resolution = new OptionButton();
        foreach (Vector2I size in sizes) resolution.AddItem($"{size.X} × {size.Y}");
        int current = sizes.FindIndex(r => $"{r.X}x{r.Y}" == _settings.Resolution);
        resolution.Selected = current >= 0 ? current : sizes.Count - 1;
        resolution.ItemSelected += index =>
        {
            _settings.Resolution = $"{sizes[(int)index].X}x{sizes[(int)index].Y}";
            Changed?.Invoke();
        };
        Row(grid, "Oppløsning (i vindu)", resolution);

        Row(grid, "Vertikal synk (VSync)", Toggle(_settings.VSync, on => _settings.VSync = on));

        var quality = new OptionButton();
        quality.AddItem(Loc.T("Lav (raskest)"));
        quality.AddItem(Loc.T("Middels"));
        quality.AddItem(Loc.T("Høy"));
        quality.Selected = Math.Clamp(_settings.Graphics, 0, 2);
        quality.ItemSelected += index =>
        {
            _settings.Graphics = (int)index;
            Changed?.Invoke();
        };
        Row(grid, "Grafikkvalitet", quality);

        var view = new OptionButton();
        foreach (string name in FollowCamera.ViewNames) view.AddItem(Loc.T(name));
        view.Selected = Math.Clamp(_settings.Camera, 0, FollowCamera.ViewNames.Length - 1);
        view.ItemSelected += index =>
        {
            _settings.Camera = (int)index;
            Changed?.Invoke();
        };
        Row(grid, "Kamera", view);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 14);
        column.AddChild(grid);
        column.AddChild(SmallLabel(Loc.T("Hakker spillet? Prøv lavere grafikkvalitet. Lav slår av blekkstreker og skygger, tegner 3D i litt lavere oppløsning og bruker færre partikler.")));
        column.AddChild(SmallLabel(Loc.F("Bytt kamera i løpet med {0} (eller R3 på håndkontrolleren). Bakfra og førerperspektiv snur med bilen, så venstre er alltid venstre.", GameInput.Describe(GameInput.CycleCamera))));
        return column;
    }

    private Control ControlsTab()
    {
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        column.AddChild(SmallLabel(Loc.T("Klikk en tast for å endre den. Esc avbryter, Delete fjerner.")));

        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 6);
        column.AddChild(grid);
        grid.AddChild(SmallLabel(Loc.T("Handling")));
        grid.AddChild(SmallLabel(Loc.T("Tast")));
        grid.AddChild(SmallLabel(Loc.T("Alternativ")));

        foreach ((string action, string label) in GameInput.Rebindable)
        {
            grid.AddChild(new Label { Text = Loc.T(label), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            for (int slot = 0; slot < 2; slot++)
            {
                var button = new Button { CustomMinimumSize = new Vector2(170, 36) };
                button.AddThemeFontSizeOverride("font_size", 18);
                (string, int, Button) entry = (action, slot, button);
                button.Pressed += () =>
                {
                    GameAudio.Instance?.Click();
                    RefreshKeys();
                    _capturing = entry;
                    button.Text = Loc.T("Trykk en tast …");
                };
                grid.AddChild(button);
                _keyButtons.Add(entry);
            }
        }

        RefreshKeys();

        var reset = new Button { Text = Loc.T("Standardtaster"), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        reset.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            GameInput.ResetKeys();
            _settings.Keys = null;
            RefreshKeys();
            Changed?.Invoke();
        };
        column.AddChild(reset);
        column.AddChild(SmallLabel(Loc.T("Håndkontroller: RT gass, LT brems, venstre stikke styr, RB drift, X gave, Back tilbake på banen.")));

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(column);
        return scroll;
    }

    private Control BotsTab()
    {
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        column.AddChild(SmallLabel(Loc.T("Gi botene egne navn. Tomt felt gir standardnavnet. Når du hoster, ser alle navnene du velger.")));

        GridContainer grid = Grid();
        grid.AddThemeConstantOverride("v_separation", 8);
        column.AddChild(grid);
        for (int i = 0; i < CrashCade.Net.BotRoster.Count; i++)
        {
            int index = i;
            var name = new LineEdit { Text = _settings.BotName(i) ?? "", PlaceholderText = Loc.DefaultBotName(i), MaxLength = 16 };
            name.AddThemeColorOverride("font_placeholder_color", new Color(0.55f, 0.55f, 0.68f));
            name.TextChanged += text =>
            {
                string?[] names = _settings.BotNames ?? new string?[CrashCade.Net.BotRoster.Count];
                if (names.Length < CrashCade.Net.BotRoster.Count) Array.Resize(ref names, CrashCade.Net.BotRoster.Count);
                names[index] = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
                _settings.BotNames = names.All(n => n == null) ? null : names;
                Changed?.Invoke();
            };
            Row(grid, Loc.F("Bot {0}", i + 1), name);
        }

        return column;
    }

    private void RefreshKeys()
    {
        foreach ((string action, int slot, Button button) in _keyButtons)
        {
            Key[] keys = GameInput.KeysFor(action);
            button.Text = slot < keys.Length ? GameInput.KeyName(keys[slot]) : Loc.T("(ingen)");
        }
    }

    private static GridContainer Grid()
    {
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 30);
        grid.AddThemeConstantOverride("v_separation", 16);
        return grid;
    }

    private static void Row(GridContainer grid, string label, Control control)
    {
        grid.AddChild(new Label { Text = Loc.T(label), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        if (control is Button { ToggleMode: true } and not OptionButton)
        {
            control.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        }
        else
        {
            control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            control.CustomMinimumSize = new Vector2(300, 36);
        }

        grid.AddChild(control);
    }

    /// <summary>An on/off button that says which it is ("PÅ" / "AV").</summary>
    private Button Toggle(bool value, Action<bool> set)
    {
        var toggle = new Button { ToggleMode = true, ButtonPressed = value, CustomMinimumSize = new Vector2(130, 36) };
        StyleBox normal = UiTheme.Shared.GetStylebox("normal", "Button");
        toggle.AddThemeStyleboxOverride("pressed", normal);
        toggle.AddThemeStyleboxOverride("hover_pressed", UiTheme.Shared.GetStylebox("hover", "Button"));
        void Show(bool on)
        {
            toggle.Text = Loc.T(on ? "PÅ" : "AV");
            toggle.Modulate = on ? Colors.White : new Color(0.65f, 0.62f, 0.75f);
        }

        Show(value);
        toggle.Toggled += on =>
        {
            GameAudio.Instance?.Click();
            Show(on);
            set(on);
            Changed?.Invoke();
        };
        return toggle;
    }

    private HSlider Volume(float value, Action<float> set)
    {
        var slider = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.05, Value = value };
        slider.ValueChanged += v =>
        {
            set((float)v);
            Changed?.Invoke();
        };
        return slider;
    }

    private static Label SmallLabel(string text) => new()
    {
        Text = text,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 15, FontColor = new Color(0.8f, 0.85f, 1f) },
    };
}
