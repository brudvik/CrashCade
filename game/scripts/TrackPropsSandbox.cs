using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// Sandbox track features: the tunnel through a sand hill (a round tube inside, lamps on the ceiling), sand castles
/// that crumble and stand again, the water channel across the road, the toy digger and its heap, and the castle a
/// sand bucket leaves behind. Same <see cref="TrackFeatures"/> as the simulation; animated from the world.
/// </summary>
public partial class TrackProps
{
    private static readonly Color Sand = new(0.93f, 0.8f, 0.55f);
    private static readonly Color DarkSand = new(0.78f, 0.62f, 0.38f);
    private static readonly Color DiggerYellow = new(1f, 0.78f, 0.15f);

    /// <summary>How high the tunnel's tube is inside, and how far the hill reaches beyond it.</summary>
    public const float TunnelHeight = 5.4f;
    private const float HillExtra = 4.5f;

    private readonly List<CastleProp> _castleProps = [];
    private Node3D? _digger;
    private Node3D? _diggerArm;
    private Node3D? _heap;
    private DiggerSpot _diggerSpot;
    private AudioStreamPlayer3D? _diggerBeep;
    private float _beepTimer;

    // ---------------------------------------------------------------- tunnel

    /// <summary>
    /// A sand hill over the road: a round tube inside (dark sand, warm lamps along the ceiling), a rounded hill
    /// outside, wooden portals at both ends. Built as one mesh along the centreline, so it follows the bends.
    /// </summary>
    private Node3D TunnelMesh(Tunnel tunnel)
    {
        var root = new Node3D { Name = "Tunnel" };
        float hw = _track.HalfWidth + 0.6f;
        float outerHalf = hw + HillExtra;
        const float outerHeight = TunnelHeight + 3.2f;
        const int around = 16;
        var inner = new SurfaceTool();
        inner.Begin(Godot.Mesh.PrimitiveType.Triangles);
        var outer = new SurfaceTool();
        outer.Begin(Godot.Mesh.PrimitiveType.Triangles);

        float length = tunnel.End - tunnel.Start;
        int steps = Math.Max(2, (int)(length / 1.5f));
        Vector3 Ring(float distance, float a, float halfWidth, float height, out Vector3 normal)
        {
            (SVector2 p, SVector2 t) = _track.SampleAt(distance);
            var right = new SVector2(-t.Y, t.X);
            float c = MathF.Cos(a);
            float s = MathF.Sin(a);
            SVector2 flat = p + right * (c * halfWidth);
            normal = new Vector3(right.X * c, s, right.Y * c).Normalized();
            return new Vector3(flat.X, s * height, flat.Y);
        }

        for (int k = 0; k < steps; k++)
        {
            float d0 = tunnel.Start + length * k / steps;
            float d1 = tunnel.Start + length * (k + 1) / steps;
            for (int j = 0; j < around; j++)
            {
                float a0 = MathF.PI * j / around;
                float a1 = MathF.PI * (j + 1) / around;
                Vector3 p00 = Ring(d0, a0, hw, TunnelHeight, out Vector3 n00);
                Vector3 p01 = Ring(d0, a1, hw, TunnelHeight, out _);
                Vector3 p10 = Ring(d1, a0, hw, TunnelHeight, out _);
                Vector3 p11 = Ring(d1, a1, hw, TunnelHeight, out _);
                // Darker towards the top, a lamp-lit band every few metres.
                bool lit = k % 7 == 3 && j is > 5 and < 11;
                Color tone = lit ? new Color(1f, 0.9f, 0.6f) : DarkSand.Darkened(0.15f + 0.25f * MathF.Sin(a0));
                AddQuad(inner, p00, p10, p11, p01, -n00, tone);

                Vector3 q00 = Ring(d0, a0, outerHalf, outerHeight, out Vector3 m00);
                Vector3 q01 = Ring(d0, a1, outerHalf, outerHeight, out _);
                Vector3 q10 = Ring(d1, a0, outerHalf, outerHeight, out _);
                Vector3 q11 = Ring(d1, a1, outerHalf, outerHeight, out _);
                AddQuad(outer, q00, q10, q11, q01, m00, Sand.Darkened(0.04f * (j % 3)));
            }
        }

        // The ends of the hill: a face between the tube and the outside, and a wooden portal round the opening.
        var wood = Toon.Material(new Color(0.62f, 0.4f, 0.22f), 0.9f);
        foreach ((float distance, float facing) in new[] { (tunnel.Start, -1f), (tunnel.End, 1f) })
        {
            (_, SVector2 t) = _track.SampleAt(distance);
            var along = new Vector3(t.X, 0, t.Y) * facing;
            for (int j = 0; j < around; j++)
            {
                float a0 = MathF.PI * j / around;
                float a1 = MathF.PI * (j + 1) / around;
                AddQuad(outer, Ring(distance, a0, hw, TunnelHeight, out _), Ring(distance, a0, outerHalf, outerHeight, out _),
                    Ring(distance, a1, outerHalf, outerHeight, out _), Ring(distance, a1, hw, TunnelHeight, out _), along, Sand);

                // Planks round the opening.
                Vector3 mid = Ring(distance, (a0 + a1) / 2f, hw + 0.35f, TunnelHeight + 0.35f, out _);
                var plank = Mesh(new BoxMesh { Size = new Vector3(0.5f, 1.25f, 0.9f) }, wood, mid + along * 0.2f);
                plank.LookAtFromPosition(plank.Position, plank.Position + along, Vector3.Up);
                plank.RotateObjectLocal(Vector3.Forward, -((a0 + a1) / 2f - MathF.PI / 2f));
                root.AddChild(plank);
            }
        }

        root.AddChild(new MeshInstance3D { Name = "Tube", Mesh = inner.Commit(), MaterialOverride = Toon.Material(Colors.White, 1f, vertexColor: true) });
        root.AddChild(new MeshInstance3D { Name = "Hill", Mesh = outer.Commit(), MaterialOverride = Toon.Material(Colors.White, 1f, vertexColor: true) });

        // Lamps along the ceiling.
        var lamp = Toon.Glow(new Color(1f, 0.85f, 0.5f), 3f);
        for (float d = tunnel.Start + 6f; d < tunnel.End - 3f; d += 10f)
        {
            (Vector3 at, _) = Frame(d, 0f, TunnelHeight - 0.45f);
            root.AddChild(Mesh(new SphereMesh { Radius = 0.35f, Height = 0.7f }, lamp, at));
        }

        // A few stones and a spade stuck in the hill.
        var stone = Toon.Material(new Color(0.65f, 0.62f, 0.58f), 0.9f);
        for (int i = 0; i < 6; i++)
        {
            float d = tunnel.Start + 5f + _rng.NextSingle() * (length - 10f);
            float side = _rng.NextSingle() < 0.5f ? -1f : 1f;
            (Vector3 at, _) = Frame(d, side * (hw + HillExtra * 0.55f), outerHeight * 0.75f);
            root.AddChild(Mesh(new SphereMesh { Radius = 0.6f + _rng.NextSingle() * 0.4f, Height = 0.9f }, stone, at));
        }

        return root;
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color)
    {
        bool flip = (b - a).Cross(c - a).Dot(normal) > 0f;
        st.SetColor(color);
        st.SetNormal(normal);
        if (flip)
        {
            st.AddVertex(a); st.AddVertex(c); st.AddVertex(b);
            st.AddVertex(a); st.AddVertex(d); st.AddVertex(c);
        }
        else
        {
            st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
            st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
        }
    }

