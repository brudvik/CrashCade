using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// Bathroom track features: a giant toothbrush laid across a tub of bath water as the bridge, soap suds on the
/// road, a sponge as the ramp, soap bars for the narrowing and a mother duck with her ducklings in place of the
/// big ball. Same <see cref="TrackFeatures"/> as the simulation; the ducks follow the ball's position.
/// </summary>
public partial class TrackProps
{
    private static readonly Color[] SoapBlockColors =
    [
        new(1f, 0.72f, 0.8f),
        new(0.7f, 0.92f, 0.82f),
        new(0.8f, 0.75f, 1f),
    ];

    private static readonly Color DuckYellow = new(1f, 0.82f, 0.15f);

    /// <summary>The mother duck (child 0) and her ducklings, or null outside the bathroom.</summary>
    private Node3D? _ducks;

    /// <summary>
    /// A toothbrush handle laid across a bathtub full of foamy water. The road and rails stop at the tub (see
    /// <see cref="TrackBuilder"/>); the water sits just above the floor so a car that falls in sinks out of sight.
    /// </summary>
    private Node3D ToothbrushBridge(Bridge bridge)
    {
        var root = new Node3D { Name = "Bridge" };
        float hw = _track.HalfWidth;
        float outer = hw + DishMargin;
        var water = new ShaderMaterial { Shader = new Shader { Code = BathWaterShader } };
        var handle = Toon.Paint(new Color(0.3f, 0.78f, 0.85f));
        var stripe = Toon.Material(new Color(0.97f, 0.97f, 1f), 0.25f);
        var grip = Toon.Material(new Color(0.55f, 0.88f, 0.95f), 0.6f);
        var enamel = Toon.Material(new Color(0.98f, 0.98f, 0.97f), 0.2f);
        const float step = 2f;

        for (float d = bridge.Start; d < bridge.End - 0.01f; d += step)
        {
            float length = MathF.Min(step, bridge.End - d);
            float mid = d + length / 2f;

            (Vector3 waterAt, float yaw) = Frame(mid, 0f, 0.01f);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(length + 0.15f, outer * 2f) },
                MaterialOverride = water,
                Position = waterAt,
                Rotation = new Vector3(0, yaw, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });

