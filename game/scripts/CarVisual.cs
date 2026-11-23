using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// A chubby cartoon car with a face: headlight eyes that follow the steering and blink, eyebrows that
/// frown when drifting or boosting and jump up on a crash, and a mouth that pops into an "O".
/// The body squashes and stretches on impacts and boosts. Everything is built from primitives.
///
/// Impacts are detected from the motion itself (a sudden change in velocity), so they work the same
/// for local cars and for remote cars whose state arrives over the network.
/// </summary>
public partial class CarVisual : Node3D
{
    private static readonly Color Tier1Spark = new(0.35f, 0.85f, 1f);
    private static readonly Color Tier2Spark = new(1f, 0.6f, 0.15f);
    private const float WheelRadius = 0.42f;

    private MeshInstance3D _contactShadow = null!;
    private Node3D _tilt = null!;
    private Node3D _squash = null!;
    private Node3D[] _frontWheels = [];
    private Node3D[] _wheelSpinners = [];
    private Node3D[] _eyes = [];
    private Node3D[] _pupils = [];
    private Node3D[] _brows = [];
    private Node3D _mouth = null!;
    private CpuParticles3D _smoke = null!;
    private CpuParticles3D _sparks = null!;
    private CpuParticles3D _flame = null!;
    private Node3D _stars = null!;
    private MeshInstance3D _shield = null!;
    private MeshInstance3D _bubble = null!;
    private Node3D? _propeller;
    private Node3D? _hatNode;
    private Node3D? _lamps;

    /// <summary>Night race: head- and tail-lights on.</summary>
    public void SetNight(bool night)
    {
        if (_lamps != null) _lamps.Visible = night;
    }
    private Node3D? _rottenEgg;
    private Node3D[] _stinkPuffs = [];
    private bool _wasSpinning;
    private bool _wasSkidding;
    private float _lastDizzy;
    private float _time;

    private float _roll;
    private float _pitch;
    private float _lastSpeed;
    private Vector3 _lastVelocity;
    private bool _hasLast;
    private float _stretch;
    private float _stretchVelocity;
    private float _hop;
    private float _hopVelocity;

    /// <summary>Height from the simulation (jumps off ramps and springs), on top of the visual hop.</summary>
    private float _height;
    private float _wheelAngle;
    private float _blinkTimer = 2f;
    private float _surprise;
    private float _impactCooldown;
    private float _lastBoost;
    private readonly Random _rng = new();

    /// <summary>A knock: position, strength (change of speed in m/s) and what kind of knock it was.</summary>
    public event Action<Vector3, float, HitKind>? Impact;

    /// <summary>A boost just kicked in.</summary>
    public event Action<CarVisual>? BoostStarted;

    public Color Color { get; private set; }

    /// <summary>True while the tyres are sliding (drift or hard cornering), for skid marks and sound.</summary>
    public bool Skidding { get; private set; }

    /// <summary>Engine note for the car class: higher for the light car, deeper for the bully (set by RaceVisuals).</summary>
    public float EnginePitch { get; set; } = 1f;

    /// <summary>Foot down on the grid: the engine revs and the car shakes.</summary>
    public bool Revving { get; set; }

    /// <summary>What the tyres roll on, for the rolling sound (set by RaceVisuals every frame).</summary>
    public RoadSound Surface { get; set; }

    /// <summary>Colour of the tyre smoke and drift dust: sand in the sandbox, white elsewhere (set per track).</summary>
    public static Color DustColor { get; set; } = new(1f, 1f, 1f, 0.85f);

    public float Speed { get; private set; }
    public bool Drifting { get; private set; }
    public bool Boosting { get; private set; }