    // ---------------------------------------------------------------- sand castles

    private sealed class CastleProp(int index, Node3D standing, Node3D rubble, CpuParticles3D dust)
    {
        public int Index { get; } = index;
        public Node3D Standing { get; } = standing;
        public Node3D Rubble { get; } = rubble;
        public CpuParticles3D Dust { get; } = dust;
        public bool WasStanding { get; set; } = true;
        public float Rise { get; set; } = 1f;
    }

    /// <summary>A sand castle: a round keep, little towers with pointed roofs, a flag, and the rubble it becomes.</summary>
    private Node3D SandCastleNode(float scale, Color flag)
    {
        var root = new Node3D { Scale = Vector3.One * scale };
        var sand = Toon.Material(Sand, 1f);
        var dark = Toon.Material(DarkSand, 1f);
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.25f, BottomRadius = 1.45f, Height = 1.3f }, sand, new Vector3(0, 0.65f, 0)));
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.Tau / 4f + 0.4f;
            var at = new Vector3(MathF.Cos(a) * 1.05f, 0, MathF.Sin(a) * 1.05f);
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.38f, BottomRadius = 0.45f, Height = 1.9f }, sand, at + new Vector3(0, 0.95f, 0)));
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.48f, Height = 0.6f }, dark, at + new Vector3(0, 2.2f, 0)));
        }

        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.7f, Height = 1.2f }, sand, new Vector3(0, 1.9f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.04f, Height = 1.2f }, Toon.Material(new Color(0.5f, 0.35f, 0.2f)), new Vector3(0, 3.05f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.6f, 0.36f, 0.04f) }, Toon.Paint(flag), new Vector3(0.32f, 3.45f, 0)));
        // A dark doorway.
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.12f, 0.7f, 0.5f) }, Toon.Material(new Color(0.3f, 0.22f, 0.15f)), new Vector3(1.38f, 0.35f, 0)));
        return root;
    }

    private Node3D Rubble(float scale)
    {
        var root = new Node3D { Scale = Vector3.One * scale };
        var sand = Toon.Material(Sand, 1f);
        for (int i = 0; i < 5; i++)
        {
            float a = i * 1.3f;
            float r = 0.4f + (i % 3) * 0.2f;
            var lump = Mesh(new SphereMesh { Radius = r, Height = r, IsHemisphere = true }, sand, new Vector3(MathF.Cos(a) * 0.8f, 0, MathF.Sin(a) * 0.8f));
            lump.Scale = new Vector3(1.4f, 0.8f, 1.2f);
            root.AddChild(lump);
        }

        return root;
    }

    private static CpuParticles3D SandDust() => new()
    {
        Emitting = false,
        OneShot = true,
        Amount = 28,
        Lifetime = 0.9f,
        Explosiveness = 1f,
        Direction = Vector3.Up,
        Spread = 70f,
        InitialVelocityMin = 3f,
        InitialVelocityMax = 7f,
        Gravity = new Vector3(0, -9f, 0),
        ScaleAmountMin = 0.25f,
        ScaleAmountMax = 0.55f,
        Mesh = new SphereMesh { Radius = 0.3f, Height = 0.6f, Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Sand.Lightened(0.1f) } },
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private Node3D CastleOnTrack(int index, SandCastle castle)
    {
        SVector2 at = TrackFeatures.CastlePosition(_track, castle);
        var root = new Node3D { Name = "Castle", Position = at.ToGodot(_track.Features.RoadHeightAt(_track, castle.Distance) + 0.04f) };
        Node3D standing = SandCastleNode(1f, BlockColors[index % BlockColors.Length]);
        Node3D rubble = Rubble(1.1f);
        rubble.Visible = false;
        CpuParticles3D dust = SandDust();
        dust.Position = new Vector3(0, 1f, 0);
        root.AddChild(standing);
        root.AddChild(rubble);
        root.AddChild(dust);
        _castleProps.Add(new CastleProp(index, standing, rubble, dust));
        return root;
    }

    /// <summary>The castle a sand bucket tips out behind a car.</summary>
    private Node3D BucketCastle(MarblePatch patch)
    {
        var root = new Node3D { Name = "BucketCastle", Position = patch.Position.ToGodot(0.04f) };
        // Bucket-shaped: a tapered tower with a ridged top, the way a sand bucket leaves it.
        var sand = Toon.Material(Sand.Darkened(0.05f), 1f);
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.95f, BottomRadius = 1.35f, Height = 1.6f }, sand, new Vector3(0, 0.8f, 0)));
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6f;
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.35f, 0.35f, 0.35f) }, sand, new Vector3(MathF.Cos(a) * 0.8f, 1.75f, MathF.Sin(a) * 0.8f)));
        }

        return root;
    }

    // ---------------------------------------------------------------- water channel

    /// <summary>Water across the road in a sandy trench (the road has a gap there), running on into the sand both sides.</summary>
    private Node3D Channel(WaterChannel channel)
    {
        var root = new Node3D { Name = "Channel" };
        float hw = _track.HalfWidth;
        float reach = hw + 7f;
        // Just above the sand floor, below the road (which has a gap over the channel).
        (Vector3 at, float yaw) = Frame(channel.Distance, 0f, 0.015f);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(channel.Width, reach * 2f) },
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = ChannelWaterShader } },
            Position = at,
            Rotation = new Vector3(0, yaw, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        // Sandy banks along both edges of the trench, a little higher than the road.
        var bank = Toon.Material(DarkSand, 1f);
        foreach (float edge in new[] { -1f, 1f })
        {
            (Vector3 bankAt, _) = Frame(channel.Distance + edge * (channel.Width / 2f + 0.35f), 0f, -0.15f);
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.7f, 0.4f, reach * 2f) }, bank, bankAt, new Vector3(0, yaw, 0)));
        }

        return root;
    }

    /// <summary>A ramp of packed sand with a wooden plank on top (the children's jump).</summary>
    private Node3D SandRamp(Ramp ramp)
    {
        const float rise = 0.75f;
        float depth = ramp.Depth + 0.4f;
        (Vector3 position, float yaw) = Frame(ramp.Distance - depth / 2f, ramp.CenterLateral, rise / 2f);
        var root = new Node3D { Name = "Ramp", Position = position, Rotation = new Vector3(0, yaw, 0) };
        root.AddChild(Mesh(new PrismMesh { Size = new Vector3(depth + 1.2f, rise, ramp.Width + 0.6f), LeftToRight = 1f }, Toon.Material(DarkSand, 1f), new Vector3(-0.6f, 0, 0)));
        float slope = MathF.Atan2(rise, depth);
        var top = new Node3D { Position = new Vector3(0, 0.05f, 0), Rotation = new Vector3(0, 0, slope) };
        root.AddChild(top);
        top.AddChild(Mesh(new BoxMesh { Size = new Vector3(MathF.Sqrt(depth * depth + rise * rise) + 0.1f, 0.12f, ramp.Width) }, Toon.Material(new Color(0.72f, 0.5f, 0.3f), 0.9f), Vector3.Zero));
        return root;
    }

    // ---------------------------------------------------------------- digger

    /// <summary>A toy digger: yellow body on dark tracks, a cab with a window, and an arm with a bucket.</summary>
    private Node3D DiggerNode()
    {
        var root = new Node3D { Name = "Digger", Visible = false };
        var yellow = Toon.Paint(DiggerYellow);
        var dark = Toon.Material(new Color(0.15f, 0.14f, 0.18f), 0.9f);
        var glass = Toon.Paint(new Color(0.45f, 0.7f, 0.9f));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(4.2f, 1f, 1f) }, dark, new Vector3(0, 0.5f, 1.4f)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(4.2f, 1f, 1f) }, dark, new Vector3(0, 0.5f, -1.4f)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(3.6f, 1.3f, 2.8f) }, yellow, new Vector3(-0.2f, 1.65f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.6f, 1.6f, 1.8f) }, yellow, new Vector3(-0.7f, 3.1f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.05f, 0.9f, 1.4f) }, glass, new Vector3(0.12f, 3.2f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.9f }, dark, new Vector3(-1.6f, 2.8f, 0.7f)));

        // The arm pivots at the front of the body and swings out over the road.
        _diggerArm = new Node3D { Position = new Vector3(1.4f, 2f, 0) };
        root.AddChild(_diggerArm);
        _diggerArm.AddChild(Mesh(new BoxMesh { Size = new Vector3(4.2f, 0.5f, 0.6f) }, yellow, new Vector3(2.1f, 0, 0)));
        var forearm = new Node3D { Position = new Vector3(4.2f, 0, 0), Rotation = new Vector3(0, 0, -1.1f) };
        _diggerArm.AddChild(forearm);
        forearm.AddChild(Mesh(new BoxMesh { Size = new Vector3(3f, 0.45f, 0.5f) }, yellow, new Vector3(1.5f, 0, 0)));
        forearm.AddChild(Mesh(new BoxMesh { Size = new Vector3(1f, 1f, 1.6f) }, dark, new Vector3(3.1f, -0.3f, 0)));

        _diggerBeep = new AudioStreamPlayer3D { Stream = Synth.ToWav(Synth.Beep(880f, 0.12f)), Bus = "Sfx", UnitSize = 10f, MaxDistance = 70f, VolumeDb = -10f };
        root.AddChild(_diggerBeep);
        return root;
    }

    /// <summary>The heap of sand over one half of the road at the digger's spot (scaled by <see cref="UpdateDigger"/>).</summary>
    private Node3D HeapNode(DiggerSpot spot)
    {
        var root = new Node3D { Name = "Heap", Visible = false };
        var sand = Toon.Material(Sand, 1f);
        for (int i = 0; i < 5; i++)
        {
            float d = spot.Distance + 1.5f + i * (spot.Length - 3f) / 4f;
            var lump = Mesh(new SphereMesh { Radius = 2.6f, Height = 2.6f, IsHemisphere = true }, sand, Vector3.Zero);
            lump.Scale = new Vector3(1.4f, 0.7f, 1.6f);
            lump.SetMeta("distance", d);
            root.AddChild(lump);
        }

        return root;
    }

    // ---------------------------------------------------------------- animation

    private void UpdateSandbox(World? world, float hazardTime, float delta)
    {
        foreach (CastleProp castle in _castleProps)
        {
            bool standing = world?.CastleStanding(castle.Index) ?? true;
            if (castle.WasStanding && !standing)
            {
                castle.Dust.Restart();
                castle.Dust.Emitting = !Effects.Disabled;
                castle.Rise = 0f;
            }

            castle.WasStanding = standing;
            castle.Standing.Visible = standing;
            castle.Rubble.Visible = !standing;
            if (standing && castle.Rise < 1f)
            {
                // Built up again: grows out of the sand.
                castle.Rise = MathF.Min(1f, castle.Rise + delta * 1.5f);
                castle.Standing.Scale = new Vector3(1f, castle.Rise, 1f);
            }
        }

        UpdateDigger(world, hazardTime, delta);
    }

    /// <summary>Test flag <c>--digger-on</c>: the digger comes again and again with no breaks (looks only; the sim keeps its own schedule).</summary>
    public static bool ForceDigger;

    private static DiggerState LoopingDigger(float time)
    {
        float into = time % (Hazards.DiggerArriveTime + Hazards.DiggerDumpTime + Hazards.DiggerHeapTime + Hazards.DiggerLeaveTime);
        if (into < Hazards.DiggerArriveTime) return new DiggerState(DiggerPhase.Arriving, into / Hazards.DiggerArriveTime, 1);
        into -= Hazards.DiggerArriveTime;
        if (into < Hazards.DiggerDumpTime) return new DiggerState(DiggerPhase.Dumping, into / Hazards.DiggerDumpTime, 1);
        into -= Hazards.DiggerDumpTime;
        if (into < Hazards.DiggerHeapTime) return new DiggerState(DiggerPhase.Heap, into / Hazards.DiggerHeapTime, 1);
        return new DiggerState(DiggerPhase.Leaving, (into - Hazards.DiggerHeapTime) / Hazards.DiggerLeaveTime, 1);
    }

    private void UpdateDigger(World? world, float hazardTime, float delta)
    {
        if (_digger == null || _heap == null || _diggerArm == null) return;
        DiggerState state = world != null && hazardTime >= 0f ? world.Hazards.Digger(hazardTime) : default;
        if (ForceDigger && world != null && hazardTime >= 0f) state = LoopingDigger(hazardTime);
        float hw = _track.HalfWidth;
        float side = state.Side;
        float mid = _diggerSpot.Distance + _diggerSpot.Length / 2f;

        // Where it stands: beside the road next to the heap, or driving in/out from further away.
        float away = state.Phase switch
        {
            DiggerPhase.Arriving => 1f - state.Progress,
            DiggerPhase.Leaving => state.Progress,
            DiggerPhase.Away => 1f,
            _ => 0f,
        };
        _digger.Visible = state.Phase != DiggerPhase.Away;
        (Vector3 at, float yaw) = Frame(mid, side * (hw + 4.5f + away * 14f));
        _digger.Position = at;
        // Facing the road (its arm points along +X).
        _digger.Rotation = new Vector3(0, yaw + (side > 0 ? Mathf.Pi / 2f : -Mathf.Pi / 2f), 0);

        float arm = state.Phase switch
        {
            DiggerPhase.Dumping => -0.2f - 0.5f * MathF.Sin(state.Progress * MathF.PI),
            DiggerPhase.Leaving => -0.3f * MathF.Sin(state.Progress * MathF.PI * 3f),
            _ => 0.25f,
        };
        _diggerArm.Rotation = new Vector3(0, 0, arm);

        float heap = state.Phase switch
        {
            DiggerPhase.Dumping => state.Progress,
            DiggerPhase.Heap => 1f,
            DiggerPhase.Leaving => 1f - state.Progress,
            _ => 0f,
        };
        _heap.Visible = heap > 0.01f;
        foreach (Node child in _heap.GetChildren())
        {
            if (child is not MeshInstance3D lump) continue;
            (Vector3 lumpAt, float lumpYaw) = Frame((float)lump.GetMeta("distance"), side * hw * 0.5f);
            lump.Position = lumpAt;
            lump.Rotation = new Vector3(0, lumpYaw, 0);
            lump.Scale = new Vector3(1.4f, 0.7f * heap, 1.6f) * MathF.Max(0.3f, heap);
        }

        // Reversing beeps while it comes and goes.
        _beepTimer -= delta;
        if (!Quiet && _diggerBeep != null && state.Phase is DiggerPhase.Arriving or DiggerPhase.Leaving && _beepTimer <= 0f)
        {
            _diggerBeep.Play();
            _beepTimer = 0.45f;
        }
    }

    private void BuildSandbox(TrackFeatures features)
    {
        foreach (Tunnel tunnel in features.Tunnels) AddChild(TunnelMesh(tunnel));
        for (int i = 0; i < features.Castles.Count; i++) AddChild(CastleOnTrack(i, features.Castles[i]));
        foreach (WaterChannel channel in features.Channels) AddChild(Channel(channel));
        if (features.Diggers.Count > 0)
        {
            _diggerSpot = features.Diggers[0];
            _digger = DiggerNode();
            AddChild(_digger);
            _heap = HeapNode(_diggerSpot);
            AddChild(_heap);
        }
    }

    /// <summary>Muddy, moving water in the sand channel.</summary>
    private const string ChannelWaterShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        void fragment() {
            vec2 p = world_pos.xz;
            float ripple = sin(p.x * 1.6 + TIME * 2.2) * sin(p.y * 1.3 - TIME * 1.7);
            vec3 c = mix(vec3(0.3, 0.58, 0.78), vec3(0.55, 0.8, 0.92), smoothstep(0.2, 0.8, ripple));
            ALBEDO = c;
            ROUGHNESS = 0.2;
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0));
        }
        """;
}
