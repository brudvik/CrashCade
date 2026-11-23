using Godot;

namespace CrashCade.Game;

/// <summary>
/// "Trofeer": every trophy with how far the player has come, the title it gives and the hat it unlocks.
/// Opened from the main menu.
/// </summary>
public partial class TrophyPanel : CanvasLayer
{
    public event Action? Closed;

    public void Setup(PlayerStats stats)
    {
        Layer = 16;
        var root = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Stop, Theme = UiTheme.Shared };
        AddChild(root);
        root.AddChild(new ColorRect { Color = new Color(0.04f, 0.03f, 0.08f, 0.7f), AnchorRight = 1, AnchorBottom = 1 });

        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -480, OffsetRight = 480, OffsetTop = -320, OffsetBottom = 320,
        };
        root.AddChild(panel);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 26);
        panel.AddChild(margin);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 10);
        margin.AddChild(layout);

        layout.AddChild(new Label { Text = Loc.T("TROFEER"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(52, UiTheme.Gold, comic: true) });
        int earned = Trophies.All.Count(t => t.IsEarned(stats));
        string summary = Loc.F("{0} av {1} trofeer  ·  {2} løp  ·  {3} seiere", earned, Trophies.All.Length, stats.Races, stats.Wins);
        layout.AddChild(new Label { Text = summary, HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(20, new Color(0.85f, 0.88f, 1f)) });

        var grid = new GridContainer { Columns = 3, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 22);
        grid.AddThemeConstantOverride("v_separation", 8);
        layout.AddChild(grid);
        foreach (Trophy trophy in Trophies.All)
        {
            bool done = trophy.IsEarned(stats);
            Color color = done ? UiTheme.Gold : new Color(0.6f, 0.62f, 0.75f);
            grid.AddChild(new Label { Text = (done ? "★ " : "") + Loc.T(trophy.Title), CustomMinimumSize = new Vector2(230, 0), LabelSettings = UiTheme.Shout(24, color) });
            string what = Trophies.Describe(trophy);
            List<string> opens = Unlocks.OpenedBy(trophy);
            if (opens.Count > 0) what += "  ·  " + Loc.F("låser opp: {0}", string.Join(", ", opens));
            grid.AddChild(new Label
            {
                Text = what,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
                LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 19, FontColor = new Color(0.93f, 0.94f, 1f), OutlineSize = 4, OutlineColor = UiTheme.Ink },
            });
            grid.AddChild(new Label
            {
                Text = done ? Loc.T("Klart!") : $"{Math.Min(trophy.Count(stats), trophy.Goal)}/{trophy.Goal}",
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                CustomMinimumSize = new Vector2(80, 0),
                LabelSettings = UiTheme.Shout(22, done ? UiTheme.Go : Colors.White),
            });
        }

        var close = new Button { Text = Loc.T("Lukk (Esc)"), CustomMinimumSize = new Vector2(260, 50), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        close.Pressed += () =>
        {
            GameAudio.Instance?.Click();
            Closed?.Invoke();
        };
        layout.AddChild(close);
        Callable.From(() => close.GrabFocus()).CallDeferred();
    }
}
