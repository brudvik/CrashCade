using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// "Lekerommet": the race takes place on a road mat on a giant playroom floor. Wooden planks, a rug,
/// oversized toys (alphabet blocks, crayons, pencils, balls, stacking rings, spinning tops, toy trees),
/// toy spectators that cheer when cars pass, bunting, a start gantry with lights and a winners' podium.
/// Everything is generated from primitives, so it is all original and cheap to change.
/// </summary>
public partial class Playroom : Node3D
{
    private static readonly Color[] ToyColors =
    [
        new(0.95f, 0.3f, 0.25f),
        new(1f, 0.78f, 0.18f),
        new(0.25f, 0.55f, 0.95f),
        new(0.35f, 0.8f, 0.35f),
        new(0.7f, 0.42f, 0.92f),
        new(1f, 0.55f, 0.2f),
        new(0.2f, 0.8f, 0.8f),
        new(1f, 0.45f, 0.65f),
    ];

    private static readonly Color[] SkinTones =
    [
        new(1f, 0.85f, 0.7f),
        new(0.92f, 0.72f, 0.55f),
        new(0.72f, 0.5f, 0.35f),
        new(0.5f, 0.34f, 0.22f),
    ];

    private static readonly Vector3 PlayroomPodium = new(0, 0, -28);

    /// <summary>
    /// Where the podium (and the menu showcase) stands: open floor in the infield of the track built last.
    /// Static because there is only ever one scene, and the cars and camera need it from anywhere.
    /// </summary>
    public static Vector3 PodiumCenter { get; private set; } = PlayroomPodium;

    private readonly List<Node3D> _spinningTops = [];
    private readonly List<Spectator> _spectators = [];
    private readonly MeshInstance3D[] _lights = new MeshInstance3D[3];
    private Material _lightOff = null!;
    private Material _lightRed = null!;
    private Material _lightGreen = null!;
    private Random _rng = new(7);
    private TrackTheme _theme;

    /// <summary>The shape of the track being built: size, corners, open floor.</summary>
    private TrackAnalysis _analysis = null!;

    /// <summary>Boost pads, blocks, ramp, gift boxes, train crossing, ball and marbles.</summary>
    public TrackProps Props { get; private set; } = null!;

    public void Build(Track track)
    {
        _lightOff = Toon.Material(new Color(0.15f, 0.12f, 0.18f), 0.4f);
        _lightRed = Toon.Glow(new Color(1f, 0.15f, 0.1f), 4f);
        _lightGreen = Toon.Glow(new Color(0.2f, 1f, 0.3f), 4f);

        _theme = track.Theme;
        _analysis = TrackAnalysis.Of(track);

        // Same toys in the same places every time a track is shown, different ones for different tracks.
        _rng = new Random(track.Code.IsClassic ? 7 : (int)track.Code.Seed);
        PodiumCenter = PodiumFor(track);
        switch (_theme)
        {
            case TrackTheme.Kitchen:
                AddChild(KitchenFloor());
                break;
            case TrackTheme.Bathroom:
                AddChild(BathroomFloor());
                AddChild(BathMat());
                break;
            case TrackTheme.Sandbox:
                AddChild(SandFloor());
                AddChild(SandboxFrame());
                break;
            default:
                AddChild(Floor());
                AddChild(Rug());
                break;
        }

        AddChild(TrackBuilder.Build(track));
        Props = new TrackProps { Name = "Props" };
        AddChild(Props);
        Props.Build(track);
        AddChild(StartGantry(track));
        AddChild(Bunting(track));
        AddChild(Podium());
        AddSpectators(track);
        switch (_theme)
        {
            case TrackTheme.Kitchen: ScatterKitchen(track); break;
            case TrackTheme.Bathroom: ScatterBathroom(track); break;
            case TrackTheme.Sandbox: ScatterSandbox(track); break;
            default: ScatterToys(track); break;
        }

        BuildSurroundings();
        BuildNight(track);
    }

    public override void _Process(double delta) => Animate((float)delta);

