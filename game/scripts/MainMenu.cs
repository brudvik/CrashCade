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

    public string PlayerName => _name.Text.Trim();
    public string Address => _address.Text.Trim();

    public void Setup(ClientSettings settings)
    {
        var panel = new PanelContainer
        {
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -520, OffsetRight = -50, OffsetTop = -280, OffsetBottom = 280,
        };
        panel.Theme = UiTheme.Shared;
        AddChild(panel);

        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 20);
        panel.AddChild(margin);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 12);
        margin.AddChild(layout);

        var logo = new Label
        {
            Text = "CRASHCADE",
            HorizontalAlignment = HorizontalAlignment.Center,
            LabelSettings = UiTheme.Shout(84, UiTheme.Accent, comic: true),
            RotationDegrees = -3f,
        };
        layout.AddChild(logo);
        layout.AddChild(new Label { Text = "Kaosracing i lekerommet!", HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(20, UiTheme.Gold) });
        logo.Ready += () =>
        {
            logo.PivotOffset = logo.Size / 2f;
            Tween tween = logo.CreateTween().SetLoops();
            tween.TweenProperty(logo, "scale", new Vector2(1.06f, 1.06f), 0.6f).SetTrans(Tween.TransitionType.Sine);
            tween.TweenProperty(logo, "scale", Vector2.One, 0.6f).SetTrans(Tween.TransitionType.Sine);
        };

        layout.AddChild(new Label { Text = "Navn" });
        _name = new LineEdit { Text = settings.Name, PlaceholderText = "Hva skal de andre se?", MaxLength = 16 };
        layout.AddChild(_name);

        layout.AddChild(MakeButton("Spill mot bots", () => OfflineRequested?.Invoke()));
        layout.AddChild(MakeButton("Host spill", () => HostRequested?.Invoke()));

        var join = new HBoxContainer();
        _address = new LineEdit { Text = settings.Address, PlaceholderText = "Romkode eller IP-adresse", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        join.AddChild(_address);
        join.AddChild(MakeButton("Bli med", () => JoinRequested?.Invoke()));
        layout.AddChild(join);

        _steam = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = new LabelSettings { FontSize = 13, FontColor = new Color(0.7f, 0.8f, 0.9f) } };
        layout.AddChild(_steam);

        _status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = new LabelSettings { FontSize = 15, FontColor = new Color(1f, 0.75f, 0.4f) } };
        layout.AddChild(_status);
    }

    public void SetStatus(string text) => _status.Text = text;

    public void SetSteamStatus(string text) => _steam.Text = text;

    private static Button MakeButton(string text, Action onPressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 40) };
        button.Pressed += () => GameAudio.Instance?.Click();
        button.Pressed += onPressed;
        return button;
    }
}