    /// <param name="look">Pattern, sticker and wheels from the garage (colour and hat come from the other parameters).</param>
    /// <param name="number">The start number, for the number sticker.</param>
    public void Build(Color color, string name, HatKind hat = HatKind.None, CarLook look = default, int number = 1)
    {
        Color = color;
        Material body = CarParts.Paint(color, look.Pattern);
        Material paint = CarParts.PatternOnArches(look.Pattern) ? body : Toon.Paint(color);
        var accent = Toon.Paint(color.Lightened(0.55f));
        var dark = Toon.Material(new Color(0.12f, 0.1f, 0.15f), 0.9f);
        var glass = Toon.Paint(new Color(0.18f, 0.28f, 0.45f));
        var white = Toon.Material(new Color(0.98f, 0.98f, 0.96f), 0.4f);
        var hub = Toon.Material(new Color(0.95f, 0.92f, 0.85f), 0.4f);

        _nameLabel = new Node3D { Position = new Vector3(0, 3.3f, 0) };
        AddChild(_nameLabel);
        RearMirror.WithTwin(_nameLabel, () => new Label3D
        {
            Text = name,
            Font = UiTheme.Body,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 56,
            OutlineSize = 14,
            PixelSize = 0.01f,
            Modulate = color.Lightened(0.3f),
            OutlineModulate = UiTheme.Ink,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        _contactShadow = ContactShadow();
        AddChild(_contactShadow);

        _tilt = new Node3D { Name = "Tilt" };
        AddChild(_tilt);
        _squash = new Node3D { Name = "Squash" };
        _tilt.AddChild(_squash);

        // Body: a squashed sphere with chunky wheel arches.
        _squash.AddChild(Part(new SphereMesh { Radius = 1f, Height = 2f }, body, new Vector3(0, 0.78f, 0), scale: new Vector3(1.45f, 0.5f, 0.84f)));
        foreach ((float x, float z) in WheelSpots())
        {
            _squash.AddChild(Part(new SphereMesh { Radius = 1f, Height = 2f }, paint, new Vector3(x, 0.72f, z * 1.02f), scale: new Vector3(0.55f, 0.36f, 0.3f)));
        }

        _squash.AddChild(Part(new SphereMesh { Radius = 1f, Height = 2f }, glass, new Vector3(-0.3f, 1.12f, 0), scale: new Vector3(0.66f, 0.42f, 0.64f)));
        _squash.AddChild(Part(new BoxMesh { Size = new Vector3(0.4f, 0.08f, 1.6f) }, accent, new Vector3(-1.35f, 1.3f, 0)));
        foreach (float z in new[] { -0.5f, 0.5f })
        {
            _squash.AddChild(Part(new BoxMesh { Size = new Vector3(0.08f, 0.4f, 0.08f) }, dark, new Vector3(-1.32f, 1.1f, z)));
        }

        _squash.AddChild(Part(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.35f }, Toon.Material(new Color(0.6f, 0.62f, 0.68f), 0.3f), new Vector3(-1.45f, 0.55f, 0.42f), new Vector3(0, 0, 90)));

        // Stickers on both doors.
        if (look.Sticker != StickerKind.None)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                Node3D sticker = CarParts.Sticker(look.Sticker, number);
                sticker.Position = new Vector3(-0.22f, 0.8f, side * 0.855f);
                sticker.RotationDegrees = new Vector3(0, side > 0 ? 0 : 180, 0);
                sticker.Scale = Vector3.One * 0.78f;
                _squash.AddChild(sticker);
            }
        }

        // Head- and tail-lights, lit only at night (SetNight).
        _lamps = new Node3D { Name = "Lamps", Visible = false };
        _squash.AddChild(_lamps);
        var headGlow = Toon.Glow(new Color(1f, 0.95f, 0.75f), 3f);
        var tailGlow = Toon.Glow(new Color(1f, 0.15f, 0.1f), 3f);
        foreach (float z in new[] { -0.5f, 0.5f })
        {
            _lamps.AddChild(Part(new SphereMesh { Radius = 0.13f, Height = 0.26f }, headGlow, new Vector3(1.3f, 0.72f, z)));
            _lamps.AddChild(Part(new SphereMesh { Radius = 0.1f, Height = 0.2f }, tailGlow, new Vector3(-1.42f, 0.78f, z * 0.85f)));
        }

        _lamps.AddChild(new SpotLight3D
        {
            Position = new Vector3(1.45f, 0.9f, 0),
            RotationDegrees = new Vector3(-9, -90, 0),
            LightColor = new Color(1f, 0.93f, 0.75f),
            // Kept below the glow threshold on the road: brighter made the bloom show as blocks.
            LightEnergy = 1.6f,
            SpotRange = 26f,
            SpotAngle = 32f,
            SpotAttenuation = 1.2f,
            SpotAngleAttenuation = 0.6f,
            ShadowEnabled = false,
        });

        _hatNode = CarHats.Build(hat, color, out _propeller);
        if (_hatNode != null) _squash.AddChild(_hatNode);

        // Face.
        var eyes = new List<Node3D>();
        var pupils = new List<Node3D>();
        var brows = new List<Node3D>();
        foreach (float z in new[] { -0.34f, 0.34f })
        {
            var eye = new Node3D { Position = new Vector3(0.98f, 1.02f, z) };
            eye.AddChild(Part(new SphereMesh { Radius = 0.27f, Height = 0.54f }, white, Vector3.Zero, scale: new Vector3(0.7f, 1f, 1f)));
            var pupil = new Node3D();
            pupil.AddChild(Part(new SphereMesh { Radius = 0.13f, Height = 0.26f }, dark, new Vector3(0.15f, 0, 0), scale: new Vector3(0.6f, 1f, 1f)));
            eye.AddChild(pupil);
            _squash.AddChild(eye);
            eyes.Add(eye);
            pupils.Add(pupil);

            var brow = new Node3D { Position = new Vector3(1.0f, 1.33f, z) };
            brow.AddChild(Part(new BoxMesh { Size = new Vector3(0.1f, 0.08f, 0.34f) }, dark, Vector3.Zero));
            _squash.AddChild(brow);
            brows.Add(brow);
        }