    private void Animate(float dt)
    {
        foreach (Node3D top in _spinningTops) top.RotateY(dt * 6f);
        foreach (Spectator s in _spectators) s.Update(dt);
    }

    /// <summary>Spectators near a passing car jump and cheer.</summary>
    public void CheerNear(Vector3 carPosition, float speed)
    {
        if (speed < 8f) return;
        foreach (Spectator s in _spectators)
        {
            if (s.Node.Position.DistanceSquaredTo(carPosition) < 18f * 18f) s.Cheer(_rng);
        }
    }

    /// <summary>Countdown lights: 0–3 red lamps lit, or all green.</summary>
    public void SetStartLights(int red, bool green)
    {
        for (int i = 0; i < _lights.Length; i++)
        {
            _lights[i].MaterialOverride = green ? _lightGreen : i < red ? _lightRed : _lightOff;
        }
    }

    /// <summary>Top of the podium step for 1st, 2nd or 3rd place.</summary>
    public static Vector3 PodiumSpot(int place) => place switch
    {
        1 => PodiumCenter + new Vector3(0, 3f, 0),
        2 => PodiumCenter + new Vector3(-6.5f, 2f, 0),
        _ => PodiumCenter + new Vector3(6.5f, 1.3f, 0),
    };

    private static MeshInstance3D Floor() => new()
    {
        Name = "Floor",
        Mesh = new PlaneMesh { Size = new Vector2(2400, 2400) },
        MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = FloorShader } },
        Position = new Vector3(0, -0.03f, 20),
    };

    /// <summary>
    /// The hand-made tracks keep their hand-picked podium spot; a generated track gets the open spot in its
    /// infield furthest from the road.
    /// </summary>
    private Vector3 PodiumFor(Track track)
    {
        if (track.Code.IsClassic) return track.Theme == TrackTheme.Kitchen ? KitchenPodium : PlayroomPodium;
        (SVector2 spot, _) = _analysis.OpenInfieldSpot();
        return spot.ToGodot();
    }

    /// <summary>A rug under most of the track: the hand-made playroom keeps its own, a generated track gets one sized to it.</summary>
    private Node3D Rug()
    {
        Vector2 size = new(176, 150);
        var at = new Vector3(-10, 0, 25);
        if (!(_analysis.Track.Code.IsClassic))
        {
            size = new Vector2(_analysis.Size.X * 0.84f, _analysis.Size.Y * 0.84f);
            at = _analysis.Center.ToGodot();
        }

        var rug = new Node3D { Name = "Rug" };
        rug.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = size },
            MaterialOverride = Toon.Material(new Color(1f, 0.82f, 0.35f), 1f),
            Position = at + new Vector3(0, -0.02f, 0),
        });
        rug.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = size - new Vector2(10, 10) },
            MaterialOverride = Toon.Material(new Color(0.42f, 0.62f, 0.88f), 1f),
            Position = at + new Vector3(0, -0.01f, 0),
        });
        return rug;
    }

    private Node3D StartGantry(Track track)
    {
        var gantry = new Node3D { Name = "StartGantry" };
        (SVector2 origin, SVector2 tangent) = track.SampleAt(0f);
        var normal = new SVector2(-tangent.Y, tangent.X);
        float reach = track.HalfWidth + TrackBuilder.RailThickness + 1.2f;
        const float height = 5.5f;

        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 foot = (origin + normal * (reach * side)).ToGodot();
            gantry.AddChild(Mesh(new CylinderMesh { TopRadius = 0.45f, BottomRadius = 0.55f, Height = height }, Toon.Material(new Color(0.95f, 0.3f, 0.25f)), foot + new Vector3(0, height / 2f, 0)));
            gantry.AddChild(Mesh(new SphereMesh { Radius = 0.7f, Height = 1.4f }, Toon.Material(new Color(1f, 0.8f, 0.2f)), foot + new Vector3(0, height + 0.3f, 0)));
        }

        Vector3 centre = origin.ToGodot(height - 0.3f);
        float yaw = Mathf.Atan2(normal.Y, normal.X);
        var beam = new Node3D { Position = centre, Rotation = new Vector3(0, -yaw, 0) };
        gantry.AddChild(beam);

        beam.AddChild(Mesh(new BoxMesh { Size = new Vector3(reach * 2f, 0.8f, 0.8f) }, Toon.Material(new Color(0.25f, 0.55f, 0.95f)), Vector3.Zero));

        // Chequered banner hanging under the beam.
        int squares = (int)(reach * 2f / 1.2f);
        for (int i = 0; i < squares; i++)
        {
            for (int row = 0; row < 2; row++)
            {
                Color c = (i + row) % 2 == 0 ? Colors.White : UiTheme.Ink;
                beam.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.2f, 0.6f, 0.1f) }, Toon.Material(c), new Vector3(-reach + 0.6f + i * 1.2f, -0.7f - row * 0.6f, 0.35f)));
            }
        }

        // Three countdown lamps in a housing on top.
        beam.AddChild(Mesh(new BoxMesh { Size = new Vector3(4.6f, 1.6f, 1.2f) }, Toon.Material(UiTheme.Ink), new Vector3(0, 1.1f, 0)));
        for (int i = 0; i < 3; i++)
        {
            _lights[i] = Mesh(new SphereMesh { Radius = 0.55f, Height = 1.1f }, _lightOff, new Vector3(-1.4f + i * 1.4f, 1.1f, 0.35f));
            beam.AddChild(_lights[i]);
        }

        return gantry;
    }

    /// <summary>Strings of triangle flags along the start straight.</summary>
    private static Node3D Bunting(Track track)
    {
        var root = new Node3D { Name = "Bunting" };
        var pole = Toon.Material(new Color(0.95f, 0.95f, 0.9f));
        float offset = track.HalfWidth + TrackBuilder.RailThickness + 2.2f;

        foreach (float side in new[] { -1f, 1f })
        {
            Vector3? previousTop = null;
            for (float d = -50f; d <= 50f; d += 12.5f)
            {
                (SVector2 p, SVector2 t) = track.SampleAt(d);
                var n = new SVector2(-t.Y, t.X);
                Vector3 foot = (p + n * (offset * side)).ToGodot();
                Vector3 top = foot + new Vector3(0, 4f, 0);
                root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.15f, BottomRadius = 0.15f, Height = 4f }, pole, foot + new Vector3(0, 2f, 0)));

                if (previousTop is { } a)
                {
                    root.AddChild(FlagString(a, top));
                }

                previousTop = top;
            }
        }

        return root;
    }

    private static MeshInstance3D FlagString(Vector3 a, Vector3 b)
    {
        var st = new SurfaceTool();
        st.Begin(Godot.Mesh.PrimitiveType.Triangles);
        const int flags = 7;
        for (int i = 0; i < flags; i++)
        {
            float t0 = (i + 0.1f) / flags;
            float t1 = (i + 0.9f) / flags;
            Vector3 p0 = Sag(a, b, t0);
            Vector3 p1 = Sag(a, b, t1);
            Vector3 tip = Sag(a, b, (t0 + t1) / 2f) + new Vector3(0, -1.1f, 0);
            Color c = ToyColors[i % ToyColors.Length];
            Vector3 normal = (p1 - p0).Cross(tip - p0).Normalized();
            foreach (Vector3 v in new[] { p0, p1, tip })
            {
                st.SetColor(c);
                st.SetNormal(normal);
                st.AddVertex(v);
            }
        }

        var material = Toon.Unshaded(Colors.White);
        material.VertexColorUseAsAlbedo = true;
        material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        return new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = material };
    }

    private static Vector3 Sag(Vector3 a, Vector3 b, float t) => a.Lerp(b, t) + new Vector3(0, -Mathf.Sin(t * Mathf.Pi) * 0.8f, 0);

    private static Node3D Podium()
    {
        var root = new Node3D { Name = "Podium", Position = PodiumCenter };
        (float x, float h, Color color, string label)[] steps =
        [
            (0f, 3f, UiTheme.Gold, "1"),
            (-6.5f, 2f, UiTheme.Silver, "2"),
            (6.5f, 1.3f, UiTheme.Bronze, "3"),
        ];

        foreach ((float x, float h, Color color, string label) in steps)
        {
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(6.4f, h, 5f) }, Toon.Material(color, 0.4f), new Vector3(x, h / 2f, 0)));
            root.AddChild(new Label3D
            {
                Text = label,
                Font = UiTheme.Comic,
                FontSize = 160,
                OutlineSize = 30,
                PixelSize = 0.012f,
                Modulate = Colors.White,
                OutlineModulate = UiTheme.Ink,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(x, h * 0.5f, 2.55f),
            });
        }

        return root;
    }

    private void AddSpectators(Track track)
    {
        var root = new Node3D { Name = "Spectators" };
        AddChild(root);

        // Two rows of peg figures along the outside of the start straight, and a group at the hairpin.
        float outside = -(track.HalfWidth + TrackBuilder.RailThickness + 3.2f);
        for (float d = -45f; d <= 45f; d += 2.4f)
        {
            for (int row = 0; row < 2; row++)
            {
                if (NearRails(track, d + row * 1.2f)) continue;
                (SVector2 p, SVector2 t) = track.SampleAt(d + row * 1.2f);
                var n = new SVector2(-t.Y, t.X);
                AddSpectator(root, (p + n * (outside - row * 1.8f)).ToGodot());
            }
        }

        // A second group on the outside of a slow corner: hand-picked on the classics, the tightest corner otherwise.
        float side = 1f;
        (float from, float to) = (track.Code.IsClassic, track.Theme) switch
        {
            (true, TrackTheme.Kitchen) => (452f, 488f),
            (true, _) => (175f, 215f),
            _ => (0f, -1f),
        };
        if (!track.Code.IsClassic && _analysis.Corners.Count > 0)
        {
            TrackCorner tightest = _analysis.Corners.MinBy(c => c.MinRadius);
            (from, to) = (tightest.Apex - 18f, tightest.Apex + 18f);
            // The outside of a right-hander is on the left (negative lateral).
            side = tightest.Direction > 0 ? 1f : -1f;
        }

        for (float d = from; d <= to; d += 2.6f)
        {
            if (NearRails(track, d) || track.Features.BridgeAt(track, d) != null) continue;
            if (track.Features.RoadHeightAt(track, d) > 0.2f || track.Features.TunnelAt(track, d + 6f) != null || track.Features.TunnelAt(track, d - 6f) != null) continue;
            (SVector2 p, SVector2 t) = track.SampleAt(d);
            var n = new SVector2(-t.Y, t.X);
            AddSpectator(root, (p + n * (outside * side)).ToGodot());
        }
    }

    private void AddSpectator(Node3D parent, Vector3 position)
    {
        // The shadow stays on the floor while they jump.
        MeshInstance3D blob = Toon.Blob(new Vector2(1.7f, 1.7f), 0.4f);
        blob.Position = position with { Y = 0.07f };
        parent.AddChild(blob);
        if (_theme == TrackTheme.Bathroom)
        {
            Node3D duck = DuckSpectator();
            duck.Position = position;
            parent.AddChild(duck);
            _spectators.Add(new Spectator(duck, _rng.NextSingle() * 10f));
            return;
        }

        var figure = new Node3D { Position = position };
        Color shirt = ToyColors[_rng.Next(ToyColors.Length)];
        figure.AddChild(Mesh(new CylinderMesh { TopRadius = 0.38f, BottomRadius = 0.5f, Height = 1.3f }, Toon.Material(shirt), new Vector3(0, 0.65f, 0)));
        figure.AddChild(Mesh(new SphereMesh { Radius = 0.42f, Height = 0.84f }, Toon.Material(SkinTones[_rng.Next(SkinTones.Length)]), new Vector3(0, 1.7f, 0)));
        if (_rng.NextSingle() < 0.4f)
        {
            figure.AddChild(Mesh(new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.45f, Height = 0.6f }, Toon.Material(ToyColors[_rng.Next(ToyColors.Length)]), new Vector3(0, 2.25f, 0)));
        }

        parent.AddChild(figure);
        _spectators.Add(new Spectator(figure, _rng.NextSingle() * 10f));
    }

    private void ScatterToys(Track track)
    {
        var root = new Node3D { Name = "Toys" };
        AddChild(root);

        // A few big landmarks first, then lots of smaller toys.
        PlaceToy(root, track, () => Pencil(30f), 16f, 8, near: false);
        PlaceToy(root, track, () => Pencil(22f), 12f, 8, near: false);
        PlaceToy(root, track, BookStack, 12f, 4, near: false);
        PlaceToy(root, track, BookStack, 12f, 4, near: false);

        for (int i = 0; i < 130; i++)
        {
            int kind = _rng.Next(10);
            (Func<Node3D> make, float radius) = kind switch
            {
                0 or 1 or 2 => ((Func<Node3D>)(() => AlphabetBlock(2.5f + _rng.NextSingle() * 2.5f)), 4f),
                3 => (BlockStack, 4f),
                4 or 5 => (() => Crayon(6f + _rng.NextSingle() * 4f), 6f),
                6 => (() => Ball(1.5f + _rng.NextSingle() * 2f), 4f),
                7 => (RingStack, 3f),
                8 => (SpinningTop, 3f),
                _ => (ToyTree, 3f),
            };
            PlaceToy(root, track, make, radius, 6, near: true);
        }
    }

    private void PlaceToy(Node3D parent, Track track, Func<Node3D> make, float radius, int attempts, bool near)
    {
        // Toys spread over the track's area and a margin around it (the hand-made tracks are ~210 × 180 m).
        SVector2 centre = _analysis.Center;
        SVector2 half = _analysis.Size / 2f + new SVector2(near ? 45f : 125f);
        for (int i = 0; i < attempts; i++)
        {
            var pos = centre + new SVector2((_rng.NextSingle() * 2f - 1f) * half.X, (_rng.NextSingle() * 2f - 1f) * half.Y);
            if (!IsFree(track, pos, radius)) continue;

            Node3D toy = make();
            Aabb footprint = Toon.Bounds(toy);
            if (footprint.Size.X > 0.5f && footprint.Size.Z > 0.5f)
            {
                // A soft dark patch under it, a little wider than the toy, on the floor.
                MeshInstance3D blob = Toon.Blob(new Vector2(footprint.Size.X, footprint.Size.Z) * 1.3f + new Vector2(1.5f, 1.5f), 0.4f);
                blob.Position = new Vector3(footprint.GetCenter().X, 0.07f - toy.Position.Y, footprint.GetCenter().Z);
                toy.AddChild(blob);
            }

            toy.Position = pos.ToGodot(toy.Position.Y);
            toy.RotateY(_rng.NextSingle() * Mathf.Tau);
            parent.AddChild(toy);
            return;
        }
    }

    /// <summary>Close to the train crossing's rails (which run far out on both sides of the road).</summary>
    private static bool NearRails(Track track, float distance) =>
        track.Features.Crossing is { } crossing && MathF.Abs(TrackFeatures.Delta(track, crossing.Distance, distance)) < 6f;

    private static bool IsFree(Track track, SVector2 pos, float radius)
    {
        TrackQuery q = track.Query(pos);
        float clear = track.Features.BridgeAt(track, q.Distance) != null ? TrackProps.DishMargin + 2f : TrackBuilder.RailThickness + 2.5f;
        if (MathF.Abs(q.Lateral) < track.HalfWidth + radius + clear) return false;
        if (track.Features.Crossing is { } crossing)
        {
            (SVector2 c, SVector2 t) = track.SampleAt(crossing.Distance);
            if (MathF.Abs(SVector2.Dot(pos - c, t)) < radius + 4f) return false;
        }

        if (new Vector2(pos.X - PodiumCenter.X, pos.Y - PodiumCenter.Z).Length() < 18f + radius) return false;

        // Keep the spectator stands along the start straight clear.
        return !(MathF.Abs(TrackFeatures.Delta(track, 0f, q.Distance)) < 60f && MathF.Abs(q.Lateral) < track.HalfWidth + 14f + radius);
    }

    private Color RandomToyColor() => ToyColors[_rng.Next(ToyColors.Length)];

    private Node3D AlphabetBlock(float size)
    {
        const string letters = "ABCDEFGHIJKLMNOPRSTUVYÆØÅ";
        var block = new Node3D();
        Color c = RandomToyColor();
        block.AddChild(Mesh(new BoxMesh { Size = new Vector3(size, size, size) }, Toon.Material(c, 0.6f), new Vector3(0, size / 2f, 0)));
        block.AddChild(Mesh(new BoxMesh { Size = new Vector3(size * 0.8f, 0.05f, size * 0.8f) }, Toon.Material(new Color(0.98f, 0.96f, 0.9f)), new Vector3(0, size + 0.02f, 0)));
        block.AddChild(new Label3D
        {
            Text = letters[_rng.Next(letters.Length)].ToString(),
            Font = UiTheme.Body,
            FontSize = 200,
            OutlineSize = 0,
            PixelSize = size * 0.0032f,
            Modulate = c.Darkened(0.15f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            RotationDegrees = new Vector3(-90, 0, 0),
            Position = new Vector3(0, size + 0.06f, 0),
        });
        return block;
    }

    private Node3D BlockStack()
    {
        var stack = new Node3D();
        float y = 0f;
        int count = 2 + _rng.Next(2);
        for (int i = 0; i < count; i++)
        {
            float size = 3.2f - i * 0.5f;
            Node3D block = AlphabetBlock(size);
            block.Position = new Vector3(0, y, 0);
            block.RotateY(_rng.NextSingle() * 0.8f - 0.4f);
            stack.AddChild(block);
            y += size;
        }

        return stack;
    }

    private Node3D Crayon(float length)
    {
        const float r = 0.75f;
        Color c = RandomToyColor();
        var crayon = new Node3D { Position = new Vector3(0, r, 0) };
        crayon.AddChild(Mesh(new CylinderMesh { TopRadius = r, BottomRadius = r, Height = length }, Toon.Material(c, 0.5f), Vector3.Zero, new Vector3(0, 0, 90)));
        crayon.AddChild(Mesh(new CylinderMesh { TopRadius = r * 1.04f, BottomRadius = r * 1.04f, Height = length * 0.55f }, Toon.Material(c.Darkened(0.25f), 0.8f), Vector3.Zero, new Vector3(0, 0, 90)));
        crayon.AddChild(Mesh(new CylinderMesh { TopRadius = 0.05f, BottomRadius = r, Height = r * 2.2f }, Toon.Material(c, 0.5f), new Vector3(length / 2f + r * 1.1f, 0, 0), new Vector3(0, 0, -90)));
        return crayon;
    }

    private Node3D Pencil(float length)
    {
        const float r = 1.4f;
        var pencil = new Node3D { Position = new Vector3(0, r, 0) };
        var rot = new Vector3(0, 0, 90);
        pencil.AddChild(Mesh(new CylinderMesh { TopRadius = r, BottomRadius = r, Height = length, RadialSegments = 6 }, Toon.Material(new Color(1f, 0.8f, 0.15f), 0.5f), Vector3.Zero, rot));
        pencil.AddChild(Mesh(new CylinderMesh { TopRadius = r * 1.02f, BottomRadius = r * 1.02f, Height = 1.6f }, Toon.Material(new Color(0.75f, 0.75f, 0.8f), 0.25f), new Vector3(-length / 2f - 0.8f, 0, 0), rot));
        pencil.AddChild(Mesh(new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 2.4f }, Toon.Material(new Color(1f, 0.55f, 0.65f), 0.8f), new Vector3(-length / 2f - 2.8f, 0, 0), rot));
        pencil.AddChild(Mesh(new CylinderMesh { TopRadius = 0.45f, BottomRadius = r, Height = 4f, RadialSegments = 6 }, Toon.Material(new Color(0.95f, 0.8f, 0.6f), 0.9f), new Vector3(length / 2f + 2f, 0, 0), new Vector3(0, 0, -90)));
        pencil.AddChild(Mesh(new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.45f, Height = 1.2f }, Toon.Material(new Color(0.2f, 0.2f, 0.25f), 0.4f), new Vector3(length / 2f + 4.6f, 0, 0), new Vector3(0, 0, -90)));
        return pencil;
    }

    private Node3D Ball(float radius)
    {
        var ball = new Node3D();
        Color a = RandomToyColor();
        Color b = RandomToyColor();
        ball.AddChild(Mesh(new SphereMesh { Radius = radius, Height = radius * 2f }, Toon.Material(a, 0.35f), new Vector3(0, radius, 0)));
        ball.AddChild(Mesh(new TorusMesh { InnerRadius = radius * 0.94f, OuterRadius = radius * 1.04f }, Toon.Material(b, 0.35f), new Vector3(0, radius, 0), new Vector3(90, 0, 0)));
        ball.AddChild(Mesh(new TorusMesh { InnerRadius = radius * 0.94f, OuterRadius = radius * 1.04f }, Toon.Material(b, 0.35f), new Vector3(0, radius, 0), new Vector3(0, 0, 90)));
        return ball;
    }

    private Node3D RingStack()
    {
        var stack = new Node3D();
        stack.AddChild(Mesh(new CylinderMesh { TopRadius = 2f, BottomRadius = 2.1f, Height = 0.5f }, Toon.Material(new Color(0.95f, 0.85f, 0.6f)), new Vector3(0, 0.25f, 0)));
        float y = 0.5f;
        for (int i = 0; i < 5; i++)
        {
            float r = 1.8f - i * 0.28f;
            stack.AddChild(Mesh(new CylinderMesh { TopRadius = r * 0.92f, BottomRadius = r, Height = 0.7f }, Toon.Material(ToyColors[i], 0.4f), new Vector3(0, y + 0.35f, 0)));
            y += 0.7f;
        }

        stack.AddChild(Mesh(new SphereMesh { Radius = 0.55f, Height = 1.1f }, Toon.Material(ToyColors[5], 0.4f), new Vector3(0, y + 0.45f, 0)));
        return stack;
    }

    private Node3D SpinningTop()
    {
        var holder = new Node3D();
        var top = new Node3D { Position = new Vector3(0, 0, 0), RotationDegrees = new Vector3(8, 0, 0) };
        Color c = RandomToyColor();
        top.AddChild(Mesh(new CylinderMesh { TopRadius = 1.6f, BottomRadius = 0.05f, Height = 1.6f }, Toon.Material(c, 0.35f), new Vector3(0, 0.8f, 0)));
        top.AddChild(Mesh(new CylinderMesh { TopRadius = 1.6f, BottomRadius = 1.6f, Height = 0.3f }, Toon.Material(RandomToyColor(), 0.35f), new Vector3(0, 1.75f, 0)));
        top.AddChild(Mesh(new CylinderMesh { TopRadius = 0.2f, BottomRadius = 0.25f, Height = 1f }, Toon.Material(c.Darkened(0.3f)), new Vector3(0, 2.4f, 0)));
        holder.AddChild(top);
        _spinningTops.Add(top);
        return holder;
    }

    private Node3D ToyTree()
    {
        var tree = new Node3D();
        tree.AddChild(Mesh(new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.45f, Height = 2f }, Toon.Material(new Color(0.6f, 0.38f, 0.22f)), new Vector3(0, 1f, 0)));
        Color green = new Color(0.3f, 0.72f, 0.3f).Lightened(_rng.NextSingle() * 0.2f);
        if (_rng.NextSingle() < 0.5f)
        {
            tree.AddChild(Mesh(new SphereMesh { Radius = 1.8f, Height = 3.6f }, Toon.Material(green, 0.6f), new Vector3(0, 3.4f, 0)));
        }
        else
        {
            tree.AddChild(Mesh(new CylinderMesh { TopRadius = 0f, BottomRadius = 1.9f, Height = 2.6f }, Toon.Material(green, 0.6f), new Vector3(0, 3f, 0)));
            tree.AddChild(Mesh(new CylinderMesh { TopRadius = 0f, BottomRadius = 1.4f, Height = 2.2f }, Toon.Material(green.Lightened(0.1f), 0.6f), new Vector3(0, 4.4f, 0)));
        }

        return tree;
    }

    private Node3D BookStack()
    {
        var stack = new Node3D();
        float y = 0f;
        int count = 2 + _rng.Next(3);
        for (int i = 0; i < count; i++)
        {
            var size = new Vector3(14f + _rng.NextSingle() * 4f, 1.6f + _rng.NextSingle(), 10f + _rng.NextSingle() * 2f);
            var book = new Node3D { Position = new Vector3(0, y, 0), Rotation = new Vector3(0, _rng.NextSingle() * 0.5f - 0.25f, 0) };
            book.AddChild(Mesh(new BoxMesh { Size = size }, Toon.Material(RandomToyColor(), 0.7f), new Vector3(0, size.Y / 2f, 0)));
            book.AddChild(Mesh(new BoxMesh { Size = new Vector3(size.X - 0.8f, size.Y * 0.75f, size.Z + 0.1f) }, Toon.Material(new Color(0.98f, 0.96f, 0.9f)), new Vector3(0.5f, size.Y / 2f, 0)));
            stack.AddChild(book);
            y += size.Y;
        }

        return stack;
    }

    private static MeshInstance3D Mesh(Mesh mesh, Material material, Vector3 position, Vector3? rotationDegrees = null, Vector3? scale = null) => new()
    {
        Mesh = mesh,
        MaterialOverride = material,
        Position = position,
        RotationDegrees = rotationDegrees ?? Vector3.Zero,
        Scale = scale ?? Vector3.One,
    };

    /// <summary>A toy peg figure that sways, and jumps when a car goes by.</summary>
    private sealed class Spectator(Node3D node, float phase)
    {
        private float _height;
        private float _velocity;
        private float _time = phase;

        public Node3D Node { get; } = node;

        public void Cheer(Random rng)
        {
            if (_height <= 0.01f) _velocity = 4f + rng.NextSingle() * 3f;
        }

        public void Update(float dt)
        {
            _time += dt;
            _velocity -= 25f * dt;
            _height = MathF.Max(0f, _height + _velocity * dt);
            if (_height <= 0f) _velocity = 0f;
            Node.Position = Node.Position with { Y = _height };
            Node.Rotation = new Vector3(0, 0, MathF.Sin(_time * 2.2f) * 0.08f);
        }
    }

    private const string FloorShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        uniform vec3 wood_a : source_color = vec3(0.80, 0.58, 0.36);
        uniform vec3 wood_b : source_color = vec3(0.70, 0.48, 0.28);
        uniform float plank_width = 5.0;
        uniform float plank_length = 30.0;

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }

        void fragment() {
            float row = floor(world_pos.x / plank_width);
            float offset = hash(vec2(row, 3.0)) * plank_length;
            float along = world_pos.z + offset;
            float col = floor(along / plank_length);
            float h = hash(vec2(row, col));
            vec3 c = mix(wood_a, wood_b, h);
            c += sin(along * 0.7 + sin(world_pos.x * 1.3 + h * 9.0) * 1.8) * 0.035;
            float fx = fract(world_pos.x / plank_width);
            float fz = fract(along / plank_length);
            float seam = step(fx, 0.025) + step(0.996, fz) + step(fz, 0.004);
            c = mix(c, c * 0.55, clamp(seam, 0.0, 1.0));
            ALBEDO = c;
            ROUGHNESS = 0.8;
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0));
        }
        """;
}
