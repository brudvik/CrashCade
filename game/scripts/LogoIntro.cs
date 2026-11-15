using Godot;

namespace CrashCade.Game;

/// <summary>
/// A short logo intro at start-up: the logo slams in with a bounce, a flash and a crash, the credit fades in,
/// then everything fades away to the menu. Any key, click or button skips it.
/// </summary>
public partial class LogoIntro : CanvasLayer
{
    private const float HoldTime = 2.3f;

    private Control _root = null!;
    private bool _leaving;

    public override void _Ready()
    {
        Layer = 30;
        _root = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Stop, Theme = UiTheme.Shared };
        AddChild(_root);
        _root.AddChild(new ColorRect { Color = new Color(0.09f, 0.06f, 0.17f), AnchorRight = 1, AnchorBottom = 1 });

        var logo = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://assets/logo/crashcade-logo.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -560, OffsetRight = 560, OffsetTop = -250, OffsetBottom = 120,
            Scale = Vector2.One * 0.15f,
            Modulate = new Color(1, 1, 1, 0),
        };
        _root.AddChild(logo);

        var credit = new Label
        {
            Text = Loc.T("Spill og musikk av Kjell Arne Brudvik"),
            HorizontalAlignment = HorizontalAlignment.Center,
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -500, OffsetRight = 500, OffsetTop = 150, OffsetBottom = 200,
            LabelSettings = UiTheme.Shout(30, new Color(0.9f, 0.92f, 1f)),
            Modulate = new Color(1, 1, 1, 0),
        };
        _root.AddChild(credit);

        var flash = new ColorRect { Color = new Color(1, 1, 1, 0), AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.AddChild(flash);

        // Scale around the logo's centre once it has its size.
        logo.Resized += () => logo.PivotOffset = logo.Size / 2f;

        Tween tween = CreateTween();
        tween.TweenInterval(0.15f);
        tween.TweenProperty(logo, "modulate:a", 1f, 0.08f);
        tween.Parallel().TweenProperty(logo, "scale", Vector2.One * 1.12f, 0.32f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenCallback(Callable.From(() =>
        {
            GameAudio.Instance?.IntroHit();
            flash.Color = new Color(1, 1, 1, 0.55f);
            flash.CreateTween().TweenProperty(flash, "color:a", 0f, 0.35f);
        }));
        tween.TweenProperty(logo, "scale", Vector2.One, 0.18f).SetTrans(Tween.TransitionType.Sine);
        tween.Parallel().TweenProperty(logo, "rotation_degrees", -2.5f, 0.18f);
        tween.TweenProperty(credit, "modulate:a", 1f, 0.4f);
        tween.TweenInterval(HoldTime - 1.1f);
        tween.TweenCallback(Callable.From(Leave));
    }

    public override void _Input(InputEvent e)
    {
        bool pressed = e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true };
        if (!pressed || _leaving) return;
        GetViewport().SetInputAsHandled();
        Leave();
    }

    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        Tween fade = CreateTween();
        fade.TweenProperty(_root, "modulate:a", 0f, 0.45f);
        fade.TweenCallback(Callable.From(QueueFree));
    }
}