        _eyes = eyes.ToArray();
        _pupils = pupils.ToArray();
        _brows = brows.ToArray();

        _mouth = new Node3D { Position = new Vector3(1.38f, 0.64f, 0) };
        _mouth.AddChild(Part(new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.25f, Height = 0.06f }, dark, Vector3.Zero, new Vector3(0, 0, 90)));
        _mouth.AddChild(Part(new BoxMesh { Size = new Vector3(0.05f, 0.06f, 0.36f) }, white, new Vector3(0.03f, 0.06f, 0)));
        _squash.AddChild(_mouth);

        // Big wheels: the pivot steers, the spinner rolls.
        var fronts = new List<Node3D>();
        var spinners = new List<Node3D>();
        foreach ((float x, float z) in WheelSpots())
        {
            var pivot = new Node3D { Position = new Vector3(x, WheelRadius, z) };
            Node3D spinner = CarParts.WheelSpinner(look.Wheels, WheelRadius);
            pivot.AddChild(spinner);
            AddChild(pivot);
            spinners.Add(spinner);
            if (x > 0) fronts.Add(pivot);
        }

        _frontWheels = fronts.ToArray();
        _wheelSpinners = spinners.ToArray();

        // Cartoon stars circling a dizzy car.
        _stars = new Node3D { Name = "Stars", Position = new Vector3(0, 2.1f, 0), Visible = false };
        for (int i = 0; i < 4; i++)
        {
            float angle = i * Mathf.Tau / 4f;
            _stars.AddChild(new Label3D
            {
                Text = "★",
                FontSize = 96,
                OutlineSize = 18,
                PixelSize = 0.008f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Modulate = i % 2 == 0 ? UiTheme.Gold : Colors.White,
                OutlineModulate = UiTheme.Ink,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(Mathf.Cos(angle) * 0.95f, 0, Mathf.Sin(angle) * 0.95f),
            });
        }

        AddChild(_stars);

        _shield = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1.75f, Height = 2.6f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.55f, 0.9f, 1f, 0.22f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                RimEnabled = false,
            },
            Position = new Vector3(0, 0.8f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_shield);

        // Soap bubble (the gift): a shimmering ball round the car.
        _bubble = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 2.0f, Height = 4.0f, RadialSegments = 32, Rings = 16 },
            MaterialOverride = BubbleMaterial(),
            Position = new Vector3(0, 0.9f, 0),
            Scale = new Vector3(1.05f, 0.75f, 0.9f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_bubble);

        _smoke = Particles(40, 0.9f, new Color(1f, 1f, 1f, 0.85f), 0.35f, 0.75f, new Vector3(0, 1.2f, 0), sphere: true);
        _smoke.Position = new Vector3(-1.0f, 0.3f, 0);
        _smoke.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box;
        _smoke.EmissionBoxExtents = new Vector3(0.1f, 0.05f, 0.8f);
        _smoke.ScaleAmountCurve = GrowCurve();
        AddChild(_smoke);

        _sparks = Particles(40, 0.35f, Tier1Spark, 0.1f, 0.2f, new Vector3(0, -6f, 0), sphere: false);
        _sparks.Position = new Vector3(-1.0f, 0.15f, 0);
        _sparks.Direction = new Vector3(-1, 1, 0);
        _sparks.Spread = 50f;
        _sparks.InitialVelocityMin = 3f;
        _sparks.InitialVelocityMax = 7f;
        AddChild(_sparks);

        _flame = Particles(48, 0.28f, new Color(1f, 0.7f, 0.2f), 0.25f, 0.5f, Vector3.Zero, sphere: true, glow: true);
        _flame.Position = new Vector3(-1.62f, 0.55f, 0.42f);
        _flame.Direction = new Vector3(-1, 0, 0);
        _flame.Spread = 10f;
        _flame.InitialVelocityMin = 6f;
        _flame.InitialVelocityMax = 10f;
        _flame.ScaleAmountCurve = ShrinkCurve();
        var flameColors = new Gradient();
        flameColors.SetColor(0, new Color(1f, 0.95f, 0.5f));
        flameColors.SetColor(1, new Color(1f, 0.25f, 0.1f, 0f));
        _flame.ColorRamp = flameColors;
        AddChild(_flame);
    }

    /// <summary>Draws the car at an interpolated simulation state and runs its animations and effects.</summary>
    /// <summary>Puts the rotten egg on the roof instead of the hat (came last in the previous race), or takes it off.</summary>
    public void SetRottenEgg(bool on)
    {
        if (on == (_rottenEgg?.Visible ?? false)) return;
        if (on && _rottenEgg == null)
        {
            _rottenEgg = CarHats.BuildRottenEgg(out _stinkPuffs);
            _squash.AddChild(_rottenEgg);
        }

        if (_rottenEgg != null) _rottenEgg.Visible = on;
        if (_hatNode != null) _hatNode.Visible = !on;
    }

    /// <summary>Stink puffs drift up from the rotten egg, grow and fade, and start again.</summary>
    private void AnimateStink()
    {
        if (_rottenEgg is not { Visible: true }) return;
        for (int i = 0; i < _stinkPuffs.Length; i++)
        {
            float t = (_time * 0.6f + i / (float)_stinkPuffs.Length) % 1f;
            float a = i * 1.7f + _time * 1.3f;
            _stinkPuffs[i].Position = new Vector3(Mathf.Cos(a) * 0.35f, 0.7f + t * 1.1f, Mathf.Sin(a) * 0.35f);
            _stinkPuffs[i].Scale = Vector3.One * (0.6f + t * 1.2f) * (1f - t * 0.8f);
        }
    }

    public void UpdateFrom(in CarState s, float steer, CarParams p, float delta)
    {
        if (_height > 0.4f && s.Height <= 0f) _stretchVelocity -= 4f;
        _height = s.Height;
        Position = s.Position.ToGodot(s.Ground + _hop + _height);
        Rotation = new Vector3(0, Convert.HeadingToYaw(s.Heading), 0);
        UpdateSlope(s, delta);
        if (_nameLabel != null)
        {
            // From behind or the driver's seat a car can be right in front of the camera: shrink its name as it
            // comes closer, so it keeps about the same size on screen instead of filling it.
            float near = NameCamera is { } eye ? Mathf.Clamp((GlobalPosition.DistanceTo(eye) - 2f) / 16f, 0.15f, 1f) : 1f;
            _nameLabel.Scale = Vector3.One * (LabelScale * near);
        }

        Vector3 velocity = s.Velocity.ToGodot();
        float speed = s.ForwardSpeed;
        float accel = (speed - _lastSpeed) / Mathf.Max(delta, 1e-3f);
        _lastSpeed = speed;
        Speed = s.Velocity.Length();
        Drifting = s.Drifting;
        Boosting = s.BoostTime > 0f;
        Skidding = s.Drifting || s.SkidTime > 0f || s.SpinTime > 0f || Mathf.Abs(s.SideSlip) > 4.5f;
        _time += delta;

        DetectKnock(s);
        DetectImpact(velocity, delta);
        AnimateDizzy(s, delta);
        AnimateStink();
        AnimateGifts(s, delta);

        // Lean out of corners, squat under acceleration, dive under braking.
        float blend = 1f - Mathf.Exp(-10f * delta);
        _roll = Mathf.Lerp(_roll, Mathf.Clamp(s.YawRate * Mathf.Abs(speed) * 0.007f, -0.16f, 0.16f), blend);
        _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(accel * 0.0025f, -0.08f, 0.08f), blend);
        _tilt.Rotation = new Vector3(_roll + _wallRoll, 0, _pitch + _slope);
        PlaceContactShadow();

        foreach (Node3D wheel in _frontWheels) wheel.Rotation = new Vector3(0, -steer * 0.45f, 0);
        _wheelAngle -= speed * delta / WheelRadius;
        foreach (Node3D spinner in _wheelSpinners) spinner.Rotation = new Vector3(0, 0, _wheelAngle);

        if (Boosting && _lastBoost <= 0f)
        {
            _stretchVelocity += 3.5f;
            BoostStarted?.Invoke(this);
        }

        _lastBoost = s.BoostTime;

        AnimateFace(steer, angry: Drifting || Boosting, happy: false, delta, dizzy: s.DizzyTime > 0f || s.SpinTime > 0f);
        AnimateSpring(delta);

        _smoke.Emitting = Skidding;
        _smoke.Color = DustColor;
        // A drift kicks up a bigger cloud than a slide.
        _smoke.ScaleAmountMax = Drifting ? 1.25f : 0.75f;

        // Stacked boosts burn bigger and longer.
        float stack = Mathf.Clamp((s.BoostTime - 0.7f) / 1.6f, 0f, 1f);
        _flame.ScaleAmountMin = 0.25f * (1f + stack);
        _flame.ScaleAmountMax = 0.5f * (1f + stack * 1.3f);
        _flame.InitialVelocityMax = 10f + stack * 7f;

        // Revving on the grid: a nervous little shake.
        _squash.Position = Revving && Speed < 1f ? new Vector3(_rng.NextSingle() - 0.5f, _rng.NextSingle(), _rng.NextSingle() - 0.5f) * 0.05f : Vector3.Zero;
        int tier = s.DriftTier(p);
        _sparks.Emitting = tier > 0;
        _sparks.Color = tier >= 2 ? Tier2Spark : Tier1Spark;
        _flame.Emitting = Boosting;
    }

    /// <summary>Shows the car standing still somewhere (podium, menu), bouncing happily.</summary>
    public void ShowAt(Vector3 position, float yaw, bool celebrate, float delta)
    {
        if (celebrate && _hop <= 0f && _rng.NextSingle() < delta * 1.2f) _hopVelocity = 5f + _rng.NextSingle() * 3f;
        AnimateSpring(delta);
        _height = 0f;
        Position = position + new Vector3(0, _hop, 0);
        Rotation = new Vector3(0, yaw, 0);
        _tilt.Rotation = Vector3.Zero;
        PlaceContactShadow();
        _size = 1f;
        Scale = Vector3.One;
        if (_magnet != null) _magnet.Visible = false;
        if (_ink != null) _ink.Visible = false;
        _stars.Visible = false;
        _shield.Visible = false;
        _bubble.Visible = false;
        if (_propeller != null) _propeller.RotateY(delta * 6f);
        AnimateFace(0f, angry: false, happy: celebrate, delta, dizzy: false);
        _smoke.Emitting = false;
        _sparks.Emitting = false;
        _flame.Emitting = false;
        _hasLast = false;
    }

    private void DetectImpact(Vector3 velocity, float delta)
    {
        _impactCooldown -= delta;
        if (_hasLast && delta > 0f)
        {
            float change = (velocity - _lastVelocity).Length();
            if (change / delta > 140f && change > 2.2f && _impactCooldown <= 0f)
            {
                _impactCooldown = 0.3f;
                float strength = Mathf.Clamp(change * 1.6f, 3f, 20f);
                _stretchVelocity -= strength * 0.35f;
                _hopVelocity = Mathf.Max(_hopVelocity, strength * 0.25f);
                _surprise = 0.7f;
                Impact?.Invoke(GlobalPosition + new Vector3(0, 1.2f, 0), strength, HitKind.None);
            }
        }

        _lastVelocity = velocity;
        _hasLast = true;
    }

    /// <summary>Picks up the start of a classified knock (skid, spin, PIT, head-on, wall slam) from the car's state.</summary>
    private void DetectKnock(in CarState s)
    {
        bool spinning = s.SpinTime > 0f;
        bool skidding = s.SkidTime > 0f;
        HitKind kind = HitKind.None;
        float strength = 0f;

        if (spinning && !_wasSpinning)
        {
            kind = s.LastHit == HitKind.Pit ? HitKind.Pit : HitKind.Spin;
            strength = 12f;
        }
        else if (s.DizzyTime > 0f && _lastDizzy <= 0f && s.LastHit is HitKind.HeadOn or HitKind.WallSlam)
        {
            kind = s.LastHit;
            strength = 14f;
        }
        else if (skidding && !_wasSkidding && s.LastHit is HitKind.Bump or HitKind.RearPush)
        {
            kind = s.LastHit;
            strength = 6f;
        }

        _wasSpinning = spinning;
        _wasSkidding = skidding;
        _lastDizzy = s.DizzyTime;
        if (kind == HitKind.None) return;

        _impactCooldown = 0.4f;
        _surprise = 0.8f;
        _stretchVelocity -= strength * 0.3f;
        _hopVelocity = Mathf.Max(_hopVelocity, strength * 0.25f);
        Impact?.Invoke(GlobalPosition + new Vector3(0, 1.2f, 0), strength, kind);
    }

    /// <summary>Stars circle a dizzy car; a protected car blinks.</summary>
    private void AnimateDizzy(in CarState s, float delta)
    {
        bool dizzy = s.DizzyTime > 0f || s.SpinTime > 0f;
        _stars.Visible = dizzy;
        if (dizzy) _stars.RotateY(delta * 7f);
        _shield.Visible = s.ProtectedTime > 0f;
        if (_shield.Visible) _shield.Scale = Vector3.One * (1f + 0.05f * Mathf.Sin(_time * 10f));

        // The bubble wobbles, and blinks in its last two seconds (remote cars only know it is there).
        bool bubble = s.BubbleTime > 0f && (s.BubbleTime > 2f || s.BubbleTime < 0.15f || Mathf.Sin(_time * 25f) > -0.3f);
        _bubble.Visible = bubble;
        if (bubble)
        {
            float w = Mathf.Sin(_time * 7f) * 0.04f;
            _bubble.Scale = new Vector3(1.05f + w, 0.75f - w, 0.9f + w * 0.5f);
        }

        if (_propeller != null) _propeller.RotateY(delta * (4f + Speed * 1.2f));
    }

    private float _size = 1f;
    private Node3D? _magnet;
    private Node3D? _ink;

    private Node3D? _nameLabel;

    /// <summary>Hides the name over the car (the player's own, when the camera is right behind it in a tunnel).</summary>
    /// <summary>Name labels are made to be read from high above; from behind or the driver's seat they are much closer, so smaller.</summary>
    public static float LabelScale = 1f;

    /// <summary>Where the camera is when it is low (from behind, driver's view), so near names can shrink; null from above.</summary>
    public static Vector3? NameCamera;

    public void SetNameVisible(bool visible)
    {
        if (_nameLabel != null) _nameLabel.Visible = visible;
    }

    private float _slope;
    private float _wallRoll;
    private float _lastGround;
    private Vector2 _lastFlat;

    /// <summary>Nose up going up an overpass ramp, down coming off it; leaning on a tunnel's round wall.</summary>
    private void UpdateSlope(in CarState s, float delta)
    {
        var flat = new Vector2(s.Position.X, s.Position.Y);
        float moved = flat.DistanceTo(_lastFlat);
        float target = moved > 0.02f && moved < 5f ? Mathf.Atan2(s.Ground - _lastGround, moved) : _slope;
        float blend = 1f - Mathf.Exp(-12f * delta);
        _slope = Mathf.Lerp(_slope, Mathf.Clamp(target, -0.5f, 0.5f), blend);
        _wallRoll = Mathf.Lerp(_wallRoll, -s.WallRide * 0.6f, blend);
        _lastGround = s.Ground;
        _lastFlat = flat;
    }

    /// <summary>The horn: the car bounces on its springs.</summary>
    public void Honk()
    {
        _stretchVelocity += 2.8f;
        _surprise = 0.3f;
    }

    /// <summary>
    /// Gifts that show on the car: shrunk by a shrink ray (smoothly, with a wobble on the way), a red magnet on
    /// the nose while it pulls, and ink splashed over the eyes.
    /// </summary>
    private void AnimateGifts(in CarState s, float delta)
    {
        float target = s.ShrinkTime > 0f ? 0.55f : 1f;
        _size = Mathf.Lerp(_size, target, 1f - Mathf.Exp(-6f * delta));
        float wobble = Mathf.Abs(_size - target) > 0.02f ? Mathf.Sin(_time * 40f) * 0.04f : 0f;
        Scale = Vector3.One * (_size + wobble);

        if (s.MagnetTime > 0f && _magnet == null)
        {
            _magnet = BuildMagnet();
            _squash.AddChild(_magnet);
        }

        if (_magnet != null)
        {
            _magnet.Visible = s.MagnetTime > 0f;
            if (_magnet.Visible) _magnet.Position = new Vector3(1.75f + Mathf.Sin(_time * 30f) * 0.04f, 1.0f, 0);
        }

        if (s.InkTime > 0f && _ink == null)
        {
            _ink = BuildInkSplat();
            _squash.AddChild(_ink);
        }

        if (_ink != null) _ink.Visible = s.InkTime > 0f;
    }

    /// <summary>A red horseshoe magnet with silver tips, pointing forwards.</summary>
    private static Node3D BuildMagnet()
    {
        var root = new Node3D { Name = "Magnet" };
        var red = Toon.Paint(new Color(0.9f, 0.15f, 0.2f));
        var silver = Toon.Material(new Color(0.85f, 0.87f, 0.92f), 0.3f);
        root.AddChild(Part(new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.42f }, red, new Vector3(-0.1f, 0, 0), new Vector3(90, 0, 0)));
        foreach (float z in new[] { -0.32f, 0.32f })
        {
            root.AddChild(Part(new BoxMesh { Size = new Vector3(0.4f, 0.2f, 0.2f) }, red, new Vector3(0.12f, 0, z)));
            root.AddChild(Part(new BoxMesh { Size = new Vector3(0.16f, 0.21f, 0.21f) }, silver, new Vector3(0.38f, 0, z)));
        }

        // Only the front half of the ring shows; hide the back half inside the bonnet.
        return root;
    }

    /// <summary>Dark ink splashed over the car's eyes, with a couple of drips.</summary>
    private static Node3D BuildInkSplat()
    {
        var root = new Node3D { Name = "Ink" };
        var ink = Toon.Material(new Color(0.07f, 0.05f, 0.14f), 0.2f);
        root.AddChild(Part(new SphereMesh { Radius = 0.5f, Height = 1f }, ink, new Vector3(1.08f, 1.04f, 0), scale: new Vector3(0.3f, 0.75f, 1.6f)));
        root.AddChild(Part(new SphereMesh { Radius = 0.18f, Height = 0.36f }, ink, new Vector3(1.2f, 0.72f, 0.3f), scale: new Vector3(0.6f, 1.4f, 0.8f)));
        root.AddChild(Part(new SphereMesh { Radius = 0.14f, Height = 0.28f }, ink, new Vector3(1.22f, 0.78f, -0.45f), scale: new Vector3(0.6f, 1.6f, 0.8f)));
        root.AddChild(Part(new SphereMesh { Radius = 0.22f, Height = 0.44f }, ink, new Vector3(0.6f, 1.32f, 0.2f), scale: new Vector3(1.2f, 0.4f, 1f)));
        return root;
    }

    private static ShaderMaterial BubbleMaterial()
    {
        var shader = new Shader
        {
            Code = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back;
uniform float time_scale = 0.6;
void fragment() {
    float rim = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    float swirl = sin(rim * 9.0 + TIME * time_scale * 3.0 + UV.x * 12.0) * 0.5 + 0.5;
    vec3 a = vec3(0.55, 0.9, 1.0);
    vec3 b = vec3(1.0, 0.6, 0.95);
    vec3 c = vec3(1.0, 0.95, 0.55);
    vec3 col = mix(mix(a, b, swirl), c, smoothstep(0.6, 1.0, sin(UV.y * 20.0 + TIME) * 0.5 + 0.5) * 0.4);
    float glint = smoothstep(0.92, 1.0, dot(NORMAL, normalize(vec3(-0.4, 0.6, 0.7))));
    ALBEDO = col + glint;
    ALPHA = clamp(0.08 + pow(rim, 2.2) * 0.75 + glint * 0.6, 0.0, 0.9);
}
",
        };
        return new ShaderMaterial { Shader = shader };
    }

    private void AnimateSpring(float delta)
    {
        // Squash and stretch on a damped spring.
        _stretchVelocity += (-60f * _stretch - 7f * _stretchVelocity) * delta;
        _stretch = Mathf.Clamp(_stretch + _stretchVelocity * delta, -0.35f, 0.35f);
        _squash.Scale = new Vector3(1f + _stretch, 1f - _stretch * 0.7f, 1f - _stretch * 0.35f);

        // Little hops (impacts, celebrations).
        _hopVelocity -= 30f * delta;
        _hop = Mathf.Max(0f, _hop + _hopVelocity * delta);
        if (_hop <= 0f && _hopVelocity < 0f)
        {
            if (_hopVelocity < -4f) _stretchVelocity -= 1.5f;
            _hopVelocity = 0f;
        }
    }

    private void AnimateFace(float steer, bool angry, bool happy, float delta, bool dizzy)
    {
        _surprise = Mathf.Max(0f, _surprise - delta);

        // Blink every few seconds.
        _blinkTimer -= delta;
        float eyeOpen = _blinkTimer < 0.12f ? 0.15f : 1f;
        if (_blinkTimer <= 0f) _blinkTimer = 2f + _rng.NextSingle() * 3f;
        if (_surprise > 0f) eyeOpen = 1.25f;
        foreach (Node3D eye in _eyes) eye.Scale = new Vector3(1f, eyeOpen, 1f);

        // Look where we're steering; roll the eyes round when dizzy.
        for (int i = 0; i < _pupils.Length; i++)
        {
            _pupils[i].Position = dizzy
                ? new Vector3(0, Mathf.Sin(_time * 14f + i * Mathf.Pi) * 0.07f, Mathf.Cos(_time * 14f + i * Mathf.Pi) * 0.07f)
                : new Vector3(0, happy ? 0.04f : 0f, Mathf.Clamp(steer, -1f, 1f) * 0.08f);
        }

        // Eyebrows: inner ends down when determined, both up when surprised or happy.
        for (int i = 0; i < _brows.Length; i++)
        {
            float side = i == 0 ? -1f : 1f;
            float angle = angry ? 0.45f * side : 0f;
            float lift = _surprise > 0f || happy ? 0.12f : 0f;
            _brows[i].Position = _brows[i].Position with { Y = 1.33f + lift };
            _brows[i].Rotation = new Vector3(angle, 0, 0);
        }

        // Mouth: a wide grin, an "O" of surprise, or a big happy smile.
        _mouth.Scale = _surprise > 0f
            ? new Vector3(1f, 1.4f, 0.7f)
            : happy ? new Vector3(1f, 0.75f, 1.35f) : new Vector3(1f, 0.45f, 1.1f);
    }

    private static (float X, float Z)[] WheelSpots() => [(0.92f, 0.8f), (0.92f, -0.8f), (-0.92f, 0.8f), (-0.92f, -0.8f)];

    private static MeshInstance3D Part(Mesh mesh, Material material, Vector3 position, Vector3? rotationDegrees = null, Vector3? scale = null) => new()
    {
        Mesh = mesh,
        MaterialOverride = material,
        Position = position,
        RotationDegrees = rotationDegrees ?? Vector3.Zero,
        Scale = scale ?? Vector3.One,
    };

    private static Curve GrowCurve()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 0.4f));
        curve.AddPoint(new Vector2(0.3f, 1f));
        curve.AddPoint(new Vector2(1f, 1.5f));
        return curve;
    }

    private static Curve ShrinkCurve()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0f, 1f));
        curve.AddPoint(new Vector2(1f, 0.2f));
        return curve;
    }

    /// <summary>
    /// A soft dark oval on the ground under the car. The sun's hard shadow falls off to one side; this one
    /// stays right underneath so the car sits on the road instead of floating over it.
    /// </summary>
    private static MeshInstance3D ContactShadow() => new()
    {
        Name = "ContactShadow",
        Mesh = new PlaneMesh { Size = new Vector2(4.3f, 3.0f) },
        MaterialOverride = new ShaderMaterial { Shader = ContactShadowShader },
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private static readonly Shader ContactShadowShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, blend_mix, depth_draw_never, shadows_disabled, fog_disabled;

            uniform vec4 tint : source_color = vec4(0.14, 0.08, 0.28, 0.7);

            void fragment() {
                float d = length(UV * 2.0 - 1.0);
                ALBEDO = tint.rgb;
                ALPHA = tint.a * (1.0 - smoothstep(0.45, 1.0, d));
            }
            """,
    };

    /// <summary>Keeps the contact shadow on the ground while the car hops, shrinking it as the car rises.</summary>
    private void PlaceContactShadow()
    {
        // Sinking into the food (negative height): no shadow on top of the sauce.
        _contactShadow.Visible = _height > -0.05f;
        float lift = Mathf.Max(0f, _hop + _height);
        float shrink = 1f / (1f + lift * 0.35f);
        _contactShadow.Position = new Vector3(0, 0.065f - lift, 0);
        _contactShadow.Scale = new Vector3(shrink, 1f, shrink);
    }

    private static CpuParticles3D Particles(int amount, float lifetime, Color color, float minScale, float maxScale, Vector3 gravity, bool sphere, bool glow = false)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = glow ? BaseMaterial3D.ShadingModeEnum.Unshaded : BaseMaterial3D.ShadingModeEnum.PerPixel,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            BillboardMode = sphere ? BaseMaterial3D.BillboardModeEnum.Disabled : BaseMaterial3D.BillboardModeEnum.Particles,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = glow,
            Emission = color,
            EmissionEnergyMultiplier = glow ? 2f : 0f,
        };

        var fade = new Gradient();
        fade.SetColor(0, Colors.White);
        fade.SetColor(1, new Color(1, 1, 1, 0));

        return new CpuParticles3D
        {
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Emitting = false,
            Amount = amount,
            Lifetime = lifetime,
            LocalCoords = false,
            Mesh = sphere
                ? new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6, Material = material }
                : new QuadMesh { Size = Vector2.One, Material = material },
            Color = color,
            ColorRamp = fade,
            ScaleAmountMin = minScale,
            ScaleAmountMax = maxScale,
            Gravity = gravity,
            Spread = 25f,
            InitialVelocityMin = 0.5f,
            InitialVelocityMax = 1.5f,
        };
    }
}

/// <summary>What a car's tyres roll on, for its rolling sound.</summary>
public enum RoadSound
{
    Road,

    /// <summary>A bridge or the overpass deck: hollow, clattering.</summary>
    Deck,

    /// <summary>Butter, soap or yolk: squelchy.</summary>
    Slick,

    /// <summary>Syrup: sticky.</summary>
    Sticky,

    /// <summary>The digger's sand heap.</summary>
    Sand,

    /// <summary>Inside a tunnel: the engine echoes.</summary>
    Tunnel,

    /// <summary>Wet road: in the water channel or under the shower.</summary>
    Water,
}
