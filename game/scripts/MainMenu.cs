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
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -230, OffsetRight = 230, OffsetTop = -250, OffsetBottom = 250,
        };
        AddChild(panel);

        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 20);
        panel.AddChild(margin);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 12);
        margin.AddChild(layout);

        layout.AddChild(new Label
        {
            Text = "CrashCade",
            HorizontalAlignment = HorizontalAlignment.Center,
            LabelSettings = new LabelSettings { FontSize = 52, FontColor = new Color(1f, 0.55f, 0.25f), OutlineSize = 10, OutlineColor = Colors.Black },
        });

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
        button.Pressed += onPressed;
        return button;
    }
}
