using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Little things floating in the air around the camera, per theme: dust motes in the playroom, flour in the
/// kitchen, soap bubbles in the bathroom, butterflies and drifting leaves in the garden (fireflies at night).
/// The emitters follow the point the camera looks at (<see cref="Follow"/>); the particles stay where they are.
/// </summary>
public partial class Ambience : Node3D
{
    private readonly List<CpuParticles3D> _day = [];
    private readonly List<CpuParticles3D> _night = [];
    private TrackTheme _theme;

    /// <summary>Box around the followed point that particles appear in (half sizes).</summary>
    private static readonly Vector3 Area = new(50f, 7f, 50f);

    public void Build(TrackTheme theme)
    {
        foreach (Node child in GetChildren()) child.QueueFree();
        _day.Clear();
        _night.Clear();
        _theme = theme;
        switch (theme)
        {
            case TrackTheme.Kitchen:
                _day.Add(Add(Flecks(new Color(1f, 0.99f, 0.95f), 90, 0.12f, 0.25f, fall: 0.35f)));
                break;
            case TrackTheme.Bathroom:
                _day.Add(Add(Bubbles()));
                break;
            case TrackTheme.Sandbox:
                _day.Add(Add(Butterflies()));
                _day.Add(Add(Leaves()));
                _night.Add(Add(Fireflies()));
                break;
            default:
                _day.Add(Add(Motes(new Color(1f, 0.95f, 0.8f), 110)));
                break;
        }

        if (theme != TrackTheme.Sandbox) _night.Add(Add(Motes(new Color(0.7f, 0.8f, 1f), 50)));
        SetLight(Daylight.Day);
    }

    public void SetLight(Daylight light)
    {
        bool night = light == Daylight.Night;
        foreach (CpuParticles3D p in _day) p.Emitting = !night;
        foreach (CpuParticles3D p in _night) p.Emitting = night;
    }

    /// <summary>Moves the emitters to where the camera looks (a little ahead of the car).</summary>
    public void Follow(Vector3 point) => Position = point with { Y = 0f };

    /// <summary>Fewer particles on low graphics.</summary>
    public void SetReduced(bool reduced) => Visible = !reduced;

    private CpuParticles3D Add(CpuParticles3D particles)
    {
        particles.LocalCoords = false;
        particles.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        particles.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box;
        particles.EmissionBoxExtents = particles.EmissionBoxExtents == Vector3.One ? Area : particles.EmissionBoxExtents;
        particles.Position = particles.Position == Vector3.Zero ? new Vector3(0, Area.Y + 0.5f, 0) : particles.Position;
        particles.Preprocess = particles.Lifetime;
        AddChild(particles);
        return particles;
    }

    private static Gradient FadeInOut(float peak)
    {
        var g = new Gradient();
        g.SetColor(0, new Color(1, 1, 1, 0));
        g.AddPoint(0.25f, new Color(1, 1, 1, peak));
        g.AddPoint(0.75f, new Color(1, 1, 1, peak));
        g.SetColor(g.GetPointCount() - 1, new Color(1, 1, 1, 0));
        return g;
    }

    /// <summary>Grows in at the start and shrinks away at the end (for things that can't fade).</summary>
    private static Curve PopInOut()
    {
        var c = new Curve();
        c.AddPoint(new Vector2(0f, 0f));
        c.AddPoint(new Vector2(0.08f, 1f));
        c.AddPoint(new Vector2(0.92f, 1f));
        c.AddPoint(new Vector2(1f, 0f));
        return c;
    }

