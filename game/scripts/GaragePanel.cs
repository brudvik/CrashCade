using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// "Garasje": the car class (with what it is good at) and the paint pattern, stickers and wheels. Sits on the right
/// so the menu car on the podium shows every change at once. Locked parts say which trophy opens them.
/// </summary>
public partial class GaragePanel : CanvasLayer
{
    public event Action? Closed;

    /// <summary>A part was chosen: the whole new look.</summary>
    public event Action<CarLook>? LookChanged;

    private CarLook _look;
    private Label _blurb = null!;
    private Label _ratings = null!;
    private readonly List<Button> _classButtons = [];

    public void Setup(CarLook look, PlayerStats stats)
    {
        _look = look;
        Layer = 16;
        var root = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore, Theme = UiTheme.Shared };
        AddChild(root);

        var panel = new PanelContainer
        {
            AnchorLeft = 1, AnchorRight = 1, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -600, OffsetRight = -30, OffsetTop = -340, OffsetBottom = 340,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        root.AddChild(panel);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 24);
        panel.AddChild(margin);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 10);
        margin.AddChild(layout);

        layout.AddChild(new Label { Text = Loc.T("GARASJE"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(48, UiTheme.Gold, comic: true) });

        // Class: four buttons, then what the chosen one is like.
        layout.AddChild(Heading("Bilklasse"));
        var classes = new HBoxContainer();
        classes.AddThemeConstantOverride("separation", 8);
        layout.AddChild(classes);
        for (int i = 0; i < CarLook.ClassCount; i++)
        {
            var carClass = (CarClass)i;
            var button = new Button { Text = Loc.T(CarParts.ClassNames[i]), ToggleMode = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 44) };
            button.Pressed += () =>
            {
                GameAudio.Instance?.Click();
                Change(_look with { Class = carClass });
            };
            classes.AddChild(button);
            _classButtons.Add(button);
        }

        _blurb = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = Body(19) };
        layout.AddChild(_blurb);
        _ratings = new Label { LabelSettings = Body(18) };
        layout.AddChild(_ratings);

        layout.AddChild(Heading("Utseende"));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 8);
        layout.AddChild(grid);
        Part(grid, "Lakkmønster", CarParts.PatternNames, (int)look.Pattern, i => Unlocks.For((PaintPattern)i), i => Change(_look with { Pattern = (PaintPattern)i }), stats);
        Part(grid, "Klistremerke", CarParts.StickerNames, (int)look.Sticker, i => Unlocks.For((StickerKind)i), i => Change(_look with { Sticker = (StickerKind)i }), stats);
        Part(grid, "Hjul", CarParts.WheelNames, (int)look.Wheels, i => Unlocks.For((WheelStyle)i), i => Change(_look with { Wheels = (WheelStyle)i }), stats);

        layout.AddChild(new Label
        {
            Text = Loc.T("Klassene kjører like fort rundt banen, men føles forskjellige. Låste deler får du med trofeer."),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            LabelSettings = Body(16, new Color(0.75f, 0.78f, 0.95f)),
        });

        var spacer = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        layout.AddChild(spacer);
        var close = new Button { Text = Loc.T("Ferdig (Esc)"), CustomMinimumSize = new Vector2(260, 50), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        close.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            Closed?.Invoke();
        };
        layout.AddChild(close);
        ShowClass();
        Callable.From(() => _classButtons[(int)_look.Class].GrabFocus()).CallDeferred();
    }

    private void Change(CarLook look)
    {
        _look = look;
        ShowClass();
        LookChanged?.Invoke(look);
    }

    private void ShowClass()
    {
        for (int i = 0; i < _classButtons.Count; i++) _classButtons[i].SetPressedNoSignal(i == (int)_look.Class);
        _blurb.Text = Loc.T(CarParts.ClassBlurbs[(int)_look.Class]);
        (int speed, int acceleration, int turning, int weight, int drift) = CarClasses.Ratings(_look.Class);
        static string Bar(int n) => new string('●', n) + new string('○', 5 - n);
        _ratings.Text = Loc.F("Toppfart {0}   Akselerasjon {1}\nSving {2}   Vekt {3}   Drift {4}", Bar(speed), Bar(acceleration), Bar(turning), Bar(weight), Bar(drift));
    }

    /// <summary>A labelled drop-down of parts; locked ones are greyed out with the trophy that opens them.</summary>
    private static void Part(GridContainer grid, string label, string[] names, int selected, Func<int, Trophy?> unlock, Action<int> chosen, PlayerStats stats)
    {
        grid.AddChild(new Label { Text = Loc.T(label), CustomMinimumSize = new Vector2(170, 0), VerticalAlignment = VerticalAlignment.Center });
        var options = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 40) };
        for (int i = 0; i < names.Length; i++)
        {
            Trophy? trophy = unlock(i);
            bool locked = trophy != null && !trophy.IsEarned(stats);
            options.AddItem(locked ? Loc.F("{0} (låst: {1})", Loc.T(names[i]), Loc.T(trophy!.Title)) : Loc.T(names[i]));
            options.SetItemDisabled(i, locked);
            if (locked) options.SetItemTooltip(i, Trophies.Describe(trophy!));
        }

        options.Selected = Math.Clamp(selected, 0, names.Length - 1);
        options.ItemSelected += index =>
        {
            GameAudio.Instance?.Click();
            chosen((int)index);
        };
        grid.AddChild(options);
    }

    private static Label Heading(string text) => new() { Text = Loc.T(text), LabelSettings = UiTheme.Shout(26, new Color(0.55f, 0.85f, 1f)) };

    private static LabelSettings Body(int size, Color? color = null) =>
        new() { Font = UiTheme.Body, FontSize = size, FontColor = color ?? new Color(0.93f, 0.94f, 1f), OutlineSize = 4, OutlineColor = UiTheme.Ink };
}
