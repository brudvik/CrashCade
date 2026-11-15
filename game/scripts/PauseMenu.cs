using Godot;

namespace CrashCade.Game;

/// <summary>
/// Esc / Start during a race: continue, settings, or leave the race (after a "are you sure?"). Offline the race
/// stands still meanwhile; online it goes on for the others, so the note says so.
/// </summary>
public partial class PauseMenu : CanvasLayer
{
    private VBoxContainer _buttons = null!;
    private VBoxContainer _confirm = null!;
    private Button _resume = null!;
    private Button _stay = null!;

    public event Action? ResumeRequested;
    public event Action? SettingsRequested;
    public event Action? LeaveRequested;

    /// <summary>Asking "leave the race?": Esc goes back to the main choices instead of resuming.</summary>
    public bool Confirming => _confirm.Visible;

    public void Setup(bool online)
    {
        Layer = 14;
        var root = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Stop, Theme = UiTheme.Shared };
        AddChild(root);
        root.AddChild(new ColorRect { Color = new Color(0.04f, 0.03f, 0.08f, 0.55f), AnchorRight = 1, AnchorBottom = 1 });

        var panel = new PanelContainer
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -220, OffsetRight = 220, OffsetTop = -210, OffsetBottom = 210,
        };
        root.AddChild(panel);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 24);
        panel.AddChild(margin);
        var layout = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        layout.AddThemeConstantOverride("separation", 14);
        margin.AddChild(layout);

        layout.AddChild(new Label { Text = Loc.T("PAUSE"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(56, UiTheme.Gold, comic: true) });
        if (online)
        {
            layout.AddChild(new Label
            {
                Text = Loc.T("Løpet fortsetter for de andre."),
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                LabelSettings = new LabelSettings { Font = UiTheme.Body, FontSize = 16, FontColor = new Color(0.8f, 0.85f, 1f) },
            });
        }

        _buttons = new VBoxContainer();
        _buttons.AddThemeConstantOverride("separation", 10);
        layout.AddChild(_buttons);
        _resume = AddButton(_buttons, "Fortsett", () => ResumeRequested?.Invoke());
        AddButton(_buttons, "Innstillinger", () => SettingsRequested?.Invoke());
        AddButton(_buttons, "Forlat løpet", () => ShowConfirm(true));

        _confirm = new VBoxContainer { Visible = false };
        _confirm.AddThemeConstantOverride("separation", 10);
        layout.AddChild(_confirm);
        _confirm.AddChild(new Label { Text = Loc.T("Vil du forlate løpet?"), HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(24, Colors.White) });
        _stay = AddButton(_confirm, "Nei, kjør videre", () => ShowConfirm(false));
        AddButton(_confirm, "Ja, forlat", () => LeaveRequested?.Invoke());

        Callable.From(() => _resume.GrabFocus()).CallDeferred();
    }

    public void ShowConfirm(bool confirm)
    {
        _buttons.Visible = !confirm;
        _confirm.Visible = confirm;
        (confirm ? _stay : _resume).GrabFocus();
    }

    /// <summary>Back from the settings: give the focus back to the menu.</summary>
    public void Refocus() => (Confirming ? _stay : _resume).GrabFocus();

    private static Button AddButton(Container parent, string text, Action pressed)
    {
        var button = new Button { Text = Loc.T(text), CustomMinimumSize = new Vector2(0, 46) };
        button.Pressed += () => GameAudio.Instance?.Click();
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }
}
