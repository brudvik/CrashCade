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

        Section(left, "Kjøring", new Color(0.45f, 0.9f, 1f));
        var keys = new GridContainer { Columns = 2 };
        keys.AddThemeConstantOverride("h_separation", 22);
        keys.AddThemeConstantOverride("v_separation", 10);
        left.AddChild(keys);
        KeyRow(keys, GameInput.Accelerate, "Gass");
        KeyRow(keys, GameInput.Brake, "Brems og rygg");
        KeyRow(keys, GameInput.SteerLeft, "Sving til venstre");
        KeyRow(keys, GameInput.SteerRight, "Sving til høyre");
        KeyRow(keys, GameInput.Drift, "Hold inne i svingen: bilen sklir rundt. Slipp: du får en boost!");
        KeyRow(keys, GameInput.Boost, "Fyr av en lagret boost (maks 3)");
        KeyRow(keys, GameInput.UseItem, "Bruk gaven");
        KeyRow(keys, GameInput.Horn, "Tut! Hver lue har sitt eget horn");
        KeyRow(keys, GameInput.CycleCamera, "Bytt kamera: ovenfra, bakfra eller fra førersetet");
        KeyRow(keys, GameInput.ResetCar, "Tilbake på banen");
        KeyRow(keys, "Esc", "Pause");
        left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        Lines(left, Loc.T("Håndkontroller: RT gass · LT brems · stikke styr · RB skli · LB boost · X gave · ↑ horn · R3 kamera · Start pause"));
        left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });

        Section(right, "Gaver", new Color(0.85f, 0.5f, 1f),
            Loc.F("Kjør gjennom en gaveeske. Trykk {0} for å bruke gaven.", Keys(GameInput.UseItem)),
            Loc.T("Du kan ha tre gaver. Den til venstre brukes først."),
            Loc.T("KULER og SMØR: slipp bak deg, så sklir de andre"),
            Loc.T("BALL: ruller fram og treffer bilen foran"),
            Loc.T("BOBLE: tåler ett smell"),
            Loc.T("FJÆR: hopp over biler"),
            Loc.T("TURBO: full fart!   JOKER: dobbelt poeng"),
            Loc.T("MAGNET: drar deg mot bilen foran"),
            Loc.T("BLEKK og KRYMP: rammer den som leder"),
            Loc.T("FALSK GAVE: slipp den bak deg. Den som kjører på, spinner!"));
        Section(right, "Banen", new Color(1f, 0.8f, 0.3f),
            Loc.T("Gule piler gir fart"),
            Loc.T("Boka er en hoppbakke"),
            Loc.T("Blinker lysene? Vent på toget!"),
            Loc.T("Pass deg for ballen!"),
            Loc.T("Kjøkkenet: hold deg på linjalen over spagettien!"),
            Loc.T("Smør er glatt, sirup og rivjern bremser"),
            Loc.T("Badet: hold deg på tannbørsten over badevannet. Såpe er glatt!"),
            Loc.T("Badet: pass deg for sluket og dusjen!"),
            Loc.T("Sandkassa: hopp over vannet, kjør gjennom tunnelen og pass deg for gravemaskinen!"),
            Loc.T("Velg bilklasse og utseende i garasjen. Om natta lyser lyktene opp veien."),
            Loc.T("Egget på kjøkkenet knuses: pass deg for plommen!"));
        Section(left, "Poeng", new Color(0.6f, 1f, 0.45f),
            Loc.T("Du får poeng for plassen din, for hopp, gaver og for å dulte andre."),
            Loc.T("Ligger du bak, får du hjelp til å ta igjen de andre."),
            Loc.T("Kom du sist, kjører du med det råtne egget neste løp."));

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

    private static string Keys(string action) => action == "Esc" ? "Esc" : GameInput.Describe(action).Replace("/", "  /  ");

    /// <summary>One line in the driving table: the keys (big and gold) and what they do.</summary>
    private static void KeyRow(GridContainer grid, string action, string what)
    {
        grid.AddChild(new Label
        {
            Text = Keys(action),
            CustomMinimumSize = new Vector2(190, 0),
            VerticalAlignment = VerticalAlignment.Center,
            LabelSettings = UiTheme.Shout(24, UiTheme.Gold),
        });
        grid.AddChild(new Label
        {
            Text = Loc.T(what),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            LabelSettings = BodyText(),
        });
    }

    private static LabelSettings BodyText() =>
        new() { Font = UiTheme.Body, FontSize = 20, FontColor = new Color(0.93f, 0.94f, 1f), OutlineSize = 4, OutlineColor = UiTheme.Ink };

    private static void Section(VBoxContainer column, string title, Color color, params string[] lines)
    {
        column.AddChild(new Label { Text = Loc.T(title), LabelSettings = UiTheme.Shout(30, color, comic: true) });
        Lines(column, lines);
        if (lines.Length > 0) column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
    }

    private static void Lines(VBoxContainer column, params string[] lines)
    {
        foreach (string line in lines)
        {
            column.AddChild(new Label { Text = "•  " + line, AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = BodyText() });
        }
    }
}
