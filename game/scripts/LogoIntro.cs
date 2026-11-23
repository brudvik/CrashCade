using Godot;

namespace CrashCade.Game;

/// <summary>
/// The logo intro at start-up, about five seconds: the sun rays glow up, "CRASH" and "CADE" race in from either
/// side and collide (flash, a short shake, confetti, one comic word, and the theme song kicks in), the logo wobbles
/// like jelly, a shine sweeps over it, the credit writes itself out under soft falling confetti, and then the logo
/// flies up into the menu's logo while the background fades away and the menu slides in under it
/// (<see cref="MenuLogo"/>, <see cref="HandingOff"/>). The music is started here, not before.
/// It waits for the first heavy frames (shader compilation, loading) to pass before it starts, so nothing
/// stutters. Any key, click or button skips to the hand-off.
/// </summary>
public partial class LogoIntro : CanvasLayer
{
    private static readonly Color Background = new(0.09f, 0.06f, 0.17f);
    private static readonly Vector2 LogoSize = new(1160f, 387f);

    /// <summary>Where the logo image splits between "CRASH" and "CADE", in texture pixels.</summary>
    private const float SplitPixel = 1120f;

    private Control _root = null!;
    private Control _stage = null!;
    private ColorRect _rays = null!;
    private Control _logo = null!;
    private TextureRect _crash = null!;
    private TextureRect _cade = null!;
    private ShaderMaterial _shine = null!;
    private Label _credit = null!;
    private ColorRect _flash = null!;
    private ColorRect _glitch = null!;
    private CpuParticles2D _burst = null!;
    private readonly RandomNumberGenerator _rng = new();
    private Tween? _show;

    /// <summary>Where the menu's logo is on screen: the intro's logo flies there at the end (null: just fade).</summary>
    public Func<Rect2>? MenuLogo { get; set; }

    /// <summary>The hand-off has begun (its length in seconds): the menu should appear now.</summary>
    public event Action<float>? HandingOff;

    private Vector2 _screen;
    private float _waited;
    private int _smoothFrames;
    private bool _started;
    private bool _musicStarted;
    private bool _leaving;
    private float _shake;

    public override void _Ready()
    {
        Layer = 30;
        _root = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Stop, Theme = UiTheme.Shared };
        AddChild(_root);

