using CrashCade.Net;
using Godot;

namespace CrashCade.Game;

public partial class LobbyPanel : CanvasLayer
{
    private Label _title = null!;
    private RichTextLabel _players = null!;
    private Label _info = null!;
    private Button _ready = null!;
    private CheckBox _bots = null!;
    private Control _roomRow = null!;
    private Label _roomCode = null!;
    private Button _invite = null!;
    private Label _choices = null!;

    public event Action? ReadyToggled;
    public event Action<bool>? FillBotsToggled;
    public event Action? LeaveRequested;
    public event Action? CopyCodeRequested;
    public event Action? InviteRequested;

    public void Setup()
    {
        var panel = new PanelContainer
        {
            AnchorLeft = 1f, AnchorRight = 1f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -560, OffsetRight = -40, OffsetTop = -300, OffsetBottom = 300,
        };
        panel.Theme = UiTheme.Shared;
        AddChild(panel);

        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 20);
        panel.AddChild(margin);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 12);
        margin.AddChild(layout);

        _title = new Label { HorizontalAlignment = HorizontalAlignment.Center, LabelSettings = UiTheme.Shout(52, UiTheme.Accent, comic: true) };
        layout.AddChild(_title);

        var room = new HBoxContainer();
        _roomRow = room;
        _roomCode = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, LabelSettings = new LabelSettings { FontSize = 26, FontColor = new Color(1f, 0.8f, 0.3f) } };
        room.AddChild(_roomCode);
        var copy = new Button { Text = Loc.T("Kopier") };
        copy.Pressed += () => CopyCodeRequested?.Invoke();
        room.AddChild(copy);
        _invite = new Button { Text = Loc.T("Inviter venner") };
        _invite.Pressed += () => InviteRequested?.Invoke();
        room.AddChild(_invite);
        layout.AddChild(room);

        _players = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _players.AddThemeFontSizeOverride("normal_font_size", 22);
        layout.AddChild(_players);

        _choices = new Label { LabelSettings = UiTheme.Shout(18, UiTheme.Gold) };
        layout.AddChild(_choices);

        _bots = new CheckBox { Text = Loc.T("Fyll opp med bots til 4 biler") };
        _bots.Toggled += pressed => FillBotsToggled?.Invoke(pressed);
        layout.AddChild(_bots);

        _ready = new Button { CustomMinimumSize = new Vector2(0, 44) };
        _ready.Pressed += () => GameAudio.Instance?.Click();
        _ready.Pressed += () => ReadyToggled?.Invoke();
        layout.AddChild(_ready);

        var leave = new Button { Text = Loc.T("Forlat (Esc)") };
        leave.Pressed += () => LeaveRequested?.Invoke();
        layout.AddChild(leave);

        _info = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, LabelSettings = new LabelSettings { FontSize = 15, FontColor = new Color(0.8f, 0.85f, 0.95f) } };
        layout.AddChild(_info);
    }

    /// <summary>Puts the controller/keyboard focus on the ready button.</summary>
    public void FocusDefault() => _ready.GrabFocus();

    public void UpdateFrom(RaceClient client, string hostInfo, string? roomCode, bool canInvite)
    {
        string[] levels = ["Lett", "Normal", "Vanskelig"];
        string[] catchUp = ["Litt", "Normal", "Mye", "Av"];
        string track = TrackNames.Of(client.HostTrack);
        _choices.Text = Loc.F("Bane: {3}   ·   Bots: {0}   ·   Innhenting: {1}   ·   Løp: {2}",
            Loc.T(levels[(int)client.HostBotDifficulty]), Loc.T(catchUp[(int)client.HostCatchUp]), client.HostSeriesLength, track)
            + "   ·   " + Loc.F("Biler: {0}", client.HostCarCount)
            + "   ·   " + Loc.T(MainMenu.TimeName(client.HostTimeOfDay));
        _roomRow.Visible = roomCode != null;
        _roomCode.Text = Loc.F("Romkode: {0}", roomCode ?? "");
        _invite.Visible = canInvite;

        bool connected = client.Status == ClientStatus.Connected && client.PlayerId != 0;
        _title.Text = Loc.T(connected ? "Lobby" : "Kobler til …");

        _players.Text = string.Join("\n", client.Players.Select(p =>
        {
            string color = Palette.Car(p.Color).ToHtml(false);
            string state = p.Ready ? $"[color=#7CFC7C]{Loc.T("klar")}[/color]" : $"[color=#999999]{Loc.T("venter")}[/color]";
            string you = p.Id == client.PlayerId ? "  " + Loc.T("(deg)") : "";
            string leader = p.Id == client.LeaderId ? "  ★" : "";
            return $"[color=#{color}]●[/color]  {p.Name}{you}{leader}   {state}";
        }));

        _ready.Disabled = !connected;
        _ready.Text = Loc.T(client.LocalReady ? "Ikke klar likevel" : "Klar! (Enter)");

        _bots.SetPressedNoSignal(client.FillWithBots);
        _bots.Disabled = !client.IsLeader;

        string waiting = Loc.T(client.RaceInProgress
            ? "Et løp pågår. Du blir med i neste."
            : "Løpet starter når alle er klare.");
        _info.Text = hostInfo.Length > 0 ? $"{waiting}\n\n{hostInfo}" : waiting;
    }
}
