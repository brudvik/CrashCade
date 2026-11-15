using Godot;

namespace CrashCade.Game;

/// <summary>
/// The logo intro at start-up, about six seconds of cartoon mayhem: "CRASH" and "CADE" race in from either side
/// and collide (crash, flash, shake, an RGB glitch, a zoom punch, confetti, comic
/// words and sun rays, and the theme song kicks in), the logo wobbles like jelly, the race car drives into the
/// letters and spins off seeing stars, a shine sweeps over the logo, the credit slides in with confetti cannons
/// and cheering, and finally a soft fade to the menu.
/// It waits for the first heavy frames (shader compilation, loading) to pass before it starts, so nothing
/// stutters. Any key, click or button skips it.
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
    private SubViewport _carViewport = null!;
    private CarVisual _car = null!;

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

        BuildCarStudio();
        GameAudio.Instance?.StopMusic();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _car.ShowAt(Vector3.Zero, Mathf.Pi, celebrate: false, dt);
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
        Leave(0.3f);
    }

    // ---------------------------------------------------------------- the show

    private void Begin()
    {
        _started = true;
        _screen = GetViewport().GetVisibleRect().Size;
        _stage.PivotOffset = _screen / 2f;
        Vector2 center = _logo.Position + LogoSize / 2f;

        GameAudio.Instance?.IntroWhoosh();
        SpeedLines();
        Word("VROOM!", new Vector2(_screen.X * 0.78f, _screen.Y * 0.8f), new Color(0.6f, 1f, 0.45f), 64, -12f, 0.05f);

        // CRASH and CADE race in from either side and meet in the middle.
        float crashHome = _crash.Position.X;
        float cadeHome = _cade.Position.X;
        _crash.Position = _crash.Position with { X = crashHome - _screen.X };
        _cade.Position = _cade.Position with { X = cadeHome + _screen.X };
        _crash.RotationDegrees = -10f;
        _cade.RotationDegrees = 10f;
        _logo.Modulate = Colors.White;

        Tween t = CreateTween();
        t.TweenInterval(0.1f);
        t.TweenProperty(_crash, "position:x", crashHome, 0.35f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        t.Parallel().TweenProperty(_cade, "position:x", cadeHome, 0.35f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        t.Parallel().TweenProperty(_crash, "rotation_degrees", 0f, 0.35f);
        t.Parallel().TweenProperty(_cade, "rotation_degrees", 0f, 0.35f);
        t.TweenCallback(Callable.From(() => Collision(center)));

        // Jelly wobble.
        t.TweenMethod(Callable.From<float>(Jelly), 0f, 1f, 0.85f);

        // The toy car crashes into the letters and spins off.
        t.TweenCallback(Callable.From(() => ToyCar(center)));
        t.TweenInterval(1.25f);

        // Shine.
        t.TweenCallback(Callable.From(() => GameAudio.Instance?.IntroShine()));
        t.TweenMethod(Callable.From<float>(v => _shine.SetShaderParameter("shine", v)), -0.4f, 1.8f, 0.7f).SetTrans(Tween.TransitionType.Sine);

        // Credit, confetti cannons and cheering.
        t.Parallel().TweenCallback(Callable.From(Celebrate)).SetDelay(0.25f);
        t.Parallel().TweenProperty(_credit, "modulate:a", 1f, 0.5f).SetDelay(0.25f);
        t.Parallel().TweenProperty(_credit, "position:y", _credit.Position.Y, 0.5f).From(_credit.Position.Y + 34f).SetDelay(0.25f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

        // A breathing hold, then away.
        t.TweenProperty(_logo, "scale", Vector2.One * 1.03f, 0.95f).SetTrans(Tween.TransitionType.Sine);
        t.TweenProperty(_logo, "scale", Vector2.One, 0.95f).SetTrans(Tween.TransitionType.Sine);
        t.TweenCallback(Callable.From(() => Leave(0.7f)));
    }

    /// <summary>CRASH meets CADE.</summary>
    private void Collision(Vector2 center)
    {
        GameAudio.Instance?.IntroHit();
        StartMusic();
        _shake = 1.1f;
        Flash(0.55f);
        Glitch(1f);
        Punch(1.07f);
        _burst.Position = center;
        _burst.Restart();
        _burst.Emitting = true;
        Word(Loc.T("KRASJ!"), center + new Vector2(-330f, -230f), new Color(1f, 0.85f, 0.2f), 96, -14f, 0f);
        Word("BOOM!", center + new Vector2(360f, 200f), new Color(1f, 0.45f, 0.75f), 80, 12f, 0.12f);
        var rays = (ShaderMaterial)_rays.Material;
        CreateTween().TweenMethod(Callable.From<float>(v => rays.SetShaderParameter("intensity", v)), 0f, 1f, 0.5f)
            .SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Damped squash and stretch, like jelly.</summary>
    private void Jelly(float t)
    {
        float f = MathF.Exp(-4.5f * t) * MathF.Sin(t * 34f) * 0.13f;
        _logo.Scale = new Vector2(1f + f, 1f - f);
    }

    /// <summary>A little cartoon car races in from the right, bonks into the letters and spins away seeing stars.</summary>
    private void ToyCar(Vector2 center)
    {
        Control car = CarSprite();
        _stage.AddChild(car);
        // The car's nose (its left edge) bumps into the end of "CADE".
        Vector2 hit = center + new Vector2(LogoSize.X * 0.36f, 20f);
        Vector2 parked = hit - new Vector2(0f, car.Size.Y / 2f);
        car.Position = new Vector2(_screen.X + 60f, parked.Y);

        Tween t = car.CreateTween();
        t.TweenProperty(car, "position:x", parked.X, 0.45f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        t.TweenCallback(Callable.From(() =>
        {
            GameAudio.Instance?.IntroBonk();
            _shake = Mathf.Max(_shake, 0.55f);
            Glitch(0.5f);
            Punch(1.03f);
            Word("BONK!", hit + new Vector2(40f, -150f), new Color(0.45f, 0.9f, 1f), 80, 10f, 0f);
            CreateTween().TweenMethod(Callable.From<float>(Jelly), 0.25f, 1f, 0.5f);
            car.GetNode<Control>("Stars").Visible = true;
        }));
        t.TweenProperty(car, "position", parked + new Vector2(_screen.X * 0.22f, _screen.Y * 0.42f), 1.15f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(car, "rotation_degrees", 720f, 1.15f).SetEase(Tween.EaseType.Out);
        t.Parallel().TweenProperty(car, "modulate:a", 0f, 0.35f).SetDelay(0.8f);
        t.TweenCallback(Callable.From(car.QueueFree));
    }

    private void Celebrate()
    {
        GameAudio.Instance?.Cheer();
        Word(Loc.T("JIPPI!"), new Vector2(_screen.X * 0.78f, _screen.Y * 0.2f), new Color(1f, 0.85f, 0.2f), 70, 10f, 0.1f);
        foreach (bool left in new[] { true, false })
        {
            CpuParticles2D cannon = Cannon(left);
            cannon.Position = new Vector2(left ? 40f : _screen.X - 40f, _screen.Y + 20f);
            _stage.AddChild(cannon);
            cannon.Emitting = true;
        }
    }

    private void StartMusic()
    {
        if (_musicStarted) return;
        _musicStarted = true;
        GameAudio.Instance?.StartMusic();
    }

    private void Leave(float duration)
    {
        if (_leaving) return;
        _leaving = true;
        StartMusic();

        Tween fade = CreateTween();
        fade.TweenProperty(_root, "modulate:a", 0f, duration).SetTrans(Tween.TransitionType.Sine);
        fade.Parallel().TweenProperty(_logo, "scale", _logo.Scale * 1.12f, duration).SetTrans(Tween.TransitionType.Sine);
        fade.TweenCallback(Callable.From(QueueFree));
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

    /// <summary>
    /// The same car as in the race (face, toon shading, outline), rendered in its own little 3D world with a
    /// transparent background, so the intro can throw it around as a picture. Built at once, so its shaders
    /// compile while the intro waits for smooth frames.
    /// </summary>
    private void BuildCarStudio()
    {
        _carViewport = new SubViewport
        {
            Size = new Vector2I(420, 300),
            TransparentBg = true,
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        AddChild(_carViewport);

        _carViewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.72f, 0.76f, 0.95f),
                AmbientLightEnergy = 0.3f,
            },
        });
        _carViewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, -32, 0), LightEnergy = 0.8f, LightColor = new Color(1f, 0.95f, 0.86f) });

        _car = new CarVisual { Name = "IntroCar" };
        _carViewport.AddChild(_car);
        _car.Build(Palette.Car(0), "");

        var camera = new Camera3D { Fov = 32f, Current = true };
        _carViewport.AddChild(camera);
        camera.LookAtFromPosition(new Vector3(-1.7f, 3.0f, 4.6f), new Vector3(0, 0.75f, 0), Vector3.Up);
        camera.AddChild(Toon.CreateOutlinePass());
    }

    /// <summary>The race car as a picture, with stars to show once it has bonked into the logo.</summary>
    private Control CarSprite()
    {
        var size = new Vector2(_carViewport.Size.X, _carViewport.Size.Y) * 0.9f;
        var car = new Control { Size = size, PivotOffset = size / 2f, MouseFilter = Control.MouseFilterEnum.Ignore };
        car.AddChild(new TextureRect
        {
            Texture = _carViewport.GetTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });

        var stars = new Label
        {
            Name = "Stars",
            Text = "★ ★ ★",
            Position = new Vector2(size.X * 0.3f, -10f),
            LabelSettings = UiTheme.Shout(40, new Color(1f, 0.9f, 0.3f)),
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        car.AddChild(stars);
        return car;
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

    /// <summary>A confetti cannon in a bottom corner, firing up and inwards.</summary>
    private static CpuParticles2D Cannon(bool left) => new()
    {
        Emitting = false,
        OneShot = true,
        Explosiveness = 0.85f,
        Amount = 140,
        Lifetime = 2.2f,
        Direction = new Vector2(left ? 0.45f : -0.45f, -1f),
        Spread = 16f,
        InitialVelocityMin = 900f,
        InitialVelocityMax = 1500f,
        Gravity = new Vector2(0, 980f),
        DampingMin = 60f,
        DampingMax = 160f,
        AngularVelocityMin = -720f,
        AngularVelocityMax = 720f,
        ScaleAmountMin = 7f,
        ScaleAmountMax = 14f,
        ColorRamp = ConfettiColors(),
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
            COLOR = vec4(c, 1.0);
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
