using Godot;

namespace CrashCade.Game;

/// <summary>
/// "Slik spiller du": driving, the gifts, the track and how points work, in short lines a child can follow.
/// Shown before the very first race, and from the main menu. Key names come from the player's own bindings.
/// </summary>
public partial class HowToPlay : CanvasLayer
{
    private Button _go = null!;

    /// <summary>Closed; true if the player pressed "Kjør!" to go on to the race.</summary>
    public event Action<bool>? Closed;

    public void Setup(bool beforeRace)
    {
        Layer = 16;
        var root = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Stop, Theme = UiTheme.Shared };
        AddChild(root);
        root.AddChild(new ColorRect { Color = new Color(0.04f, 0.03f, 0.08f, 0.7f), AnchorRight = 1, AnchorBottom = 1 });

        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -560, OffsetRight = 560, OffsetTop = -380, OffsetBottom = 380,
        };
        root.AddChild(panel);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 26);
        panel.AddChild(margin);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 12);
        margin.AddChild(layout);

        layout.AddChild(new Label { Text = Loc.T("SLIK SPILLER DU"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(52, UiTheme.Gold, comic: true) });

        var columns = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 34);
        layout.AddChild(columns);
        VBoxContainer left = Column(columns);
        VBoxContainer right = Column(columns);

        string D(string action) => GameInput.Describe(action);
        Section(left, "Kjøring", new Color(0.45f, 0.9f, 1f),
            Loc.F("{0} gass   ·   {1} brems og rygg   ·   {2}/{3} styr", D(GameInput.Accelerate), D(GameInput.Brake), D(GameInput.SteerLeft), D(GameInput.SteerRight)),
            Loc.F("Hold {0} i en sving for å drifte. Slipp for boost: jo lenger drift, jo større boost!", D(GameInput.Drift)),
            Loc.F("{0}: tilbake på banen hvis du står fast", D(GameInput.ResetCar)),
            Loc.T("Håndkontroller: RT gass · LT brems · stikke styr · RB drift · X gave · Start pause"),
            Loc.T("Menyene: Tab eller piltaster flytter, Enter velger, Esc går tilbake"));
        Section(left, "Gaver", new Color(0.85f, 0.5f, 1f),
            Loc.F("Kjør gjennom gaveeskene, og trykk {0} for å bruke gaven:", D(GameInput.UseItem)),
            Loc.T("KLINKEKULER: slipp dem bak deg, så spinner de som kjører på dem"),
            Loc.T("FJÆRSPRETT: hopp over biler og hindringer"),
            Loc.T("TURBO: full fart framover!"),
            Loc.T("JOKER: alle poengene dine i løpet teller dobbelt"));
        Section(right, "Banen", new Color(1f, 0.8f, 0.3f),
            Loc.T("Gule piler på veien gir boost"),
            Loc.T("Boka er en hopprampe"),
            Loc.T("Byggeklossene slipper bare én bil gjennom om gangen"),
            Loc.T("Blinker lysene ved togbanen? Vent på toget!"),
            Loc.T("Pass deg for den store ballen!"));
        Section(right, "Poeng", new Color(0.6f, 1f, 0.45f),
            Loc.T("Seier gir 10 poeng, men du får også poeng for å dulte andre rundt, hoppe, plukke gaver og kjøre fint."),
            Loc.T("Flest poeng vinner, ikke nødvendigvis den som kommer først!"),
            Loc.T("Ligger du bak, får du medvind og bedre gaver, så du kan ta igjen de andre."));

        _go = new Button { Text = Loc.T(beforeRace ? "Kjør!" : "Lukk (Esc)"), CustomMinimumSize = new Vector2(260, 50), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        _go.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            Closed?.Invoke(beforeRace);
        };
        layout.AddChild(_go);
        Callable.From(() => _go.GrabFocus()).CallDeferred();
    }

    private static VBoxContainer Column(HBoxContainer parent)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 6);
        parent.AddChild(column);
        return column;
    }

    private static void Section(VBoxContainer column, string title, Color color, params string[] lines)
    {
        column.AddChild(new Label { Text = Loc.T(title), LabelSettings = UiTheme.Shout(30, color, comic: true) });
        foreach (string line in lines)
        {
            column.AddChild(new Label
            {
                Text = "•  " + line,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 17, FontColor = new Color(0.93f, 0.94f, 1f), OutlineSize = 4, OutlineColor = UiTheme.Ink },
            });
        }

        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
    }
}