    private static StandardMaterial3D Sprite(bool additive) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
        VertexColorUseAsAlbedo = true,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
        AlbedoTexture = Playroom.SoftDot,
        DisableReceiveShadows = true,
    };

    /// <summary>Dust motes: tiny glinting dots drifting every which way.</summary>
    private static CpuParticles3D Motes(Color color, int amount) => new()
    {
        Name = "Motes",
        Amount = amount,
        Lifetime = 9f,
        Mesh = new QuadMesh { Size = Vector2.One, Material = Sprite(additive: true) },
        Color = color,
        ColorRamp = FadeInOut(0.7f),
        Gravity = new Vector3(0, -0.04f, 0),
        Direction = Vector3.Up,
        Spread = 180f,
        InitialVelocityMin = 0.1f,
        InitialVelocityMax = 0.5f,
        ScaleAmountMin = 0.08f,
        ScaleAmountMax = 0.2f,
    };

    /// <summary>Flecks (flour) sinking slowly and swaying.</summary>
    private static CpuParticles3D Flecks(Color color, int amount, float min, float max, float fall) => new()
    {
        Name = "Flecks",
        Amount = amount,
        Lifetime = 10f,
        Mesh = new QuadMesh { Size = Vector2.One, Material = Sprite(additive: false) },
        Color = color,
        ColorRamp = FadeInOut(0.85f),
        Gravity = new Vector3(0.05f, -fall, 0),
        Spread = 180f,
        InitialVelocityMin = 0.1f,
        InitialVelocityMax = 0.4f,
        ScaleAmountMin = min,
        ScaleAmountMax = max,
    };

    /// <summary>Soap bubbles: see-through spheres with a rainbow sheen, rising slowly.</summary>
    private static CpuParticles3D Bubbles()
    {
        var material = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;

                    void fragment() {
                        float rim = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
                        // Thin-film colours swirling over the edge, a bright window glint.
                        float hue = rim * 3.0 + NORMAL.y * 1.5 + TIME * 0.2;
                        vec3 film = 0.6 + 0.4 * cos(6.2832 * (hue + vec3(0.0, 0.33, 0.67)));
                        vec3 h = normalize(vec3(0.4, 0.6, 0.7));
                        float glint = smoothstep(0.93, 0.96, dot(NORMAL, h));
                        ALBEDO = mix(film, vec3(1.0), glint);
                        ALPHA = (pow(rim, 2.5) * 0.75 + glint * 0.9) * COLOR.a;
                    }
                    """,
            },
        };
        return new CpuParticles3D
        {
            Name = "Bubbles",
            Amount = 40,
            Lifetime = 12f,
            Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 16, Rings = 8, Material = material },
            ColorRamp = FadeInOut(1f),
            Gravity = new Vector3(0.1f, 0.12f, 0.05f),
            Spread = 180f,
            InitialVelocityMin = 0.2f,
            InitialVelocityMax = 0.6f,
            ScaleAmountMin = 1.2f,
            ScaleAmountMax = 2.6f,
            EmissionBoxExtents = new Vector3(Area.X * 0.7f, 2f, Area.Z * 0.7f),
            Position = new Vector3(0, 3f, 0),
        };
    }

    /// <summary>Butterflies: two wings flapping (in the shader), wandering in the warm air.</summary>
    private static CpuParticles3D Butterflies()
    {
        // Two triangles-pairs as wings either side of a thin body, lying flat; the shader folds them up and down.
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 a = new(0, 0, 0), b = new(0.25f, 0, side * 0.6f), c = new(-0.3f, 0, side * 0.55f), d = new(0.05f, 0, side * 0.05f);
            st.SetNormal(Vector3.Up);
            st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
            st.AddVertex(d); st.AddVertex(b); st.AddVertex(a);
        }

        var material = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode unshaded, cull_disabled, shadows_disabled;

                    void vertex() {
                        float flap = sin(TIME * 16.0 + float(INSTANCE_ID) * 1.7);
                        float side = abs(VERTEX.z);
                        VERTEX.y += side * flap * 0.9;
                        VERTEX.z *= 1.0 - abs(flap) * 0.35;
                    }

                    void fragment() {
                        ALBEDO = COLOR.rgb;
                        ALPHA = COLOR.a;
                        ALPHA_SCISSOR_THRESHOLD = 0.5;
                    }
                    """,
            },
        };
        var colors = new Gradient();
        colors.SetColor(0, new Color(1f, 0.85f, 0.2f));
        colors.AddPoint(0.33f, new Color(1f, 1f, 1f));
        colors.AddPoint(0.66f, new Color(1f, 0.5f, 0.2f));
        colors.SetColor(colors.GetPointCount() - 1, new Color(0.5f, 0.7f, 1f));
        ArrayMesh mesh = st.Commit();
        mesh.SurfaceSetMaterial(0, material);
        return new CpuParticles3D
        {
            Name = "Butterflies",
            Amount = 10,
            Lifetime = 14f,
            Mesh = mesh,
            ColorInitialRamp = colors,
            Gravity = Vector3.Zero,
            Direction = new Vector3(1, 0.1f, 0),
            Spread = 180f,
            Flatness = 0.85f,
            InitialVelocityMin = 1.2f,
            InitialVelocityMax = 2.5f,
            ScaleAmountMin = 1.2f,
            ScaleAmountMax = 1.8f,
            ScaleAmountCurve = PopInOut(),
            EmissionBoxExtents = new Vector3(Area.X, 2.5f, Area.Z),
            Position = new Vector3(0, 3.5f, 0),
        };
    }

    /// <summary>Leaves and seeds drifting down, turning over as they fall.</summary>
    private static CpuParticles3D Leaves()
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var colors = new Gradient();
        colors.SetColor(0, new Color(0.45f, 0.75f, 0.3f));
        colors.AddPoint(0.5f, new Color(0.95f, 0.8f, 0.3f));
        colors.SetColor(colors.GetPointCount() - 1, new Color(0.9f, 0.5f, 0.25f));
        return new CpuParticles3D
        {
            Name = "Leaves",
            Amount = 24,
            Lifetime = 9f,
            Mesh = new QuadMesh { Size = new Vector2(0.45f, 0.25f), Material = material },
            ColorInitialRamp = colors,
            Gravity = new Vector3(0.4f, -0.9f, 0.2f),
            Spread = 180f,
            InitialVelocityMin = 0.3f,
            InitialVelocityMax = 1f,
            AngularVelocityMin = -200f,
            AngularVelocityMax = 200f,
            AngleMin = 0f,
            AngleMax = 360f,
            ScaleAmountMin = 0.8f,
            ScaleAmountMax = 1.4f,
            EmissionBoxExtents = new Vector3(Area.X, 2f, Area.Z),
            Position = new Vector3(0, 12f, 0),
        };
    }

    /// <summary>Fireflies over the night garden: glowing dots that pulse on and off.</summary>
    private static CpuParticles3D Fireflies()
    {
        var blink = new Gradient();
        blink.SetColor(0, new Color(1, 1, 1, 0));
        blink.AddPoint(0.15f, new Color(1, 1, 1, 1));
        blink.AddPoint(0.3f, new Color(1, 1, 1, 0.1f));
        blink.AddPoint(0.5f, new Color(1, 1, 1, 1));
        blink.AddPoint(0.7f, new Color(1, 1, 1, 0.1f));
        blink.AddPoint(0.85f, new Color(1, 1, 1, 1));
        blink.SetColor(blink.GetPointCount() - 1, new Color(1, 1, 1, 0));
        StandardMaterial3D material = Sprite(additive: true);
        return new CpuParticles3D
        {
            Name = "Fireflies",
            Amount = 60,
            Lifetime = 8f,
            Mesh = new QuadMesh { Size = Vector2.One, Material = material },
            Color = new Color(0.85f, 1f, 0.35f),
            ColorRamp = blink,
            Gravity = Vector3.Zero,
            Spread = 180f,
            InitialVelocityMin = 0.3f,
            InitialVelocityMax = 1.2f,
            ScaleAmountMin = 0.18f,
            ScaleAmountMax = 0.32f,
            EmissionBoxExtents = new Vector3(Area.X, 3f, Area.Z),
            Position = new Vector3(0, 3.5f, 0),
        };
    }
}
