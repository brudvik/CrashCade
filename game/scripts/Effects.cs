using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>One-off effects in the world: comic-book shouts, spark bursts and confetti.</summary>
public partial class Effects : Node3D
{
    private static string[] WordsFor(HitKind kind, float strength) => Loc.English
        ? kind switch
        {
            HitKind.Bump => ["BUMP!", "POOF!", "THUD!"],
            HitKind.RearPush => ["SHOVE!", "POOF!"],
            HitKind.Spin => ["SPIN!", "WHEEEE!", "ROUND!"],
            HitKind.Pit => ["PIT!", "SPIN!"],
            HitKind.HeadOn => ["KABOOM!", "CRASH!", "SMASH!"],
            HitKind.WallSlam => ["BANG!", "OUCH!", "CLONK!"],
            _ => strength > 9f ? ["CRASH!", "BANG!", "KABOOM!", "WHAM!", "SMASH!"] : ["BONK!", "THUD!", "PLOP!", "BOING!", "CLONK!"],
        }
        : kind switch
        {
            HitKind.Bump => ["DULT!", "PUFF!", "DUNK!"],
            HitKind.RearPush => ["DYTT!", "PUFF!"],
            HitKind.Spin => ["SNURR!", "WHIIII!", "RUNDT!"],
            HitKind.Pit => ["PIT!", "SNURR!"],
            HitKind.HeadOn => ["KABOOM!", "KRASJ!", "BRAK!"],
            HitKind.WallSlam => ["BANG!", "AU!", "KLONK!"],
            _ => strength > 9f ? ["KRASJ!", "PANG!", "KABOOM!", "SMELL!", "BRAK!"] : ["BONK!", "DUNK!", "PLOPP!", "BOING!", "KLONK!"],
        };
    private static readonly Color[] ShoutColors =
    [
        new(1f, 0.85f, 0.2f),
        new(1f, 0.5f, 0.2f),
        new(1f, 0.3f, 0.35f),
        new(0.4f, 0.9f, 1f),
        new(0.6f, 1f, 0.4f),
    ];

    private readonly Random _rng = new();

    /// <summary>A comic shout that pops up where something hit, bigger for harder hits.</summary>
    public static bool Disabled;

    /// <summary>Comic words are sized for the view from high above; closer cameras make them smaller.</summary>
    public static float WordScale = 1f;

    /// <summary>Low graphics quality: bursts use a third of the particles.</summary>
    public static bool Reduced;

    public void Shout(Vector3 position, float strength, HitKind kind = HitKind.None)
    {
        if (Disabled) return;
        string[] words = WordsFor(kind, strength);
        if (kind is HitKind.Spin or HitKind.Pit or HitKind.HeadOn) strength = Mathf.Max(strength, 12f);
        float size = Mathf.Lerp(0.9f, 1.6f, Mathf.Clamp((strength - 3f) / 12f, 0f, 1f));
        Word(position, words[_rng.Next(words.Length)], ShoutColors[_rng.Next(ShoutColors.Length)], size);
        Sparks(position - new Vector3(0, 0.8f, 0), strength);
    }

