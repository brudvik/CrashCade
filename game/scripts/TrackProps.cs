using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// The things on the track beyond road and rails, built from the same <see cref="TrackFeatures"/> the
/// simulation uses: boost pads, the toy blocks of a narrowing, the book ramp, gift boxes, the train crossing
/// (rails, barriers, lights and the train), the big ball and dropped marbles. <see cref="Update"/> animates
/// them from the world each frame.
/// </summary>
public partial class TrackProps : Node3D
{
    private static readonly Color[] BlockColors =
    [
        new(0.95f, 0.3f, 0.25f),
        new(1f, 0.8f, 0.2f),
        new(0.25f, 0.55f, 0.95f),
        new(0.35f, 0.8f, 0.35f),
        new(0.7f, 0.4f, 0.9f),
    ];

    private static readonly Color[] MarbleColors =
    [
        new(0.2f, 0.6f, 1f),
        new(1f, 0.3f, 0.35f),
        new(0.3f, 0.9f, 0.5f),
        new(1f, 0.85f, 0.25f),
        new(0.85f, 0.5f, 1f),
    ];

    private readonly List<GiftBox> _boxes = [];
    private readonly List<Label3D> _bookTitles = [];
    private readonly Dictionary<int, Node3D> _marbles = [];
    private readonly Random _rng = new(3);

    private Track _track = null!;
    private Color[] _blockColors = BlockColors;
    private Node3D? _crossing;
    private Node3D? _train;
    private Node3D? _boomIn;
    private Node3D? _boomOut;
    private readonly List<MeshInstance3D> _crossingLamps = [];
    private Material _lampOff = null!;
    private Material _lampOn = null!;
    private MeshInstance3D _ball = null!;
    private Label3D _ballWarning = null!;
    private float _time;
    private float _bellTimer;
    private TrainPhase _lastPhase;
    private float _boomAngle = Mathf.Pi / 2f;