            // The handle: rounded plastic with a white stripe down the middle and rubber grip bumps along the edges.
            (Vector3 deckAt, _) = Frame(mid, bridge.Center, -0.18f);
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.02f, 0.5f, bridge.Width - 0.5f) }, handle, deckAt, new Vector3(0, yaw, 0)));
            foreach (float side in new[] { -1f, 1f })
            {
                (Vector3 edgeAt, _) = Frame(mid, bridge.Center + side * (bridge.Width / 2f - 0.3f), -0.23f);
                root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.3f, Height = length + 0.02f }, handle, edgeAt, new Vector3(0, yaw, Mathf.Pi / 2f)));
            }

            (Vector3 stripeAt, _) = Frame(mid, bridge.Center, 0.075f);
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.02f, 0.02f, 1.1f) }, stripe, stripeAt, new Vector3(0, yaw, 0)));
            // One pair of grip bumps per piece.
            foreach (float side in new[] { -1f, 1f })
            {
                (Vector3 at, _) = Frame(mid, bridge.Center + side * (bridge.Width / 2f - 1f), 0.06f);
                var bump = Mesh(new SphereMesh { Radius = 0.4f, Height = 0.3f, IsHemisphere = true }, grip, at, new Vector3(0, yaw, 0));
                bump.Scale = new Vector3(1.4f, 1f, 1f);
                root.AddChild(bump);
            }

            // The tub's long sides with a rolled rim.
            foreach (float side in new[] { -1f, 1f })
            {
                (Vector3 wallAt, _) = Frame(mid, side * (outer + 0.5f), 0.7f);
                root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.05f, 1.4f, 1f) }, enamel, wallAt, new Vector3(0, yaw, 0)));
                (Vector3 rimAt, _) = Frame(mid, side * (outer + 0.5f), 1.4f);
                root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.55f, BottomRadius = 0.55f, Height = length + 0.06f }, enamel, rimAt, new Vector3(0, yaw, Mathf.Pi / 2f)));
            }
        }

        // Low ends of the tub, open where the toothbrush crosses, and caps on the cut-off rails.
        foreach ((float distance, float outward) in new[] { (bridge.Start - 0.5f, -1f), (bridge.End + 0.5f, 1f) })
        {
            (_, float yaw) = Frame(distance, 0f);
            AddDishEnd(root, distance, -outer - 1f, bridge.MinLateral - 0.15f, yaw, enamel);
            AddDishEnd(root, distance, bridge.MaxLateral + 0.15f, outer + 1f, yaw, enamel);
            foreach (float side in new[] { -1f, 1f })
            {
                (Vector3 capAt, _) = Frame(distance - outward * 0.65f, side * (hw + TrackBuilder.RailThickness / 2f), 0.5f);
                root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.3f, 1f, TrackBuilder.RailThickness) }, enamel, capAt, new Vector3(0, yaw, 0)));
            }
        }

        // Foam heaps, a floating soap bar and a little duck in the water, clear of the toothbrush.
        var foam = Toon.Material(new Color(0.97f, 0.98f, 1f), 0.4f);
        for (int i = 0; i < 24; i++)
        {
            float d = bridge.Start + 1f + _rng.NextSingle() * (bridge.End - bridge.Start - 2f);
            float side = _rng.NextSingle() < 0.5f ? -1f : 1f;
            float edge = side < 0f ? bridge.MinLateral : bridge.MaxLateral;
            float lateral = edge + side * (1.4f + _rng.NextSingle() * (outer - MathF.Abs(edge) - 2.2f));
            (Vector3 at, float yaw) = Frame(d, lateral, 0.05f);
            if (i == 5)
            {
                root.AddChild(Mesh(new CapsuleMesh { Radius = 0.6f, Height = 2.4f }, Toon.Material(new Color(1f, 0.72f, 0.8f), 0.25f), at + new Vector3(0, 0.15f, 0), new Vector3(0, yaw, Mathf.Pi / 2f)));
            }
            else if (i == 11)
            {
                Node3D duck = Playroom.RubberDuck(1.3f, DuckYellow);
                duck.Position = at;
                duck.Rotation = new Vector3(0, yaw + _rng.NextSingle() * Mathf.Tau, 0);
                root.AddChild(duck);
            }
            else
            {
                float r = 0.5f + _rng.NextSingle() * 0.8f;
                var heap = Mesh(new SphereMesh { Radius = r, Height = r, IsHemisphere = true }, foam, at);
                heap.Scale = new Vector3(1.3f, 0.8f, 1f);
                root.AddChild(heap);
            }
        }

        return root;
    }

    /// <summary>Soap suds over a patch of road: a pale foam sheet in overlapping blobs with bubbles on top.</summary>
    private Node3D Suds(SurfacePatch patch)
    {
        var root = new Node3D { Name = "Soap" };
        var foam = Toon.Material(new Color(0.93f, 0.97f, 1f), 0.3f);
        var tint = Toon.Material(new Color(0.78f, 0.9f, 1f), 0.3f);
        var bubble = Toon.Paint(new Color(0.96f, 0.98f, 1f));
        var pink = Toon.Paint(new Color(1f, 0.85f, 0.95f));
        int count = Math.Max(5, (int)(patch.Length * patch.Width / 7f));
        for (int i = 0; i < count; i++)
        {
            float r = 1.1f + _rng.NextSingle() * 1.1f;
            float d = patch.Distance + r * 0.6f + _rng.NextSingle() * MathF.Max(0f, patch.Length - r * 1.2f);
            float lateral = patch.MinLateral + r * 0.6f + _rng.NextSingle() * MathF.Max(0f, patch.Width - r * 1.2f);
            (Vector3 at, float yaw) = Frame(d, lateral, 0.06f + i * 0.0005f);
            var rotation = new Vector3(0, yaw + _rng.NextSingle() * Mathf.Tau, 0);
            var blob = Mesh(new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 0.04f, RadialSegments = 20 }, i % 4 == 0 ? tint : foam, at, rotation);
            blob.Scale = new Vector3(1f + _rng.NextSingle() * 0.6f, 1f, 1f);
            blob.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            root.AddChild(blob);

            // A few bubbles sitting on the foam.
            int bubbles = 1 + _rng.Next(3);
            for (int k = 0; k < bubbles; k++)
            {
                float br = 0.12f + _rng.NextSingle() * 0.22f;
                float a = _rng.NextSingle() * Mathf.Tau;
                float off = _rng.NextSingle() * r * 0.7f;
                var b = Mesh(new SphereMesh { Radius = br, Height = br * 2f, RadialSegments = 10, Rings = 5 }, k == 2 ? pink : bubble, at + new Vector3(MathF.Cos(a) * off, br * 0.8f, MathF.Sin(a) * off));
                b.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                root.AddChild(b);
            }
        }

        return root;
    }

    /// <summary>A big bath sponge lying on the road as a ramp: yellow foam with a green scrubbing top.</summary>
    private Node3D Sponge(Ramp ramp)
    {
        const float rise = 0.75f;
        float depth = ramp.Depth + 0.4f;
        (Vector3 position, float yaw) = Frame(ramp.Distance - depth / 2f, ramp.CenterLateral, rise / 2f);
        var root = new Node3D { Name = "Ramp", Position = position, Rotation = new Vector3(0, yaw, 0) };
        var sponge = Toon.Material(new Color(1f, 0.85f, 0.35f), 1f);
        root.AddChild(Mesh(new PrismMesh { Size = new Vector3(depth, rise, ramp.Width), LeftToRight = 1f }, sponge, Vector3.Zero));
        float slope = MathF.Atan2(rise, depth);
        float length = MathF.Sqrt(depth * depth + rise * rise);
        var top = new Node3D { Position = new Vector3(0, 0.06f, 0), Rotation = new Vector3(0, 0, slope) };
        root.AddChild(top);
        top.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.1f, 0.14f, ramp.Width) }, Toon.Material(new Color(0.3f, 0.7f, 0.35f), 1f), Vector3.Zero));

        // Pores on the sides.
        var pore = Toon.Material(new Color(0.85f, 0.65f, 0.2f), 1f);
        foreach (float z in new[] { -1f, 1f })
        {
            for (int i = 0; i < 4; i++)
            {
                float x = -depth / 2f + 0.6f + i * (depth - 0.8f) / 4f;
                float h = -rise / 2f + 0.15f + (x + depth / 2f) / depth * rise * 0.5f;
                root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.04f }, pore, new Vector3(x, h, z * (ramp.Width / 2f + 0.01f)), new Vector3(Mathf.Pi / 2f, 0, 0)));
            }
        }

        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.16f, rise + 0.12f, ramp.Width) }, sponge, new Vector3(depth / 2f, 0f, 0)));
        return root;
    }

    /// <summary>A mother duck (as big as the beach ball) and three ducklings. Placed every frame by <see cref="UpdateDucks"/>.</summary>
    private static Node3D DuckFamily()
    {
        var root = new Node3D { Name = "Ducks", Visible = false };
        root.AddChild(Playroom.RubberDuck(Hazards.BallRadius * 1.8f, DuckYellow));
        for (int i = 0; i < 3; i++) root.AddChild(Playroom.RubberDuck(1.2f, DuckYellow.Lightened(0.1f)));
        return root;
    }

    /// <summary>The ducks waddle in a row along the ball's path: the mother where the ball is, the ducklings behind her.</summary>
    private void UpdateDucks(BallState? ball)
    {
        _ducks!.Visible = ball.HasValue;
        if (ball is not { } b) return;
        SVector2 direction = b.Velocity.LengthSquared() > 0.001f ? SVector2.Normalize(b.Velocity) : SVector2.UnitX;
        float yaw = -MathF.Atan2(direction.Y, direction.X);
        float travelled = b.RollAngle * b.Radius;
        for (int i = 0; i < _ducks.GetChildCount(); i++)
        {
            var duck = _ducks.GetChild<Node3D>(i);
            float back = i == 0 ? 0f : 2.3f + (i - 1) * 1.5f;
            float phase = travelled * (i == 0 ? 2.2f : 4f) + i * 1.3f;
            float bob = MathF.Abs(MathF.Sin(phase)) * (i == 0 ? 0.25f : 0.15f);
            duck.Position = (b.Position - direction * back).ToGodot(bob);
            duck.Rotation = new Vector3(MathF.Sin(phase) * 0.16f, yaw, 0);
        }
    }

    private readonly List<Node3D> _drainSwirls = [];
    private readonly List<ShowerRig> _showerRigs = [];

    /// <summary>Test aid (<c>--shower-on</c>): draw the shower running all the time (only the look; the simulation is unchanged).</summary>
    public static bool ForceShower;

    /// <summary>
    /// A plughole: a pool of swirling water as wide as the pull, a chrome grate with slots in the middle and a few
    /// bubbles circling it. The swirl turns in <see cref="UpdateBathroom"/>; a quiet gurgle plays near it.
    /// </summary>
    private Node3D DrainMesh(Drain drain)
    {
        SVector2 middle = TrackFeatures.DrainPosition(_track, drain);
        var root = new Node3D { Name = "Drain", Position = middle.ToGodot(0f) };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = drain.Radius, BottomRadius = drain.Radius, Height = 0.02f, RadialSegments = 48 },
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = DrainSwirlShader } },
            Position = new Vector3(0, 0.07f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        var chrome = Toon.Material(new Color(0.82f, 0.85f, 0.9f), 0.2f);
        var hole = Toon.Material(new Color(0.08f, 0.09f, 0.14f), 0.9f);
        root.AddChild(Mesh(new CylinderMesh { TopRadius = Drain.CoreRadius, BottomRadius = Drain.CoreRadius, Height = 0.06f, RadialSegments = 32 }, hole, new Vector3(0, 0.09f, 0)));
        root.AddChild(Mesh(new TorusMesh { InnerRadius = Drain.CoreRadius - 0.12f, OuterRadius = Drain.CoreRadius + 0.15f, Rings = 32 }, chrome, new Vector3(0, 0.12f, 0)));
        for (int i = -2; i <= 2; i++)
        {
            float width = MathF.Sqrt(MathF.Max(0.1f, Drain.CoreRadius * Drain.CoreRadius - i * 0.42f * (i * 0.42f))) * 2f - 0.2f;
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.16f, 0.06f, width) }, chrome, new Vector3(i * 0.42f, 0.14f, 0)));
        }

        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(Drain.CoreRadius * 2f - 0.2f, 0.06f, 0.16f) }, chrome, new Vector3(0, 0.15f, 0)));

        // Bubbles and a bit of foam riding the swirl.
        var swirl = new Node3D { Name = "Swirl" };
        var bubble = Toon.Paint(new Color(0.95f, 0.98f, 1f));
        for (int i = 0; i < 9; i++)
        {
            float a = i * Mathf.Tau / 9f;
            float r = Drain.CoreRadius + 0.5f + (i % 3) * (drain.Radius - Drain.CoreRadius - 1f) / 2f;
            float size = 0.12f + (i % 4) * 0.06f;
            var b = Mesh(new SphereMesh { Radius = size, Height = size * 2f, RadialSegments = 10, Rings = 5 }, bubble, new Vector3(MathF.Cos(a) * r, 0.12f, MathF.Sin(a) * r));
            b.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            swirl.AddChild(b);
        }

        root.AddChild(swirl);
        _drainSwirls.Add(swirl);

        var gurgle = new AudioStreamPlayer3D
        {
            Stream = Synth.ToWav(Synth.Gurgle(), loop: true),
            Bus = "Sfx",
            UnitSize = 6f,
            MaxDistance = 45f,
            VolumeDb = -8f,
            Position = new Vector3(0, 0.5f, 0),
            Autoplay = true,
        };
        root.AddChild(gurgle);
        return root;
    }

    /// <summary>
    /// The shower: a chrome pipe up from the side of the road and over it, with a big rain head above the middle
    /// of the stretch. Water falls when it runs, the road under it shines wet, and it drips just before.
    /// </summary>
    private Node3D ShowerRigMesh(Shower shower)
    {
        float length = shower.End - shower.Start;
        float mid = shower.Start + length / 2f;
        float hw = _track.HalfWidth;
        const float height = 6f;
        (Vector3 center, float yaw) = Frame(mid, 0f);
        var root = new Node3D { Name = "Shower", Position = center, Rotation = new Vector3(0, yaw, 0) };
        var chrome = Toon.Material(new Color(0.82f, 0.85f, 0.9f), 0.2f);
        var head = Toon.Material(new Color(0.9f, 0.92f, 0.96f), 0.25f);
        var nozzle = Toon.Material(new Color(0.55f, 0.6f, 0.68f), 0.4f);

        // Local frame: x along the road, z across it (positive = right). The pipe stands on the side of the road
        // away from the camera (which looks from +z), so it never hides the cars; the rig is turned round if the
        // right-hand side is the near one.
        var rig = new Node3D { Name = "Rig" };
        root.AddChild(rig);
        (_, SVector2 tangent) = _track.SampleAt(mid);
        if (tangent.X > 0f) rig.Rotation = new Vector3(0, Mathf.Pi, 0);
        float side = hw + 2f;
        rig.AddChild(Mesh(new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.35f, Height = height }, chrome, new Vector3(0, height / 2f, side)));
        rig.AddChild(Mesh(new CylinderMesh { TopRadius = 0.9f, BottomRadius = 1.1f, Height = 0.4f }, chrome, new Vector3(0, 0.2f, side)));
        // The head hangs over the edge of the road (not over the middle, where it would hide the cars from the
        // camera) and leans in to spray across.
        float headAt = hw - 2.5f;
        float arm = side - headAt;
        rig.AddChild(Mesh(new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.3f, Height = arm }, chrome, new Vector3(0, height, headAt + arm / 2f), new Vector3(Mathf.Pi / 2f, 0, 0)));
        rig.AddChild(Mesh(new SphereMesh { Radius = 0.45f, Height = 0.9f }, chrome, new Vector3(0, height, side)));
        rig.AddChild(Mesh(new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.25f, Height = 0.8f }, chrome, new Vector3(0, height - 0.4f, headAt)));
        var showerHead = new Node3D { Position = new Vector3(0, height - 0.9f, headAt), Rotation = new Vector3(0.6f, 0, 0) };
        rig.AddChild(showerHead);
        showerHead.AddChild(Mesh(new CylinderMesh { TopRadius = 2.2f, BottomRadius = 2.5f, Height = 0.45f, RadialSegments = 40 }, head, Vector3.Zero));
        for (int ring = 1; ring <= 2; ring++)
        {
            int count = ring * 7;
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.Tau / count;
                float r = ring * 0.85f;
                showerHead.AddChild(Mesh(new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 0.04f }, nozzle, new Vector3(MathF.Cos(a) * r, -0.24f, MathF.Sin(a) * r)));
            }
        }

        // The wet road: a shiny sheet that fades in while the water runs.
        var wetMaterial = new ShaderMaterial { Shader = new Shader { Code = WetRoadShader } };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(length, hw * 2f) },
            MaterialOverride = wetMaterial,
            Position = new Vector3(0, 0.08f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        var rain = new CpuParticles3D
        {
            Name = "Rain",
            Amount = 480,
            Lifetime = 0.55f,
            Emitting = false,
            Position = new Vector3(0, height - 1.2f, 0),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(length / 2f - 0.5f, 0.1f, hw - 0.5f),
            Direction = Vector3.Down,
            Spread = 4f,
            Gravity = new Vector3(0, -25f, 0),
            InitialVelocityMin = 6f,
            InitialVelocityMax = 9f,
            ParticleFlagAlignY = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new QuadMesh
            {
                Size = new Vector2(0.12f, 1.3f),
                Material = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    AlbedoColor = new Color(0.82f, 0.95f, 1f, 0.9f),
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.FixedY,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                },
            },
        };
        root.AddChild(rain);

        var drips = new CpuParticles3D
        {
            Name = "Drips",
            Amount = 14,
            Lifetime = 0.7f,
            Emitting = false,
            Position = new Vector3(0, height - 1.2f, 0),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 2.6f,
            Direction = Vector3.Down,
            Gravity = new Vector3(0, -25f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh { Radius = 0.12f, Height = 0.3f, Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.6f, 0.85f, 1f) } },
        };
        root.AddChild(drips);

        var hiss = new AudioStreamPlayer3D { Stream = Synth.ToWav(Synth.ShowerLoop(), loop: true), Bus = "Sfx", UnitSize = 14f, MaxDistance = 90f, VolumeDb = -60f, Position = new Vector3(0, 3f, 0) };
        root.AddChild(hiss);
        var drip = new AudioStreamPlayer3D { Stream = Synth.ToWav(Synth.Drip()), Bus = "Sfx", UnitSize = 12f, MaxDistance = 70f, VolumeDb = -6f, Position = new Vector3(0, 3f, 0) };
        root.AddChild(drip);

        _showerRigs.Add(new ShowerRig(rain, drips, wetMaterial, hiss, drip));
        return root;
    }

    private sealed class ShowerRig(CpuParticles3D rain, CpuParticles3D drips, ShaderMaterial wet, AudioStreamPlayer3D hiss, AudioStreamPlayer3D drip)
    {
        public CpuParticles3D Rain { get; } = rain;
        public CpuParticles3D Drips { get; } = drips;
        public ShaderMaterial Wet { get; } = wet;
        public AudioStreamPlayer3D Hiss { get; } = hiss;
        public AudioStreamPlayer3D Drip { get; } = drip;
        public float Wetness { get; set; }
        public float DripTimer { get; set; }
    }

    /// <summary>Turns the drain swirls and runs the showers from the world's schedule.</summary>
    private void UpdateBathroom(World? world, float hazardTime, float delta)
    {
        foreach (Node3D swirl in _drainSwirls) swirl.RotateY(-delta * 2.2f);
        if (_showerRigs.Count == 0) return;

        ShowerState state = world != null && hazardTime >= 0f ? world.Hazards.Shower(hazardTime) : default;
        if (ForceShower && world != null) state = new ShowerState(ShowerPhase.On, 0.5f);
        bool on = state.Phase == ShowerPhase.On;
        bool dripping = state.Phase == ShowerPhase.Dripping;
        foreach (ShowerRig rig in _showerRigs)
        {
            rig.Rain.Emitting = on && !Effects.Disabled;
            rig.Drips.Emitting = dripping && !Effects.Disabled;
            rig.Wetness = Mathf.MoveToward(rig.Wetness, on ? 1f : 0f, delta * (on ? 2f : 0.35f));
            rig.Wet.SetShaderParameter("wetness", rig.Wetness);

            float target = on && !Quiet ? -2f : -60f;
            rig.Hiss.VolumeDb = Mathf.MoveToward(rig.Hiss.VolumeDb, target, delta * 90f);
            if (rig.Hiss.VolumeDb > -55f && !rig.Hiss.Playing) rig.Hiss.Play();
            else if (rig.Hiss.VolumeDb <= -58f && rig.Hiss.Playing) rig.Hiss.Stop();

            rig.DripTimer -= delta;
            if (dripping && !Quiet && rig.DripTimer <= 0f)
            {
                rig.Drip.PitchScale = 0.85f + _rng.NextSingle() * 0.4f;
                rig.Drip.Play();
                rig.DripTimer = 0.18f + _rng.NextSingle() * 0.2f;
            }
        }
    }

    /// <summary>Water spiralling into a plughole: bands that wind inwards and turn, clearer at the rim.</summary>
    private const string DrainSwirlShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

        varying vec3 local_pos;

        void vertex() {
            local_pos = VERTEX;
        }

        void fragment() {
            vec2 p = local_pos.xz;
            float r = length(p);
            float rmax = 4.5;
            float a = atan(p.y, p.x);
            float spiral = sin(a * 3.0 + log(max(r, 0.05)) * 7.0 + TIME * 5.0);
            vec3 deep = vec3(0.25, 0.55, 0.85);
            vec3 light = vec3(0.75, 0.92, 1.0);
            vec3 c = mix(deep, light, smoothstep(-0.2, 0.6, spiral));
            float edge = smoothstep(1.0, 0.75, r / rmax);
            ALBEDO = c;
            ALPHA = edge * (0.55 + 0.25 * smoothstep(0.0, 1.0, spiral));
        }
        """;

    /// <summary>Wet road under the shower: a glossy blue sheen with rings where drops land, scaled by <c>wetness</c>.</summary>
    private const string WetRoadShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

        uniform float wetness = 0.0;
        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }

        void fragment() {
            vec2 cell = floor(world_pos.xz * 0.7);
            vec2 f = fract(world_pos.xz * 0.7) - 0.5;
            float t = fract(TIME * 1.3 + hash(cell));
            float ring = smoothstep(0.05, 0.0, abs(length(f) - t * 0.5)) * (1.0 - t);
            float edge = smoothstep(0.0, 0.12, UV.x) * smoothstep(1.0, 0.88, UV.x) * smoothstep(0.0, 0.08, UV.y) * smoothstep(1.0, 0.92, UV.y);
            ALBEDO = mix(vec3(0.45, 0.7, 0.95), vec3(0.9, 0.97, 1.0), ring);
            ALPHA = wetness * edge * (0.35 + ring * 0.5);
        }
        """;

    /// <summary>Bath water: light blue with slow ripples and a scattering of foam. Also used in the scenery bathtub.</summary>
    public const string BathWaterShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        void fragment() {
            vec2 p = world_pos.xz;
            vec3 deep = vec3(0.35, 0.7, 0.92);
            vec3 light = vec3(0.6, 0.87, 0.98);
            float ripple = sin(p.x * 0.8 + sin(p.y * 0.5 + TIME * 0.7) * 2.0 + TIME * 1.1) * sin(p.y * 0.9 - TIME * 0.8);
            vec3 c = mix(deep, light, smoothstep(0.35, 0.75, ripple));
            // Foam: soft white blobs drifting slowly.
            float foam = sin(p.x * 0.37 + TIME * 0.15) * sin(p.y * 0.41 - TIME * 0.1) + sin(p.x * 0.17 + p.y * 0.23) * 0.7;
            if (foam > 0.95) c = vec3(0.96, 0.98, 1.0);
            // Sparkles where the ripples catch the light, and the sky reflected at low angles.
            float glint = smoothstep(0.96, 0.99, sin(p.x * 2.3 + TIME * 1.9 + ripple) * sin(p.y * 2.1 - TIME * 1.4));
            ALBEDO = c;
            ROUGHNESS = 0.05;
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0)) + (vec3(glint) * 0.8 + vec3(0.8, 0.92, 1.0) * toon_fresnel(NORMAL, VIEW) * 0.5) * night_tint;
        }
        """;
}