    /// <summary>A comic word that pops up and floats away, without sparks.</summary>
    public void Word(Vector3 position, string text, Color color, float size = 1.1f)
    {
        if (Disabled) return;
        size *= WordScale;
        // The word and its mirror twin (only the rear-view mirror sees that one; it flips it back to readable).
        var word = new Node3D
        {
            Position = position + new Vector3(_rng.NextSingle() - 0.5f, 0.5f, _rng.NextSingle() - 0.5f),
            Scale = Vector3.One * 0.2f,
        };
        AddChild(word);
        Label3D[] labels = RearMirror.WithTwin(word, () => new Label3D
        {
            Text = text,
            Font = UiTheme.Comic,
            FontSize = 128,
            OutlineSize = 28,
            PixelSize = 0.02f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Modulate = color,
            OutlineModulate = UiTheme.Ink,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        Tween tween = word.CreateTween();
        tween.TweenProperty(word, "scale", Vector3.One * size * 1.25f, 0.1f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(word, "scale", Vector3.One * size, 0.12f);
        tween.Parallel().TweenProperty(word, "position", word.Position + new Vector3(0, 2.5f, 0), 0.75f).SetEase(Tween.EaseType.Out);
        foreach (Label3D label in labels)
        {
            tween.Parallel().TweenProperty(label, "modulate:a", 0f, 0.25f).SetDelay(0.75f);
            tween.Parallel().TweenProperty(label, "outline_modulate:a", 0f, 0.25f).SetDelay(0.75f);
        }

        tween.TweenCallback(Callable.From(word.QueueFree));
    }

    public void Sparks(Vector3 position, float strength)
    {
        var sparks = Burst(position, (int)Mathf.Clamp(strength * 3f, 10f, 50f), 0.45f, new Color(1f, 0.85f, 0.3f), 0.08f, 0.18f, glow: true);
        sparks.Spread = 180f;
        sparks.InitialVelocityMin = 4f;
        sparks.InitialVelocityMax = 9f;
        sparks.Gravity = new Vector3(0, -14f, 0);
    }

    /// <summary>Tomato sauce and spaghetti flying up where a car lands in the food.</summary>
    public void Splash(Vector3 position)
    {
        if (Disabled) return;
        foreach ((Color color, int amount) in new[] { (new Color(0.85f, 0.2f, 0.12f), 46), (new Color(1f, 0.85f, 0.45f), 24) })
        {
            var drops = Burst(position, amount, 1.1f, color, 0.18f, 0.4f, glow: false);
            drops.Direction = Vector3.Up;
            drops.Spread = 40f;
            drops.InitialVelocityMin = 7f;
            drops.InitialVelocityMax = 13f;
            drops.Gravity = new Vector3(0, -24f, 0);
        }

        Word(position + new Vector3(0, 1.5f, 0), Loc.T("PLASK!"), new Color(1f, 0.55f, 0.2f), 1.5f);
    }

    /// <summary>A soap bubble bursting: a ring of shimmering drops and a "PLOPP!".</summary>
    public void BubblePop(Vector3 position)
    {
        if (Disabled) return;
        foreach (Color color in new[] { new Color(0.6f, 0.92f, 1f), new Color(1f, 0.65f, 0.95f) })
        {
            var drops = Burst(position, 22, 0.6f, color, 0.12f, 0.28f, glow: true);
            drops.Direction = Vector3.Up;
            drops.Spread = 90f;
            drops.InitialVelocityMin = 5f;
            drops.InitialVelocityMax = 9f;
            drops.Gravity = new Vector3(0, -6f, 0);
        }

        Word(position + new Vector3(0, 1.8f, 0), Loc.T("PLOPP!"), new Color(0.65f, 0.92f, 1f), 1.3f);
    }

    /// <summary>A landing after a jump: a puff of dust and comic ink lines bursting out flat on the road.</summary>
    public void Landing(Vector3 position, float strength, Color dust)
    {
        if (Disabled) return;
        float size = Mathf.Clamp(strength / 12f, 0.5f, 1.4f);
        CpuParticles3D puff = Burst(position + new Vector3(0, 0.2f, 0), (int)(18 * size), 0.6f, dust, 0.3f, 0.7f, glow: false);
        puff.Direction = Vector3.Up;
        puff.Spread = 80f;
        puff.InitialVelocityMin = 2f;
        puff.InitialVelocityMax = 5f;
        puff.Gravity = new Vector3(0, -2f, 0);

        // Ink: short strokes radiating from the spot, growing and fading.
        var lines = new Node3D { Position = position + new Vector3(0, 0.06f, 0) };
        AddChild(lines);
        var ink = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = UiTheme.Ink,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        int count = 10;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.Tau / count + (float)_rng.NextDouble() * 0.3f;
            var stroke = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.9f + (float)_rng.NextDouble() * 0.6f, 0.02f, 0.12f) },
                MaterialOverride = ink,
                Position = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 1.6f * size,
                Rotation = new Vector3(0, -angle, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            lines.AddChild(stroke);
        }

        lines.Scale = Vector3.One * 0.5f;
        Tween tween = lines.CreateTween();
        tween.TweenProperty(lines, "scale", Vector3.One * (1.1f + size * 0.3f), 0.18f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(ink, "albedo_color:a", 0f, 0.35f);
        tween.TweenCallback(Callable.From(lines.QueueFree));
    }

    /// <summary>Sparks off a car scraping along the rails: a short spray sideways and back.</summary>
    public void Scrape(Vector3 position, Vector3 away)
    {
        if (Disabled) return;
        CpuParticles3D sparks = Burst(position, 8, 0.3f, new Color(1f, 0.8f, 0.35f), 0.06f, 0.13f, glow: true);
        sparks.Direction = away;
        sparks.Spread = 35f;
        sparks.InitialVelocityMin = 4f;
        sparks.InitialVelocityMax = 8f;
        sparks.Gravity = new Vector3(0, -14f, 0);
    }

    /// <summary>A shower of colourful confetti.</summary>
    public void Confetti(Vector3 position, int amount = 160)
    {
        var confetti = Burst(position, amount, 3.5f, Colors.White, 0.25f, 0.45f, glow: false);
        confetti.Direction = Vector3.Up;
        confetti.Spread = 55f;
        confetti.InitialVelocityMin = 9f;
        confetti.InitialVelocityMax = 16f;
        confetti.Gravity = new Vector3(0, -7f, 0);
        confetti.DampingMin = 2f;
        confetti.DampingMax = 4f;
        confetti.AngularVelocityMin = -360f;
        confetti.AngularVelocityMax = 360f;
        var colors = new Gradient();
        colors.Offsets = [0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f];
        colors.Colors = [ShoutColors[0], ShoutColors[1], ShoutColors[2], ShoutColors[3], ShoutColors[4], new Color(0.8f, 0.5f, 1f)];
        confetti.ColorInitialRamp = colors;
    }

    private CpuParticles3D Burst(Vector3 position, int amount, float lifetime, Color color, float minScale, float maxScale, bool glow)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = glow ? BaseMaterial3D.BillboardModeEnum.Particles : BaseMaterial3D.BillboardModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            EmissionEnabled = glow,
            Emission = color,
            EmissionEnergyMultiplier = glow ? 2.5f : 0f,
        };

        var particles = new CpuParticles3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = position,
            Amount = Reduced ? Math.Max(4, amount / 3) : amount,
            Lifetime = lifetime,
            OneShot = true,
            Explosiveness = 1f,
            LocalCoords = false,
            Mesh = new QuadMesh { Size = glow ? Vector2.One : new Vector2(1f, 0.6f), Material = material },
            Color = color,
            ScaleAmountMin = minScale,
            ScaleAmountMax = maxScale,
            Emitting = true,
        };
        AddChild(particles);
        particles.Finished += particles.QueueFree;
        return particles;
    }
}