    public void Build(Track track)
    {
        _track = track;
        _lampOff = Toon.Material(new Color(0.25f, 0.08f, 0.08f), 0.4f);
        _lampOn = Toon.Glow(new Color(1f, 0.15f, 0.1f), 4f);

        bool kitchen = track.Theme == TrackTheme.Kitchen;
        bool bathroom = track.Theme == TrackTheme.Bathroom;
        _blockColors = kitchen ? SugarColors : bathroom ? SoapBlockColors : BlockColors;
        TrackFeatures features = track.Features;
        foreach (BoostPad pad in features.BoostPads) AddChild(BoostPadMesh(pad));
        foreach (Narrowing narrowing in features.Narrowings) AddChild(Blocks(narrowing));
        bool sandbox = track.Theme == TrackTheme.Sandbox;
        foreach (Ramp ramp in features.Ramps) AddChild(kitchen ? CuttingBoard(ramp) : bathroom ? Sponge(ramp) : sandbox ? SandRamp(ramp) : Book(ramp));
        foreach (Bridge bridge in features.Bridges) AddChild(bathroom ? ToothbrushBridge(bridge) : SpaghettiBridge(bridge));
        foreach (SurfacePatch patch in features.Surfaces) AddChild(Smear(patch));
        foreach (Drain drain in features.Drains) AddChild(DrainMesh(drain));
        foreach (Shower shower in features.Showers) AddChild(ShowerRigMesh(shower));
        BuildSandbox(features);
        for (int r = 0; r < features.ItemBoxRows.Count; r++)
        {
            for (int i = 0; i < features.ItemBoxRows[r].Laterals.Length; i++) AddGiftBox(r, i);
        }

        if (features.Crossing is { } crossing) AddChild(Crossing(crossing));

        _ball = new MeshInstance3D
        {
            Name = "Ball",
            Mesh = new SphereMesh { Radius = Hazards.BallRadius, Height = Hazards.BallRadius * 2f, RadialSegments = 32, Rings = 16 },
            // In the kitchen the big ball is an egg: it wobbles as it rolls, and cracks on the first car it hits.
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = kitchen ? EggShader : BeachBallShader } },
            Visible = false,
        };
        AddChild(_ball);
        _egg = kitchen;
        if (bathroom)
        {
            // In the bathroom the big ball is a mother duck with her ducklings waddling across the road.
            _ducks = DuckFamily();
            AddChild(_ducks);
        }

        _ballWarning = new Label3D
        {
            Text = "!",
            Font = UiTheme.Comic,
            FontSize = 160,
            OutlineSize = 30,
            PixelSize = 0.02f,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Modulate = new Color(1f, 0.3f, 0.2f),
            OutlineModulate = UiTheme.Ink,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_ballWarning);
    }

    /// <summary>No crossing bells or train horn (the results screen).</summary>
    public bool Quiet { get; set; }

    /// <summary>After a language change.</summary>
    public void RefreshTexts()
    {
        foreach (Label3D title in _bookTitles) title.Text = Loc.T("EVENTYR");
    }

    /// <summary>Animates everything from the world (null in the menu: everything idle).</summary>
    public void Update(World? world, float alpha, float delta)
    {
        _time += delta;
        float hazardTime = world is { HazardTime: >= 0f } ? world.HazardTime + alpha * World.TickDelta : -1f;

        foreach (GiftBox box in _boxes) box.Update(world?.BoxReady(box.Row, box.Index) ?? true, _time, delta);
        UpdateTrain(world, hazardTime, delta);
        UpdateBall(world, hazardTime);
        UpdateMarbles(world);
        UpdateBalls(world, alpha);
        UpdateBathroom(world, hazardTime, delta);
        UpdateSandbox(world, hazardTime, delta);
    }

    // ---------------------------------------------------------------- building

    private (Vector3 Position, float Yaw) Frame(float distance, float lateral, float height = 0f)
    {
        (SVector2 p, SVector2 t) = _track.SampleAt(distance);
        var right = new SVector2(-t.Y, t.X);
        return ((p + right * lateral).ToGodot(height), -MathF.Atan2(t.Y, t.X));
    }

    private static MeshInstance3D Mesh(Mesh mesh, Material material, Vector3 position, Vector3? rotation = null) => new()
    {
        Mesh = mesh,
        MaterialOverride = material,
        Position = position,
        Rotation = rotation ?? Vector3.Zero,
    };

    private MeshInstance3D BoostPadMesh(BoostPad pad)
    {
        (Vector3 position, float yaw) = Frame(pad.Distance + pad.Length / 2f, pad.CenterLateral, 0.065f);
        return new MeshInstance3D
        {
            Name = "BoostPad",
            Mesh = new PlaneMesh { Size = new Vector2(pad.Length, pad.Width) },
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = BoostPadShader } },
            Position = position,
            Rotation = new Vector3(0, yaw, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>Stacks of toy blocks between the rails and the gap of a narrowing.</summary>
    private Node3D Blocks(Narrowing n)
    {
        var root = new Node3D { Name = "Narrowing" };
        float hw = _track.HalfWidth;
        float start = n.Start - n.Taper;
        float end = n.End + n.Taper;
        int index = 0;
        for (float d = start; d < end - 0.01f; index++)
        {
            // Short blocks on the tapers follow the slope; long ones line the gap.
            bool taper = d < n.Start - 0.01f || d >= n.End - 0.01f;
            float step = MathF.Min(taper ? 1f : 4f, end - d);
            (float min, float max, _, _) = _track.Features.WallsAt(_track, d + step / 2f);
            float height = taper ? 1.25f : index % 2 == 0 ? 1.35f : 1.55f;
            int left = taper ? 0 : index % 2 == 0 ? 0 : 1;
            int right = taper ? 2 : index % 2 == 0 ? 2 : 1;
            AddBlock(root, d + step / 2f, step, -hw - 0.2f, min, height, left);
            AddBlock(root, d + step / 2f, step, max, hw + 0.2f, height, right);
            d += step;
        }

        return root;
    }

    private void AddBlock(Node3D root, float distance, float length, float fromLateral, float toLateral, float height, int colorIndex)
    {
        float width = toLateral - fromLateral;
        if (width < 0.15f) return;
        (Vector3 position, float yaw) = Frame(distance, (fromLateral + toLateral) / 2f, height / 2f);
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length - 0.04f, height, width) }, Toon.Material(_blockColors[colorIndex % _blockColors.Length], 0.6f), position, new Vector3(0, yaw, 0)));
    }

    /// <summary>A big picture book lying on the road as a ramp: cream pages under a red cover.</summary>
    private Node3D Book(Ramp ramp)
    {
        const float rise = 0.75f;
        float depth = ramp.Depth + 0.4f;
        (Vector3 position, float yaw) = Frame(ramp.Distance - depth / 2f, ramp.CenterLateral, rise / 2f);
        var root = new Node3D { Name = "Ramp", Position = position, Rotation = new Vector3(0, yaw, 0) };

        // Pages (cream, showing along both sides) under a slightly narrower cover with a title and stripes.
        var cover = Toon.Material(new Color(0.9f, 0.25f, 0.3f), 0.6f);
        root.AddChild(Mesh(new PrismMesh { Size = new Vector3(depth, rise, ramp.Width), LeftToRight = 1f }, Toon.Material(new Color(0.98f, 0.94f, 0.82f), 0.9f), Vector3.Zero));
        float slope = MathF.Atan2(rise, depth);
        float length = MathF.Sqrt(depth * depth + rise * rise);
        var lid = new Node3D { Position = new Vector3(0, 0.06f, 0), Rotation = new Vector3(0, 0, slope) };
        root.AddChild(lid);
        lid.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.1f, 0.1f, ramp.Width - 1.1f) }, cover, Vector3.Zero));
        foreach (float z in new[] { -1f, 1f })
        {
            lid.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.1f, 0.12f, 0.35f) }, Toon.Material(new Color(1f, 0.8f, 0.2f), 0.5f), new Vector3(0, 0.01f, z * (ramp.Width / 2f - 1.0f))));
        }

        var title = new Label3D
        {
            Text = Loc.T("EVENTYR"),
            Font = UiTheme.Comic,
            FontSize = 96,
            OutlineSize = 16,
            PixelSize = 0.012f,
            Modulate = new Color(1f, 0.95f, 0.8f),
            OutlineModulate = UiTheme.Ink,
            Position = new Vector3(0, 0.07f, 0),
            // Lying on the cover, reading towards the driver.
            Rotation = new Vector3(-Mathf.Pi / 2f, -Mathf.Pi / 2f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        lid.AddChild(title);
        _bookTitles.Add(title);
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.16f, rise + 0.12f, ramp.Width - 1.1f) }, cover, new Vector3(depth / 2f, 0f, 0)));
        return root;
    }

    private void AddGiftBox(int row, int index)
    {
        SVector2 p = TrackFeatures.BoxPosition(_track, _track.Features.ItemBoxRows[row], index);
        var root = new Node3D { Name = $"Gift{row}_{index}", Position = p.ToGodot(1.1f) };
        var spin = new Node3D();
        root.AddChild(spin);

        Color color = BlockColors[(row * 3 + index) % BlockColors.Length];
        var ribbon = Toon.Material(new Color(1f, 0.92f, 0.4f), 0.4f);
        spin.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.3f, 1.3f, 1.3f) }, Toon.Material(color, 0.5f), Vector3.Zero));
        spin.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.34f, 1.34f, 0.26f) }, ribbon, Vector3.Zero));
        spin.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.26f, 1.34f, 1.34f) }, ribbon, Vector3.Zero));
        spin.AddChild(Mesh(new SphereMesh { Radius = 0.28f, Height = 0.4f }, ribbon, new Vector3(-0.22f, 0.78f, 0)));
        spin.AddChild(Mesh(new SphereMesh { Radius = 0.28f, Height = 0.4f }, ribbon, new Vector3(0.22f, 0.78f, 0)));

        var label = new Label3D
        {
            Text = "?",
            Font = UiTheme.Comic,
            FontSize = 96,
            OutlineSize = 18,
            PixelSize = 0.01f,
            Modulate = Colors.White,
            OutlineModulate = UiTheme.Ink,
            Position = new Vector3(0, 0, 0.68f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        spin.AddChild(label);

        // A soft patch on the road under the floating box.
        MeshInstance3D blob = Toon.Blob(new Vector2(2.2f, 2.2f), 0.35f);
        blob.Position = new Vector3(0, 0.08f - 1.1f, 0);
        root.AddChild(blob);

        AddChild(root);
        _boxes.Add(new GiftBox(root, spin, row, index, _rng.NextSingle() * Mathf.Tau));
    }

    /// <summary>
    /// Rails across the road and far out on both sides, a barrier and flashing lights on each side of the
    /// road, and the toy train. Built in the crossing's own frame: X along the rails, Z against the driving direction.
    /// </summary>
    private Node3D Crossing(RailCrossing crossing)
    {
        (SVector2 p, SVector2 t) = _track.SampleAt(crossing.Distance);
        var across = new SVector2(-t.Y, t.X);
        _crossing = new Node3D { Name = "Crossing", Position = p.ToGodot(), Rotation = new Vector3(0, -MathF.Atan2(across.Y, across.X), 0) };

        var steel = Toon.Material(new Color(0.55f, 0.58f, 0.65f), 0.3f);
        var wood = Toon.Material(new Color(0.55f, 0.35f, 0.22f), 0.9f);
        const float railLength = 170f;
        foreach (float z in new[] { -0.75f, 0.75f })
        {
            _crossing.AddChild(Mesh(new BoxMesh { Size = new Vector3(railLength, 0.12f, 0.16f) }, steel, new Vector3(0, 0.12f, z)));
        }

        for (float x = -railLength / 2f; x <= railLength / 2f; x += 1.4f)
        {
            _crossing.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.5f, 0.07f, 2.3f) }, wood, new Vector3(x, 0.06f, 0)));
        }

        float hw = _track.HalfWidth;
        float gate = crossing.HalfDepth + 0.9f;
        _boomIn = Barrier(new Vector3(-hw - 1.1f, 0, gate), 0f);
        _boomOut = Barrier(new Vector3(hw + 1.1f, 0, -gate), Mathf.Pi);
        _train = Train();
        _train.Visible = false;
        _crossing.AddChild(_train);
        return _crossing;
    }

    /// <summary>A post with two lamps and a striped arm that swings down across the road.</summary>
    private Node3D Barrier(Vector3 at, float yaw)
    {
        var post = new Node3D { Position = at, Rotation = new Vector3(0, yaw, 0) };
        _crossing!.AddChild(post);
        post.AddChild(Mesh(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.22f, Height = 2.4f }, Toon.Material(new Color(0.95f, 0.95f, 0.9f)), new Vector3(0, 1.2f, 0)));
        post.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.3f, 0.5f, 1.3f) }, Toon.Material(UiTheme.Ink), new Vector3(0, 2.25f, 0)));
        foreach (float z in new[] { -0.38f, 0.38f })
        {
            var lamp = Mesh(new SphereMesh { Radius = 0.24f, Height = 0.48f }, _lampOff, new Vector3(0.1f, 2.25f, z));
            post.AddChild(lamp);
            _crossingLamps.Add(lamp);
        }

        var pivot = new Node3D { Position = new Vector3(0, 1.3f, 0), Rotation = new Vector3(0, 0, _boomAngle) };
        post.AddChild(pivot);
        float length = _track.HalfWidth * 2f + 0.4f;
        int stripes = 8;
        for (int i = 0; i < stripes; i++)
        {
            Color c = i % 2 == 0 ? new Color(0.95f, 0.2f, 0.2f) : new Color(0.97f, 0.96f, 0.92f);
            pivot.AddChild(Mesh(new BoxMesh { Size = new Vector3(length / stripes, 0.22f, 0.22f) }, Toon.Material(c), new Vector3((i + 0.5f) * length / stripes, 0, 0)));
        }

        return pivot;
    }

    /// <summary>A chunky toy locomotive and three wagons, front at the node's origin, facing +X.</summary>
    private static Node3D Train()
    {
        var train = new Node3D { Name = "Train" };
        var wheel = Toon.Material(new Color(0.15f, 0.12f, 0.18f), 0.6f);
        var trim = Toon.Material(new Color(1f, 0.8f, 0.2f), 0.4f);

        var loco = Toon.Paint(new Color(0.2f, 0.45f, 0.95f));
        train.AddChild(Mesh(new BoxMesh { Size = new Vector3(5.2f, 1.7f, 2f) }, loco, new Vector3(-2.6f, 1.25f, 0)));
        train.AddChild(Mesh(new BoxMesh { Size = new Vector3(2f, 1.3f, 2.1f) }, Toon.Paint(new Color(0.95f, 0.3f, 0.25f)), new Vector3(-4.2f, 2.6f, 0)));
        train.AddChild(Mesh(new CylinderMesh { TopRadius = 0.45f, BottomRadius = 0.3f, Height = 1.2f }, Toon.Material(UiTheme.Ink), new Vector3(-1f, 2.6f, 0)));
        train.AddChild(Mesh(new PrismMesh { Size = new Vector3(0.9f, 0.8f, 2f), LeftToRight = 0f }, trim, new Vector3(0.35f, 0.75f, 0), new Vector3(0, Mathf.Pi, 0)));

        Color[] wagonColors = [new(1f, 0.8f, 0.2f), new(0.35f, 0.8f, 0.35f), new(0.95f, 0.3f, 0.25f)];
        for (int i = 0; i < 3; i++)
        {
            float x = -6.1f - i * 5.6f;
            train.AddChild(Mesh(new BoxMesh { Size = new Vector3(4.9f, 1.5f, 1.9f) }, Toon.Paint(wagonColors[i]), new Vector3(x - 2.45f, 1.15f, 0)));
            train.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.7f, 0.25f, 0.25f) }, wheel, new Vector3(x + 0.35f, 0.7f, 0)));
        }

        for (float x = -1f; x > -23f; x -= 2.4f)
        {
            foreach (float z in new[] { -0.95f, 0.95f })
            {
                train.AddChild(Mesh(new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 0.25f }, wheel, new Vector3(x, 0.55f, z), new Vector3(Mathf.Pi / 2f, 0, 0)));
            }
        }

        return train;
    }

    // ---------------------------------------------------------------- animation

    private void UpdateTrain(World? world, float time, float delta)
    {
        if (_crossing == null || _train == null) return;

        TrainState train = time >= 0f && world != null ? world.Hazards.Train(time) : default;
        bool active = train.Phase != TrainPhase.Idle;

        // Barriers: down while the lights flash, up otherwise.
        float targetAngle = active ? 0f : Mathf.Pi / 2f;
        _boomAngle = Mathf.MoveToward(_boomAngle, targetAngle, delta * 1.6f);
        if (_boomIn != null) _boomIn.Rotation = new Vector3(0, 0, _boomAngle);
        if (_boomOut != null) _boomOut.Rotation = new Vector3(0, 0, _boomAngle);

        bool blink = active && (int)(_time / 0.4f) % 2 == 0;
        for (int i = 0; i < _crossingLamps.Count; i++)
        {
            bool on = active && (i % 2 == 0) == blink;
            _crossingLamps[i].MaterialOverride = on ? _lampOn : _lampOff;
        }

        // The train comes in during the warning, reaches the road as the crossing closes and is gone by the end.
        _train.Visible = active;
        if (active)
        {
            float t = train.Phase == TrainPhase.Warning
                ? train.Progress * Hazards.TrainWarningTime
                : Hazards.TrainWarningTime + train.Progress * Hazards.TrainClosedTime;
            float head = -70f + 20f * t;
            _train.Position = new Vector3(head * train.Direction, 0.1f, 0);
            _train.Rotation = new Vector3(0, train.Direction > 0 ? 0f : Mathf.Pi, 0);
        }

        Vector3 soundAt = _crossing.GlobalPosition;
        if (active && !Quiet)
        {
            _bellTimer -= delta;
            if (_bellTimer <= 0f)
            {
                _bellTimer = 0.42f;
                GameAudio.Instance?.CrossingBell(soundAt);
            }
        }

        if (train.Phase == TrainPhase.Closed && _lastPhase != TrainPhase.Closed && !Quiet) GameAudio.Instance?.TrainHorn(soundAt);
        _lastPhase = train.Phase;
    }

    private bool _egg;

    private void UpdateBall(World? world, float time)
    {
        BallState? ball = time >= 0f && world != null ? world.Hazards.Ball(time) : null;
        if (ball is { } cracked && world!.IsCracked(cracked)) ball = null;
        _ball.Visible = ball.HasValue && _ducks == null;
        if (_ducks != null)
        {
            UpdateDucks(ball);
        }
        else if (ball is { } b)
        {
            _ball.Position = b.Position.ToGodot(b.Radius);
            var direction = b.Velocity.ToGodot().Normalized();
            Vector3 axis = Vector3.Up.Cross(direction).Normalized();
            if (_egg)
            {
                // Lying on its side, long along the roll axis, rocking a little from end to end.
                float rock = MathF.Sin(b.RollAngle * 0.5f) * 0.3f;
                var frame = new Basis(direction, Vector3.Up, direction.Cross(Vector3.Up));
                _ball.Basis = new Basis(direction, rock) * new Basis(axis, b.RollAngle) * frame * Basis.FromScale(new Vector3(0.82f, 0.82f, 1.15f));
                _ball.Position = b.Position.ToGodot(b.Radius * 0.82f);
            }
            else
            {
                _ball.Basis = new Basis(axis, b.RollAngle);
            }
        }

        var next = time >= 0f && world != null ? world.Hazards.NextBall(time, 1.8f) : null;
        _ballWarning.Visible = next.HasValue;
        if (next is { } warning)
        {
            _ballWarning.Position = warning.Position.ToGodot(2.2f);
            float pulse = 1f + 0.25f * MathF.Sin(_time * 18f);
            _ballWarning.Scale = Vector3.One * pulse;
        }
    }

    private void UpdateMarbles(World? world)
    {
        IReadOnlyList<MarblePatch> patches = world?.Patches ?? [];
        foreach (int id in _marbles.Keys.Where(id => patches.All(p => p.Id != id)).ToList())
        {
            _marbles[id].QueueFree();
            _marbles.Remove(id);
        }

        foreach (MarblePatch patch in patches)
        {
            if (!_marbles.TryGetValue(patch.Id, out Node3D? node))
            {
                node = patch.Kind switch
                {
                    DropKind.Butter => ButterLump(patch),
                    DropKind.Yolk => Yolk(patch),
                    DropKind.FakeBox => FakeBox(patch),
                    DropKind.Castle => BucketCastle(patch),
                    _ => MarbleCluster(patch),
                };
                // On the road it was dropped on: an overpass is above the floor.
                node.Position += new Vector3(0, patch.Level, 0);
                AddChild(node);
                _marbles[patch.Id] = node;
            }

            float left = patch.ExpiresAt - world!.Clock;
            node.Scale = Vector3.One * Mathf.Clamp(left, 0.05f, 1f);
            if (patch.Kind == DropKind.FakeBox)
            {
                // A real gift box turns slowly round; the fake one only rocks on the spot.
                float phase = patch.Id % 7;
                node.GetChild<Node3D>(0).Rotation = new Vector3(0.1f * MathF.Sin(_time * 5f + phase), 0.3f * MathF.Sin(_time * 1.3f + phase), 0.12f * MathF.Sin(_time * 4f + phase));
            }
        }
    }

    /// <summary>
    /// A fake gift box: looks almost like the real ones, but the question mark is upside down, the ribbon is
    /// grey and it doesn't turn. A sharp eye can spot it.
    /// </summary>
    private Node3D FakeBox(MarblePatch patch)
    {
        var root = new Node3D { Name = "FakeBox", Position = patch.Position.ToGodot(1.1f) };
        var spin = new Node3D();
        root.AddChild(spin);
        Color color = BlockColors[patch.Id % BlockColors.Length].Darkened(0.15f);
        var ribbon = Toon.Material(new Color(0.78f, 0.78f, 0.74f), 0.4f);
        spin.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.3f, 1.3f, 1.3f) }, Toon.Material(color, 0.5f), Vector3.Zero));
        spin.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.34f, 1.34f, 0.26f) }, ribbon, Vector3.Zero));
        spin.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.26f, 1.34f, 1.34f) }, ribbon, Vector3.Zero));
        spin.AddChild(Mesh(new SphereMesh { Radius = 0.28f, Height = 0.4f }, ribbon, new Vector3(0, 0.78f, 0)));
        foreach (float side in new[] { 1f, -1f })
        {
            spin.AddChild(new Label3D
            {
                Text = "¿",
                Font = UiTheme.Comic,
                FontSize = 96,
                OutlineSize = 18,
                PixelSize = 0.01f,
                Modulate = Colors.White,
                OutlineModulate = UiTheme.Ink,
                Position = new Vector3(0, 0, side * 0.68f),
                RotationDegrees = new Vector3(0, side > 0 ? 0 : 180, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        return root;
    }

    /// <summary>A cracked egg on the road: a puddle of white, the yolk on top and bits of shell.</summary>
    private static Node3D Yolk(MarblePatch patch)
    {
        var root = new Node3D { Name = "Yolk", Position = patch.Position.ToGodot() };
        var rng = new Random(patch.Id);
        var white = Toon.Material(new Color(0.97f, 0.97f, 0.92f), 0.15f);
        var yolk = Toon.Material(new Color(1f, 0.7f, 0.1f), 0.2f);
        var shell = Toon.Paint(new Color(0.99f, 0.96f, 0.88f));
        for (int i = 0; i < 5; i++)
        {
            float angle = rng.NextSingle() * Mathf.Tau;
            float r = patch.Radius * (0.4f + rng.NextSingle() * 0.25f);
            float off = i == 0 ? 0f : patch.Radius * 0.4f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 0.05f, RadialSegments = 20 },
                MaterialOverride = white,
                Position = new Vector3(MathF.Cos(angle) * off, 0.04f + i * 0.003f, MathF.Sin(angle) * off),
                Scale = new Vector3(1f + rng.NextSingle() * 0.4f, 1f, 1f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = patch.Radius * 0.35f, Height = patch.Radius * 0.35f, IsHemisphere = true },
            MaterialOverride = yolk,
            Position = new Vector3(0.2f, 0.06f, -0.1f),
        });
        for (int i = 0; i < 4; i++)
        {
            float angle = rng.NextSingle() * Mathf.Tau;
            float r = patch.Radius * (0.8f + rng.NextSingle() * 0.4f);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.45f, Height = 0.9f, IsHemisphere = true },
                MaterialOverride = shell,
                Position = new Vector3(MathF.Cos(angle) * r, 0.05f, MathF.Sin(angle) * r),
                RotationDegrees = new Vector3(rng.NextSingle() * 160f, rng.NextSingle() * 360f, 0),
                Scale = new Vector3(1f, 0.6f, 0.8f),
            });
        }

        root.Scale = Vector3.One * 0.2f;
        return root;
    }

    private readonly Dictionary<int, Node3D> _rubberBalls = [];

    /// <summary>Rubber balls bouncing along the road, drawn between ticks.</summary>
    private void UpdateBalls(World? world, float alpha)
    {
        IReadOnlyList<RollingBall> balls = world?.Balls ?? [];
        foreach (int id in _rubberBalls.Keys.Where(id => balls.All(b => b.Id != id)).ToList())
        {
            _rubberBalls[id].QueueFree();
            _rubberBalls.Remove(id);
        }

        foreach (RollingBall ball in balls)
        {
            if (!_rubberBalls.TryGetValue(ball.Id, out Node3D? node))
            {
                node = RubberBall();
                AddChild(node);
                _rubberBalls[ball.Id] = node;
            }

            RollingBall ahead = ball with { Distance = world!.Track.Wrap(ball.Distance + ball.Speed * alpha * World.TickDelta) };
            (System.Numerics.Vector2 at, System.Numerics.Vector2 velocity) = world.BallPose(ahead);
            float age = world.Clock - ball.ThrownAt + alpha * World.TickDelta;
            float bounce = MathF.Abs(MathF.Sin(age * 7f)) * 1.1f * MathF.Exp(-age * 0.25f);
            node.Position = at.ToGodot(RollingBall.Radius + bounce);
            node.Rotation = new Vector3(0, -MathF.Atan2(velocity.Y, velocity.X), 0);
            Node3D spin = node.GetChild<Node3D>(0);
            spin.Rotation = new Vector3(0, 0, -age * ball.Speed / RollingBall.Radius);
        }
    }

    private static Node3D RubberBall()
    {
        var root = new Node3D { Name = "RubberBall" };
        var spin = new Node3D();
        root.AddChild(spin);
        float r = RollingBall.Radius;
        spin.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = r, Height = r * 2f },
            MaterialOverride = Toon.Paint(new Color(1f, 0.25f, 0.3f)),
        });
        spin.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = r * 1.01f, BottomRadius = r * 1.01f, Height = r * 0.45f },
            MaterialOverride = Toon.Paint(new Color(1f, 0.85f, 0.2f)),
            RotationDegrees = new Vector3(90, 0, 0),
        });
        spin.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = r * 0.25f, Height = r * 0.5f },
            MaterialOverride = Toon.Paint(new Color(1f, 1f, 1f)),
            Position = new Vector3(r * 0.55f, r * 0.55f, r * 0.45f),
        });
        return root;
    }

    /// <summary>A dropped lump of butter: a glossy smear with the pat on top.</summary>
    private static Node3D ButterLump(MarblePatch patch)
    {
        var root = new Node3D { Name = "Butter", Position = patch.Position.ToGodot() };
        var rng = new Random(patch.Id);
        var butter = Toon.Material(new Color(1f, 0.9f, 0.45f), 0.3f);
        var shine = Toon.Material(new Color(1f, 0.97f, 0.8f), 0.1f);
        for (int i = 0; i < 4; i++)
        {
            float angle = rng.NextSingle() * Mathf.Tau;
            float r = patch.Radius * (0.45f + rng.NextSingle() * 0.3f);
            float off = i == 0 ? 0f : patch.Radius * 0.35f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 0.05f, RadialSegments = 20 },
                MaterialOverride = i == 3 ? shine : butter,
                Position = new Vector3(MathF.Cos(angle) * off, 0.04f + i * 0.004f, MathF.Sin(angle) * off),
                Scale = new Vector3(1f + rng.NextSingle() * 0.5f, 1f, 1f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.0f, 0.45f, 0.7f) },
            MaterialOverride = butter,
            Position = new Vector3(0, 0.25f, 0),
            RotationDegrees = new Vector3(6, rng.NextSingle() * 360f, -8),
        });
        root.Scale = Vector3.One * 0.2f;
        return root;
    }

    private Node3D MarbleCluster(MarblePatch patch)
    {
        var root = new Node3D { Name = "Marbles", Position = patch.Position.ToGodot() };
        var rng = new Random(patch.Id);
        int count = 18;
        for (int i = 0; i < count; i++)
        {
            float angle = rng.NextSingle() * Mathf.Tau;
            float r = MathF.Sqrt(rng.NextSingle()) * patch.Radius * 0.85f;
            float size = 0.16f + rng.NextSingle() * 0.08f;
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = size, Height = size * 2f, RadialSegments = 10, Rings = 5 },
                MaterialOverride = Toon.Paint(MarbleColors[rng.Next(MarbleColors.Length)]),
                Position = new Vector3(MathF.Cos(angle) * r, size, MathF.Sin(angle) * r),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }

        root.Scale = Vector3.One * 0.2f;
        return root;
    }

    /// <summary>A gift box that bobs and turns, and shrinks away while it is taken.</summary>
    private sealed class GiftBox(Node3D root, Node3D spin, int row, int index, float phase)
    {
        private float _scale = 1f;

        public int Row { get; } = row;
        public int Index { get; } = index;

        public void Update(bool ready, float time, float delta)
        {
            _scale = ready ? Mathf.MoveToward(_scale, 1f, delta * 4f) : Mathf.MoveToward(_scale, 0f, delta * 10f);
            root.Visible = _scale > 0.02f;
            float pop = ready && _scale < 1f ? 1f + MathF.Sin(_scale * Mathf.Pi) * 0.3f : 1f;
            root.Scale = Vector3.One * Mathf.Max(0.001f, _scale * pop);
            spin.Rotation = new Vector3(0.25f, time * 1.6f + phase, 0.1f);
            spin.Position = new Vector3(0, MathF.Sin(time * 2.4f + phase) * 0.2f, 0);
        }
    }

    // ---------------------------------------------------------------- shaders

    private const string BoostPadShader = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, shadows_disabled;

        uniform vec3 base : source_color = vec3(0.95, 0.42, 0.10);
        uniform vec3 glow : source_color = vec3(1.0, 0.92, 0.35);
        uniform vec3 edge : source_color = vec3(0.10, 0.07, 0.16);
        uniform float chevrons = 3.0;
        uniform float speed = 1.8;

        void fragment() {
            // UV.x runs along the pad in the driving direction, UV.y across it.
            float across = abs(UV.y - 0.5) * 2.0;
            float v = fract(UV.x * chevrons + across * 0.55 - TIME * speed);
            float arrow = smoothstep(0.0, 0.05, v) * (1.0 - smoothstep(0.42, 0.47, v));
            vec3 c = mix(base * 0.75, glow * 1.9, arrow);
            float border = smoothstep(0.86, 0.9, across) + smoothstep(0.94, 0.97, abs(UV.x - 0.5) * 2.0);
            ALBEDO = mix(c, edge, clamp(border, 0.0, 1.0));
        }
        """;

    private const string BeachBallShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        const vec3 segments[6] = vec3[](
            vec3(0.95, 0.25, 0.25), vec3(0.98, 0.97, 0.92), vec3(0.25, 0.55, 0.95),
            vec3(1.0, 0.82, 0.2), vec3(0.98, 0.97, 0.92), vec3(0.35, 0.8, 0.4));

        void fragment() {
            vec3 c = segments[int(floor(UV.x * 6.0)) % 6];
            if (abs(UV.y - 0.5) > 0.44) c = vec3(0.98, 0.97, 0.92);
            ALBEDO = c;
            ROUGHNESS = 0.35;
            EMISSION = c * toon_ambient((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
        }
        """;
}
