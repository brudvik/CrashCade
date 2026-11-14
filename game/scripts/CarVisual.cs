using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Placeholder car built from primitives, plus the effects that sell the driving: body roll,
/// steering front wheels, drift smoke, drift sparks (colour = boost tier) and a boost flame.
/// Swap the meshes for real models later; the effect logic stays.
/// </summary>
public partial class CarVisual : Node3D
{
    private static readonly Color Tier1Spark = new(0.35f, 0.8f, 1f);
    private static readonly Color Tier2Spark = new(1f, 0.55f, 0.15f);

    private Node3D _body = null!;
    private Node3D[] _frontWheels = [];
    private CpuParticles3D _smoke = null!;
    private CpuParticles3D _sparks = null!;
    private CpuParticles3D _flame = null!;
    private float _roll;
    private float _pitch;
    private float _lastSpeed;

    public void Build(Color color, string name)
    {
        AddChild(new Label3D
        {
            Text = name,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 72,
            OutlineSize = 18,
            PixelSize = 0.01f,
            Modulate = color.Lightened(0.35f),
            OutlineModulate = new Color(0, 0, 0, 0.85f),
            Position = new Vector3(0, 2.6f, 0),
        });

        var paint = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.35f, Metallic = 0.1f };
        var dark = new StandardMaterial3D { AlbedoColor = new Color(0.1f, 0.1f, 0.12f), Roughness = 0.9f };
        var glass = new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.2f, 0.3f), Roughness = 0.1f, Metallic = 0.4f };
        var light = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.95f, 0.7f), EmissionEnabled = true, Emission = new Color(1f, 0.9f, 0.6f), EmissionEnergyMultiplier = 2f };

        _body = new Node3D { Name = "Body" };
        AddChild(_body);
        _body.AddChild(Box(new Vector3(2.6f, 0.5f, 1.4f), new Vector3(0, 0.55f, 0), paint));
        _body.AddChild(Box(new Vector3(1.2f, 0.45f, 1.15f), new Vector3(-0.2f, 1.0f, 0), glass));
        _body.AddChild(Box(new Vector3(0.25f, 0.12f, 1.5f), new Vector3(-1.25f, 0.95f, 0), paint)); // spoiler
        _body.AddChild(Box(new Vector3(0.05f, 0.12f, 0.3f), new Vector3(1.31f, 0.6f, 0.45f), light));
        _body.AddChild(Box(new Vector3(0.05f, 0.12f, 0.3f), new Vector3(1.31f, 0.6f, -0.45f), light));

        var wheels = new List<Node3D>();
        foreach ((float x, float z) in new[] { (0.85f, 0.72f), (0.85f, -0.72f), (-0.85f, 0.72f), (-0.85f, -0.72f) })
        {
            var pivot = new Node3D { Position = new Vector3(x, 0.38f, z) };
            pivot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.38f, BottomRadius = 0.38f, Height = 0.32f },
                MaterialOverride = dark,
                RotationDegrees = new Vector3(90, 0, 0),
            });
            AddChild(pivot);
            if (x > 0) wheels.Add(pivot);
        }

        _frontWheels = wheels.ToArray();

        _smoke = Particles(48, 0.9f, new Color(0.9f, 0.9f, 0.92f, 0.55f), 0.6f, 1.4f, new Vector3(0, 1.5f, 0));
        _smoke.Position = new Vector3(-1.1f, 0.2f, 0);
        _smoke.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box;
        _smoke.EmissionBoxExtents = new Vector3(0.1f, 0.05f, 0.8f);
        AddChild(_smoke);

        _sparks = Particles(40, 0.35f, Tier1Spark, 0.12f, 0.25f, new Vector3(0, -6f, 0));
        _sparks.Position = new Vector3(-1.0f, 0.15f, 0);
        _sparks.Direction = new Vector3(-1, 1, 0);
        _sparks.Spread = 50f;
        _sparks.InitialVelocityMin = 3f;
        _sparks.InitialVelocityMax = 7f;
        AddChild(_sparks);

        _flame = Particles(40, 0.25f, new Color(1f, 0.6f, 0.2f), 0.35f, 0.6f, Vector3.Zero);
        _flame.Position = new Vector3(-1.4f, 0.55f, 0);
        _flame.Direction = new Vector3(-1, 0, 0);
        _flame.Spread = 8f;
        _flame.InitialVelocityMin = 6f;
        _flame.InitialVelocityMax = 10f;
        AddChild(_flame);
    }

    /// <summary>Places the car at an already interpolated state and updates its effects.</summary>
    public void UpdateFrom(in CarState current, float steer, CarParams p, float delta)
    {
        Position = current.Position.ToGodot();
        Rotation = new Vector3(0, Convert.HeadingToYaw(current.Heading), 0);

        float speed = current.ForwardSpeed;
        float accel = (speed - _lastSpeed) / Mathf.Max(delta, 1e-3f);
        _lastSpeed = speed;

        // Lean out of corners, squat under acceleration, dive under braking.
        float targetRoll = Mathf.Clamp(current.YawRate * Mathf.Abs(speed) * 0.006f, -0.12f, 0.12f);
        float targetPitch = Mathf.Clamp(accel * 0.002f, -0.06f, 0.06f);
        float blend = 1f - Mathf.Exp(-10f * delta);
        _roll = Mathf.Lerp(_roll, targetRoll, blend);
        _pitch = Mathf.Lerp(_pitch, targetPitch, blend);
        _body.Rotation = new Vector3(_roll, 0, _pitch);

        foreach (Node3D wheel in _frontWheels)
        {
            wheel.Rotation = new Vector3(0, -steer * 0.45f, 0);
        }

        _smoke.Emitting = current.Drifting || Mathf.Abs(current.SideSlip) > 5f;

        int tier = current.DriftTier(p);
        _sparks.Emitting = tier > 0;
        _sparks.Color = tier >= 2 ? Tier2Spark : Tier1Spark;

        _flame.Emitting = current.BoostTime > 0f;
    }

    private static MeshInstance3D Box(Vector3 size, Vector3 position, Material material) => new()
    {
        Mesh = new BoxMesh { Size = size },
        MaterialOverride = material,
        Position = position,
    };

    private static CpuParticles3D Particles(int amount, float lifetime, Color color, float minScale, float maxScale, Vector3 gravity)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
        };

        var fade = new Gradient();
        fade.SetColor(0, Colors.White);
        fade.SetColor(1, new Color(1, 1, 1, 0));

        return new CpuParticles3D
        {
            Emitting = false,
            Amount = amount,
            Lifetime = lifetime,
            LocalCoords = false,
            Mesh = new QuadMesh { Size = Vector2.One, Material = material },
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