/// <summary>Dark tyre marks left on the road while cars slide; they fade away after a while.</summary>
public partial class SkidMarks : MeshInstance3D
{
    private const int MaxSegments = 1600;
    private const float Lifetime = 9f;
    private const float Width = 0.32f;

    private readonly ArrayMesh _mesh = new();
    private Vector3[] _vertices = [];
    private Color[] _colors = [];
    private readonly List<(Vector3 A, Vector3 B, Vector3 Side, float Born)> _segments = [];
    private readonly Dictionary<(object Car, int Wheel), Vector3> _last = [];
    private float _time;

    public override void _Ready()
    {
        Mesh = _mesh;
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
    }

    /// <summary>Call every frame per car with its rear wheel positions and whether it is sliding.</summary>
    public void Track(object car, Vector3 leftWheel, Vector3 rightWheel, bool skidding)
    {
        Add(car, 0, leftWheel, skidding);
        Add(car, 1, rightWheel, skidding);
    }

    public void Clear()
    {
        _segments.Clear();
        _last.Clear();
    }

    public override void _Process(double delta) => Rebuild(delta);

    private void Rebuild(double delta)
    {
        _time += (float)delta;
        _segments.RemoveAll(s => _time - s.Born > Lifetime);
        if (_segments.Count > MaxSegments) _segments.RemoveRange(0, _segments.Count - MaxSegments);

        _mesh.ClearSurfaces();
        if (_segments.Count == 0) return;

        int count = _segments.Count * 6;
        if (_vertices.Length != count)
        {
            _vertices = new Vector3[count];
            _colors = new Color[count];
        }

        int k = 0;
        foreach ((Vector3 a, Vector3 b, Vector3 side, float born) in _segments)
        {
            float alpha = 0.55f * Mathf.Clamp(1f - (_time - born) / Lifetime, 0f, 1f);
            var color = new Color(0.08f, 0.07f, 0.1f, alpha);
            Vector3 a0 = a - side, a1 = a + side, b0 = b - side, b1 = b + side;
            _vertices[k] = a0; _vertices[k + 1] = a1; _vertices[k + 2] = b1;
            _vertices[k + 3] = a0; _vertices[k + 4] = b1; _vertices[k + 5] = b0;
            for (int i = 0; i < 6; i++) _colors[k + i] = color;
            k += 6;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        arrays[(int)Godot.Mesh.ArrayType.Vertex] = _vertices;
        arrays[(int)Godot.Mesh.ArrayType.Color] = _colors;
        _mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
        _mesh.SurfaceSetMaterial(0, MaterialOverride);
    }

    private void Add(object car, int wheel, Vector3 position, bool skidding)
    {
        position.Y += 0.07f;
        if (!skidding)
        {
            _last.Remove((car, wheel));
            return;
        }

        if (!_last.TryGetValue((car, wheel), out Vector3 previous))
        {
            _last[(car, wheel)] = position;
            return;
        }

        if (previous.DistanceSquaredTo(position) < 0.35f * 0.35f) return;
        if (previous.DistanceSquaredTo(position) > 9f)
        {
            _last[(car, wheel)] = position; // teleported (reset/respawn): don't draw a streak
            return;
        }

        Vector3 dir = (position - previous).Normalized();
        Vector3 side = dir.Cross(Vector3.Up) * (Width / 2f);
        _segments.Add((previous, position, side, _time));
        _last[(car, wheel)] = position;
    }
}

/// <summary>Streaks rushing out from the centre of the screen while boosting.</summary>
public partial class SpeedLines : CanvasLayer
{
    private ShaderMaterial _material = null!;
    private float _intensity;

    public override void _Ready()
    {
        Layer = 1;
        _material = new ShaderMaterial { Shader = new Shader { Code = Code } };
        AddChild(new ColorRect
        {
            AnchorRight = 1,
            AnchorBottom = 1,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = _material,
        });
    }

    public void SetTarget(float target, float delta)
    {
        _intensity = Mathf.Lerp(_intensity, target, 1f - Mathf.Exp(-8f * delta));
        _material.SetShaderParameter("intensity", _intensity);
        Visible = _intensity > 0.01f;
    }

    private const string Code = """
        shader_type canvas_item;
        uniform float intensity = 0.0;

        float hash(float n) { return fract(sin(n) * 43758.5453); }

        void fragment() {
            vec2 uv = UV - 0.5;
            uv.x *= SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
            float angle = atan(uv.y, uv.x);
            float r = length(uv);
            float segment = floor((angle + 3.14159) / 6.28318 * 110.0);
            float h = hash(segment * 1.7 + floor(TIME * 14.0) * 3.1);
            float line = step(0.8, h) * smoothstep(0.22, 0.62, r);
            COLOR = vec4(1.0, 1.0, 1.0, line * intensity * 0.55);
        }
        """;
}