        _rays = new ColorRect { Color = Background, AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
        _rays.Material = new ShaderMaterial { Shader = new Shader { Code = RaysShader } };
        _root.AddChild(_rays);

        // Everything that shakes and punches lives on the stage.
        _stage = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.AddChild(_stage);

        BuildLogo();

        _credit = new Label
        {
            Text = Loc.T("Spill og musikk av Kjell Arne Brudvik"),
            HorizontalAlignment = HorizontalAlignment.Center,
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -500, OffsetRight = 500, OffsetTop = 190, OffsetBottom = 240,
            LabelSettings = UiTheme.Shout(34, new Color(0.95f, 0.96f, 1f)),
            Modulate = new Color(1, 1, 1, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _stage.AddChild(_credit);

        _burst = Burst();
        _stage.AddChild(_burst);

        _glitch = new ColorRect { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _glitch.Material = new ShaderMaterial { Shader = new Shader { Code = GlitchShader } };
        _root.AddChild(_glitch);

        _flash = new ColorRect { Color = new Color(1, 1, 1, 0), AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.AddChild(_flash);

        GameAudio.Instance?.StopMusic();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (!_started)
        {
            // Wait for a few smooth frames (or at most a second and a half) before anything moves.
            _waited += dt;
            _smoothFrames = dt < 1f / 40f ? _smoothFrames + 1 : 0;
            if (_smoothFrames >= 6 || _waited > 1.5f) Begin();
            return;
        }

        if (_shake > 0f)
        {
            _shake = Mathf.Max(0f, _shake - dt * 2.5f);
            float s = _shake * _shake * 28f;
            _stage.Position = new Vector2(_rng.RandfRange(-s, s), _rng.RandfRange(-s, s));
        }
        else
        {
            _stage.Position = Vector2.Zero;
        }
    }

    public override void _Input(InputEvent e)
    {
        bool pressed = e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true };
        if (!pressed || _leaving) return;
        GetViewport().SetInputAsHandled();
        Leave(0.5f);
    }

    // ---------------------------------------------------------------- the show

    private void Begin()
    {
        _started = true;
        _screen = GetViewport().GetVisibleRect().Size;
        _stage.PivotOffset = _screen / 2f;
        Vector2 center = _logo.Position + LogoSize / 2f;

        // The rays glow up softly first, then the whoosh.
        var rays = (ShaderMaterial)_rays.Material;
        CreateTween().TweenMethod(Callable.From<float>(v => rays.SetShaderParameter("intensity", v)), 0f, 0.35f, 0.6f).SetTrans(Tween.TransitionType.Sine);

        // CRASH and CADE race in from either side and meet in the middle.
        float crashHome = _crash.Position.X;
        float cadeHome = _cade.Position.X;
        _crash.Position = _crash.Position with { X = crashHome - _screen.X };
        _cade.Position = _cade.Position with { X = cadeHome + _screen.X };
        _crash.RotationDegrees = -10f;
        _cade.RotationDegrees = 10f;
        _logo.Modulate = Colors.White;

        Tween t = CreateTween();
        _show = t;
        t.TweenInterval(0.45f);
        t.TweenCallback(Callable.From(() =>
        {
            GameAudio.Instance?.IntroWhoosh();
            SpeedLines();
        }));
        t.TweenProperty(_crash, "position:x", crashHome, 0.35f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        t.Parallel().TweenProperty(_cade, "position:x", cadeHome, 0.35f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        t.Parallel().TweenProperty(_crash, "rotation_degrees", 0f, 0.35f);
        t.Parallel().TweenProperty(_cade, "rotation_degrees", 0f, 0.35f);
        t.TweenCallback(Callable.From(() => Collision(center)));

        // Jelly wobble.
        t.TweenMethod(Callable.From<float>(Jelly), 0f, 1f, 0.85f);

        // Shine.
        t.TweenCallback(Callable.From(() => GameAudio.Instance?.IntroShine()));
        t.TweenMethod(Callable.From<float>(v => _shine.SetShaderParameter("shine", v)), -0.4f, 1.8f, 0.7f).SetTrans(Tween.TransitionType.Sine);

        // The credit writes itself out under falling confetti.
        _credit.VisibleRatio = 0f;
        t.Parallel().TweenCallback(Callable.From(ConfettiRain)).SetDelay(0.2f);
        t.Parallel().TweenProperty(_credit, "modulate:a", 1f, 0.3f).SetDelay(0.25f);
        t.Parallel().TweenProperty(_credit, "visible_ratio", 1f, 0.75f).SetDelay(0.25f);

        // A breathing hold, then up into the menu.
        t.TweenProperty(_logo, "scale", Vector2.One * 1.03f, 0.8f).SetTrans(Tween.TransitionType.Sine);
        t.TweenProperty(_logo, "scale", Vector2.One, 0.7f).SetTrans(Tween.TransitionType.Sine);
        t.TweenCallback(Callable.From(() => Leave(1.0f)));
    }

    /// <summary>CRASH meets CADE.</summary>
    private void Collision(Vector2 center)
    {
        GameAudio.Instance?.IntroHit();
        StartMusic();
        _shake = 0.8f;
        Flash(0.45f);
        Glitch(0.5f);
        Punch(1.05f);
        _burst.Position = center;
        _burst.Restart();
        _burst.Emitting = true;
        Word(Loc.T("KRASJ!"), center + new Vector2(-330f, -230f), new Color(1f, 0.85f, 0.2f), 88, -14f, 0f);
        var rays = (ShaderMaterial)_rays.Material;
        CreateTween().TweenMethod(Callable.From<float>(v => rays.SetShaderParameter("intensity", v)), 0.35f, 1f, 0.5f)
            .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Damped squash and stretch, like jelly.</summary>
    private void Jelly(float t)
    {
        float f = MathF.Exp(-4.5f * t) * MathF.Sin(t * 34f) * 0.13f;
        _logo.Scale = new Vector2(1f + f, 1f - f);
    }

    /// <summary>Confetti drifting down from the top of the screen.</summary>
    private void ConfettiRain()
    {
        var rain = new CpuParticles2D
        {
            OneShot = true,
            Explosiveness = 0.7f,
            Amount = 90,
            Lifetime = 3f,
            Direction = Vector2.Down,
            Spread = 25f,
            InitialVelocityMin = 60f,
            InitialVelocityMax = 220f,
            Gravity = new Vector2(0, 160f),
            AngularVelocityMin = -360f,
            AngularVelocityMax = 360f,
            ScaleAmountMin = 6f,
            ScaleAmountMax = 11f,
            ColorRamp = ConfettiColors(),
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(_screen.X / 2f, 10f),
            Position = new Vector2(_screen.X / 2f, -20f),
        };
        _stage.AddChild(rain);
        rain.Emitting = true;
    }

    private void StartMusic()
    {
        if (_musicStarted) return;
        _musicStarted = true;
        GameAudio.Instance?.StartMusic();
    }

    /// <summary>
    /// The hand-off: the background, words and credit fade away while the logo flies up and shrinks into the
    /// menu's logo (rotation and all); the menu appears under it. Without a menu logo it just fades.
    /// </summary>
    private void Leave(float duration)
    {
        if (_leaving) return;
        _leaving = true;
        StartMusic();
        _show?.Kill();
        if (!_started)
        {
            // Skipped before it began: put the logo in place so it can fly from the middle.
            _started = true;
            _screen = GetViewport().GetVisibleRect().Size;
            _logo.Modulate = Colors.White;
        }

        _shake = 0f;
        _stage.Scale = Vector2.One;
        _shine.SetShaderParameter("shine", -1f);
        HandingOff?.Invoke(duration);

        Tween fade = CreateTween().SetParallel();
        fade.TweenProperty(_rays, "modulate:a", 0f, duration * 0.8f).SetTrans(Tween.TransitionType.Sine);
        fade.TweenProperty(_credit, "modulate:a", 0f, duration * 0.4f);
        foreach (Node child in _stage.GetChildren())
        {
            if (child is Control c && c != _logo && c != _credit) fade.TweenProperty(c, "modulate:a", 0f, duration * 0.4f);
        }

        if (MenuLogo?.Invoke() is { } target && target.Size.X > 1f)
        {
            // The menu draws its logo kept in proportion, centred in its box.
            float scale = MathF.Min(target.Size.Y / LogoSize.Y, target.Size.X / LogoSize.X);
            Vector2 from = _logo.Position;
            Vector2 to = target.GetCenter() - LogoSize / 2f;
            fade.TweenMethod(Callable.From<float>(k =>
            {
                // An arc: up first, then across, so it doesn't slide in a flat line.
                float e = k * k * (3f - 2f * k);
                Vector2 straight = from.Lerp(to, e);
                _logo.Position = straight + new Vector2(0f, -MathF.Sin(e * MathF.PI) * 40f);
            }), 0f, 1f, duration);
            fade.TweenProperty(_logo, "scale", Vector2.One * scale, duration).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            fade.TweenProperty(_logo, "rotation_degrees", -2f, duration).SetTrans(Tween.TransitionType.Sine);
            fade.Chain().TweenCallback(Callable.From(QueueFree));
        }
        else
        {
            fade.TweenProperty(_root, "modulate:a", 0f, duration).SetTrans(Tween.TransitionType.Sine);
            fade.Chain().TweenCallback(Callable.From(QueueFree));
        }
    }

    // ---------------------------------------------------------------- effects

    private void Flash(float alpha)
    {
        _flash.Color = new Color(1, 1, 1, alpha);
        _flash.CreateTween().TweenProperty(_flash, "color:a", 0f, 0.25f);
    }

    /// <summary>Colour channels slide apart for a moment.</summary>
    private void Glitch(float strength)
    {
        var material = (ShaderMaterial)_glitch.Material;
        _glitch.Visible = true;
        Tween t = CreateTween();
        t.TweenMethod(Callable.From<float>(v => material.SetShaderParameter("amount", v)), strength, 0f, 0.35f).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        t.TweenCallback(Callable.From(() => _glitch.Visible = false));
    }

    private void Punch(float scale)
    {
        _stage.Scale = Vector2.One * scale;
        _stage.CreateTween().TweenProperty(_stage, "scale", Vector2.One, 0.28f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    /// <summary>A comic word that pops in at an angle, hangs for a moment and fades.</summary>
    private void Word(string text, Vector2 at, Color color, int size, float angle, float delay)
    {
        var label = new Label
        {
            Text = text,
            LabelSettings = UiTheme.Shout(size, color, comic: true),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Scale = Vector2.Zero,
            RotationDegrees = angle,
        };
        // Size it now (it isn't in a container), so it can be centred on the spot.
        Vector2 labelSize = label.GetMinimumSize();
        label.Size = labelSize;
        label.PivotOffset = labelSize / 2f;
        label.Position = at - labelSize / 2f;
        _stage.AddChild(label);

        Tween t = label.CreateTween();
        t.TweenInterval(delay);
        t.TweenProperty(label, "scale", Vector2.One * 1.25f, 0.12f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        t.TweenProperty(label, "scale", Vector2.One, 0.1f);
        t.TweenInterval(0.6f);
        t.TweenProperty(label, "modulate:a", 0f, 0.3f);
        t.TweenCallback(Callable.From(label.QueueFree));
    }

    /// <summary>White streaks racing across the screen just before the collision.</summary>
    private void SpeedLines()
    {
        for (int i = 0; i < 18; i++)
        {
            float length = _rng.RandfRange(180f, 520f);
            bool fromLeft = i % 2 == 0;
            var line = new ColorRect
            {
                Color = new Color(1f, 1f, 1f, _rng.RandfRange(0.25f, 0.7f)),
                Size = new Vector2(length, _rng.RandfRange(3f, 8f)),
                Position = new Vector2(fromLeft ? -length - _rng.RandfRange(0f, 500f) : _screen.X + _rng.RandfRange(0f, 500f), _rng.RandfRange(0.12f, 0.88f) * _screen.Y),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _stage.AddChild(line);
            Tween t = line.CreateTween();
            t.TweenProperty(line, "position:x", fromLeft ? _screen.X + 100f : -length - 100f, _rng.RandfRange(0.28f, 0.45f)).SetDelay(_rng.RandfRange(0f, 0.15f));
            t.TweenCallback(Callable.From(line.QueueFree));
        }
    }

    // ---------------------------------------------------------------- building

    /// <summary>The logo as two halves, "CRASH" and "CADE", side by side in one group.</summary>
    private void BuildLogo()
    {
        var texture = GD.Load<Texture2D>("res://assets/logo/crashcade-logo.png");
        Vector2 textureSize = texture.GetSize();
        float splitAt = LogoSize.X * SplitPixel / textureSize.X;

        _logo = new Control
        {
            Size = LogoSize,
            PivotOffset = LogoSize / 2f,
            AnchorLeft = 0.5f, AnchorTop = 0.5f, AnchorRight = 0.5f, AnchorBottom = 0.5f,
            OffsetLeft = -LogoSize.X / 2f, OffsetRight = LogoSize.X / 2f, OffsetTop = -LogoSize.Y / 2f - 60f, OffsetBottom = LogoSize.Y / 2f - 60f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Modulate = new Color(1, 1, 1, 0),
        };
        _stage.AddChild(_logo);

        _shine = new ShaderMaterial { Shader = new Shader { Code = ShineShader } };
        _shine.SetShaderParameter("shine", -1f);
        _crash = Half(texture, new Rect2(0, 0, SplitPixel, textureSize.Y), new Vector2(0, 0), new Vector2(splitAt, LogoSize.Y));
        _cade = Half(texture, new Rect2(SplitPixel, 0, textureSize.X - SplitPixel, textureSize.Y), new Vector2(splitAt, 0), new Vector2(LogoSize.X - splitAt, LogoSize.Y));
    }

    private TextureRect Half(Texture2D texture, Rect2 region, Vector2 position, Vector2 size)
    {
        var half = new TextureRect
        {
            Texture = new AtlasTexture { Atlas = texture, Region = region },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Position = position,
            Size = size,
            PivotOffset = size / 2f,
            Material = _shine,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _logo.AddChild(half);
        return half;
    }

    private static Gradient ConfettiColors()
    {
        var colors = new Gradient();
        colors.SetColor(0, new Color(1f, 0.85f, 0.2f));
        colors.SetColor(1, new Color(1f, 0.4f, 0.2f, 0f));
        colors.AddPoint(0.35f, new Color(0.3f, 0.8f, 1f));
        colors.AddPoint(0.65f, new Color(1f, 0.4f, 0.75f));
        return colors;
    }

    /// <summary>Confetti and sparks thrown out from the collision.</summary>
    private static CpuParticles2D Burst() => new()
    {
        Emitting = false,
        OneShot = true,
        Explosiveness = 1f,
        Amount = 110,
        Lifetime = 1.4f,
        Direction = Vector2.Up,
        Spread = 180f,
        InitialVelocityMin = 350f,
        InitialVelocityMax = 950f,
        Gravity = new Vector2(0, 900f),
        DampingMin = 40f,
        DampingMax = 120f,
        AngularVelocityMin = -540f,
        AngularVelocityMax = 540f,
        ScaleAmountMin = 6f,
        ScaleAmountMax = 15f,
        ColorRamp = ConfettiColors(),
        EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
        EmissionRectExtents = new Vector2(120f, 120f),
    };

    // ---------------------------------------------------------------- shaders

    private const string RaysShader = """
        shader_type canvas_item;

        uniform vec3 base : source_color = vec3(0.09, 0.06, 0.17);
        uniform vec3 ray : source_color = vec3(0.19, 0.10, 0.36);
        uniform vec3 glow : source_color = vec3(0.55, 0.25, 0.65);
        uniform float rays = 16.0;
        uniform float spin = 0.08;
        uniform float intensity = 0.0;

        void fragment() {
            vec2 p = UV - vec2(0.5, 0.44);
            p.x *= SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
            float r = length(p);
            float angle = atan(p.y, p.x) + TIME * spin;
            float stripe = smoothstep(0.46, 0.54, fract(angle / 6.2831853 * rays));
            vec3 c = mix(base, ray, stripe * intensity * (1.0 - smoothstep(0.1, 0.9, r) * 0.5));
            c += glow * (1.0 - smoothstep(0.0, 0.42, r)) * 0.35 * intensity;
            c *= 1.0 - smoothstep(0.45, 1.1, r) * 0.55;
            // Keeps the node's modulate alpha, so the hand-off can fade the background away.
            COLOR = vec4(c, COLOR.a);
        }
        """;

    private const string ShineShader = """
        shader_type canvas_item;

        uniform float shine = -1.0;

        void fragment() {
            vec4 t = texture(TEXTURE, UV);
            float band = 1.0 - smoothstep(0.0, 0.07, abs(UV.x + UV.y * 0.3 - shine));
            t.rgb += band * 0.6 * t.a;
            COLOR = t * COLOR;
        }
        """;

    private const string GlitchShader = """
        shader_type canvas_item;

        uniform sampler2D screen : hint_screen_texture, filter_linear;
        uniform float amount = 0.0;

        void fragment() {
            vec2 offset = vec2(amount * 0.014, amount * 0.004);
            float r = texture(screen, SCREEN_UV + offset).r;
            float g = texture(screen, SCREEN_UV).g;
            float b = texture(screen, SCREEN_UV - offset).b;
            COLOR = vec4(r, g, b, 1.0);
        }
        """;
}
