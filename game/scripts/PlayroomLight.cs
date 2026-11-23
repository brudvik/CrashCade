using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Light and mood per race: <see cref="SetLight"/> switches day, evening and night (night lights from
/// <c>PlayroomNight.cs</c>, sunset windows for the evening), shafts of sunlight from the windows with dust in them,
/// steam from pots, and the colour grade for the theme (<see cref="Grade"/>).
/// </summary>
public partial class Playroom
{
    private readonly List<(MeshInstance3D Mesh, Material Evening)> _eveningSwaps = [];
    private readonly List<LightShaft> _shafts = [];
    private Daylight _light;

    /// <summary>The look for day, evening or night: night lights, windows, the shafts of light.</summary>
    public void SetLight(Daylight light)
    {
        _light = light;
        SetNight(light == Daylight.Night);
        if (light == Daylight.Evening)
        {
            foreach ((MeshInstance3D mesh, Material evening) in _eveningSwaps) mesh.MaterialOverride = evening;
        }

        foreach (LightShaft shaft in _shafts) shaft.Apply(light);
    }

    private void EveningSwap(MeshInstance3D mesh, Material evening) => _eveningSwaps.Add((mesh, evening));

    /// <summary>
    /// Colour grade for the theme and light: a tint multiplied over the picture, saturation and contrast, and how dark
    /// the corners go.
    /// </summary>
    public (Color Tint, float Saturation, float Contrast, float Vignette) Grade(Daylight light)
    {
        (Color tint, float saturation, float contrast) = _theme switch
        {
            TrackTheme.Kitchen => (new Color(1f, 0.98f, 0.93f), 1.05f, 1.02f),
            TrackTheme.Bathroom => (new Color(0.95f, 0.99f, 1f), 1.0f, 1.05f),
            TrackTheme.Sandbox => (new Color(1f, 1f, 0.95f), 1.14f, 1.04f),
            _ => (new Color(1f, 0.97f, 0.92f), 1.06f, 1.03f),
        };

        return light switch
        {
            Daylight.Evening => (tint * new Color(1f, 0.97f, 0.93f), saturation * 1.03f, contrast * 1.03f, 0.3f),
            Daylight.Night => (tint.Lerp(new Color(0.92f, 0.95f, 1f), 0.7f), saturation * 0.95f, contrast, 0.38f),
            _ => (tint, saturation, contrast, 0.24f),
        };
    }

    /// <summary>Steam rising from a pot: soft white puffs that swell and fade (<paramref name="size"/> = width of the pot).</summary>
    private static CpuParticles3D Steam(float size)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            AlbedoTexture = SoftDot,
        };
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 0));
        fade.AddPoint(0.2f, new Color(1, 1, 1, 0.45f));
        fade.SetColor(fade.GetPointCount() - 1, new Color(1, 1, 1, 0));
        var grow = new Curve();
        grow.AddPoint(new Vector2(0, 0.4f));
        grow.AddPoint(new Vector2(1, 1.6f));
        return new CpuParticles3D
        {
            Name = "Steam",
            Amount = 14,
            Lifetime = 4.5f,
            Mesh = new QuadMesh { Size = Vector2.One, Material = material },
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = size * 0.3f,
            Direction = Vector3.Up,
            Spread = 12f,
            Gravity = new Vector3(0.4f, 0.6f, 0),
            InitialVelocityMin = size * 0.25f,
            InitialVelocityMax = size * 0.45f,
            ScaleAmountMin = size * 0.6f,
            ScaleAmountMax = size * 1.0f,
            ScaleAmountCurve = grow,
            ColorRamp = fade,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Preprocess = 4f,
        };
    }

    private static ImageTexture? _softDot;

    /// <summary>A soft round white dot (alpha falls off to the edge), for puffs and motes.</summary>
    public static ImageTexture SoftDot
    {
        get
        {
            if (_softDot != null) return _softDot;
            const int size = 32;
            var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f).Length() / (size / 2f);
                    float a = Mathf.Clamp(1f - d, 0f, 1f);
                    image.SetPixel(x, y, new Color(1, 1, 1, a * a * (3f - 2f * a)));
                }
            }

            _softDot = ImageTexture.CreateFromImage(image);
            return _softDot;
        }
    }

    /// <summary>
    /// A shaft of light from a window down to the floor, with the window's cross in it, a bright patch where it lands
    /// and dust floating in it. Its angle and colour follow the light: high and pale by day, low and orange in the
    /// evening, faint and blue at night.
    /// </summary>
    private void AddShaft(Node3D window, float width, float height, float sill, bool frosted)
    {
        var shaft = new LightShaft(window, width, height, sill, frosted);
        _shafts.Add(shaft);
        shaft.Apply(_light);
    }

    private sealed class LightShaft
    {
        private static readonly Shader BeamShader = new()
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

                uniform vec3 color : source_color = vec3(1.0, 0.92, 0.75);
                uniform float strength = 0.1;
                uniform bool bars = true;
                varying vec3 local;

                void vertex() {
                    local = VERTEX;
                }

                void fragment() {
                    // Along the shaft: from the window (0) to the floor (1), strongest near the window.
                    float along = local.z + 0.5;
                    float fade = smoothstep(0.0, 0.06, along) * (1.0 - smoothstep(0.35, 1.0, along));
                    float edge = 1.0 - smoothstep(0.3, 0.5, max(abs(local.x), abs(local.y)));
                    float cross = bars ? step(0.025, abs(local.x)) * step(0.025, abs(local.y - 0.05)) : 1.0;
                    // Faces seen edge-on fade out, so the box's outline never shows.
                    float facing = smoothstep(0.05, 0.6, abs(dot(NORMAL, VIEW)));
                    ALBEDO = color;
                    // Rays: brighter and fainter streaks along the shaft.
                    float rays = 0.55 + 0.45 * sin(local.x * 23.0 + local.y * 7.0) * sin(local.x * 9.0 - local.y * 13.0 + 1.3);
                    ALPHA = strength * fade * mix(0.35, 1.0, edge) * cross * facing * rays;
                }
                """,
        };

        private static readonly Shader PoolShader = new()
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

                uniform vec3 color : source_color = vec3(1.0, 0.92, 0.75);
                uniform float strength = 0.2;
                uniform bool bars = true;

                void fragment() {
                    vec2 p = UV - 0.5;
                    float edge = (1.0 - smoothstep(0.38, 0.5, abs(p.x))) * (1.0 - smoothstep(0.36, 0.5, abs(p.y)));
                    float cross = bars ? step(0.02, abs(p.x)) * step(0.02, abs(p.y + 0.05)) : 1.0;
                    ALBEDO = color;
                    ALPHA = strength * edge * cross;
                }
                """,
        };

        private readonly Node3D _window;
        private readonly float _width, _height, _sill;
        private readonly bool _frosted;
        private readonly MeshInstance3D _beam, _pool;
        private readonly ShaderMaterial _beamMaterial, _poolMaterial;
        private readonly CpuParticles3D _dust;

        public LightShaft(Node3D window, float width, float height, float sill, bool frosted)
        {
            _window = window;
            _width = width;
            _height = height;
            _sill = sill;
            _frosted = frosted;
            _beamMaterial = new ShaderMaterial { Shader = BeamShader };
            _beamMaterial.SetShaderParameter("bars", !frosted);
            _poolMaterial = new ShaderMaterial { Shader = PoolShader };
            _poolMaterial.SetShaderParameter("bars", !frosted);
            _beam = new MeshInstance3D { Name = "LightShaft", Mesh = new BoxMesh { Size = Vector3.One }, MaterialOverride = _beamMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _pool = new MeshInstance3D { Name = "LightPool", Mesh = new PlaneMesh { Size = Vector2.One }, MaterialOverride = _poolMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            window.AddChild(_beam);
            window.AddChild(_pool);

            var mote = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                VertexColorUseAsAlbedo = true,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                AlbedoTexture = SoftDot,
            };
            var twinkle = new Gradient();
            twinkle.SetColor(0, new Color(1, 1, 1, 0));
            twinkle.AddPoint(0.5f, new Color(1, 1, 1, 0.9f));
            twinkle.SetColor(twinkle.GetPointCount() - 1, new Color(1, 1, 1, 0));
            _dust = new CpuParticles3D
            {
                Name = "Dust",
                Amount = 70,
                Lifetime = 7f,
                Preprocess = 7f,
                Mesh = new QuadMesh { Size = Vector2.One, Material = mote },
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Points,
                Gravity = new Vector3(0, -0.15f, 0),
                Spread = 180f,
                InitialVelocityMin = 0.2f,
                InitialVelocityMax = 0.9f,
                ScaleAmountMin = 0.5f,
                ScaleAmountMax = 1.3f,
                ColorRamp = twinkle,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            if (!frosted) window.AddChild(_dust);
        }

        public void Apply(Daylight light)
        {
            (float angle, Color color, float beam, float pool) = light switch
            {
                Daylight.Evening => (22f, new Color(1f, 0.6f, 0.32f), 0.45f, 0.45f),
                Daylight.Night => (34f, new Color(0.5f, 0.62f, 1f), 0.12f, 0.2f),
                _ => (40f, new Color(1f, 0.93f, 0.78f), 0.3f, 0.32f),
            };
            if (_frosted)
            {
                beam *= 0.5f;
                pool *= 0.6f;
            }

            float a = Mathf.DegToRad(angle);
            // Into the room (+Z of the window), down, and a little to one side.
            Vector3 dir = new Vector3(0.3f, -Mathf.Sin(a), Mathf.Cos(a)).Normalized();
            var centre = new Vector3(0, _sill + _height / 2f, 0.6f);
            float toFloor = centre.Y / -dir.Y;
            float length = toFloor * 1.05f;
            _beam.Transform = new Transform3D(new Basis(new Vector3(_width, 0, 0), new Vector3(0, _height, 0), dir * length), centre + dir * length / 2f);

            // Where it lands: the window projected along the light onto the floor.
            Vector3 up = new Vector3(0, _height, 0) + dir * (_height / -dir.Y);
            Vector3 land = centre + dir * toFloor;
            _pool.Transform = new Transform3D(new Basis(new Vector3(_width, 0, 0), Vector3.Up, new Vector3(-up.X, 0, -up.Z)), new Vector3(land.X, 0.09f, land.Z));

            _beamMaterial.SetShaderParameter("color", color);
            _beamMaterial.SetShaderParameter("strength", beam);
            _poolMaterial.SetShaderParameter("color", color);
            _poolMaterial.SetShaderParameter("strength", pool);

            // Dust in the upper two thirds of the shaft, catching the light.
            var points = new Vector3[160];
            var rng = new Random(7);
            for (int i = 0; i < points.Length; i++)
            {
                float t = 0.05f + rng.NextSingle() * 0.6f;
                points[i] = centre + dir * (length * t) + new Vector3((rng.NextSingle() - 0.5f) * _width * 0.8f, (rng.NextSingle() - 0.5f) * _height * 0.8f, 0);
            }

            _dust.EmissionPoints = points;
            _dust.Color = color.Lightened(0.3f) with { A = light == Daylight.Night ? 0.5f : 1f };
        }
    }
}
