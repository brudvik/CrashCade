using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// "Sandkassa": the race furniture on sand, inside a big wooden sandbox frame, with buckets, spades, rakes, sand
/// moulds, toy trucks, sand castles, shells and pebbles around the track. All built from primitives.
/// </summary>
public partial class Playroom
{
    private static readonly Color[] BucketColors =
    [
        new(0.95f, 0.3f, 0.25f),
        new(0.25f, 0.55f, 0.95f),
        new(1f, 0.8f, 0.2f),
        new(0.35f, 0.8f, 0.35f),
        new(1f, 0.5f, 0.7f),
    ];

    private static readonly Color SandColor = new(0.93f, 0.8f, 0.55f);

    /// <summary>Sand inside the sandbox frame; the lawn of the garden lies round it (<see cref="Garden"/>).</summary>
    private MeshInstance3D SandFloor() => new()
    {
        Name = "Floor",
        Mesh = new PlaneMesh { Size = new Vector2(_analysis.Size.X + 116f, _analysis.Size.Y + 116f) },
        MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = SandShader } },
        Position = _analysis.Center.ToGodot(-0.03f),
    };

    /// <summary>The wooden frame of the sandbox: four thick planks round the track with corner seats.</summary>
    private Node3D SandboxFrame()
    {
        var root = new Node3D { Name = "SandboxFrame" };
        Vector2 size = new(_analysis.Size.X + 110f, _analysis.Size.Y + 110f);
        Vector3 c = _analysis.Center.ToGodot();
        var wood = Toon.Material(new Color(0.72f, 0.5f, 0.3f), 0.9f);
        var light = Toon.Material(new Color(0.82f, 0.6f, 0.38f), 0.9f);
        const float height = 4f;
        const float thick = 3f;
        foreach (float side in new[] { -1f, 1f })
        {
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(size.X + thick, height, thick) }, wood, c + new Vector3(0, height / 2f, side * size.Y / 2f)));
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(thick, height, size.Y + thick) }, wood, c + new Vector3(side * size.X / 2f, height / 2f, 0)));
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(size.X + thick + 1f, 0.5f, thick + 1.5f) }, light, c + new Vector3(0, height + 0.25f, side * size.Y / 2f)));
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(thick + 1.5f, 0.5f, size.Y + thick + 1f) }, light, c + new Vector3(side * size.X / 2f, height + 0.25f, 0)));
        }

        // Triangular seats in the corners.
        foreach (float x in new[] { -1f, 1f })
        {
            foreach (float z in new[] { -1f, 1f })
            {
                var seat = Mesh(new PrismMesh { Size = new Vector3(14f, 0.6f, 14f), LeftToRight = 0f }, light, c + new Vector3(x * (size.X / 2f - 5f), height + 0.3f, z * (size.Y / 2f - 5f)));
                seat.RotationDegrees = new Vector3(90, x * z > 0 ? 0 : 90, 0);
                root.AddChild(seat);
            }
        }

        return root;
    }

    private void ScatterSandbox(Track track)
    {
        var root = new Node3D { Name = "Sandbox" };
        AddChild(root);

        PlaceToy(root, track, () => ToyTruck(2.2f), 12f, 8, near: false);
        PlaceToy(root, track, () => BigCastle(), 14f, 10, near: false);
        PlaceToy(root, track, () => Bucket(2.2f), 6f, 8, near: false);
        PlaceToy(root, track, Spade, 7f, 6, near: true);
        PlaceToy(root, track, Rake, 7f, 6, near: true);

        for (int i = 0; i < 120; i++)
        {
            int kind = _rng.Next(10);
            (Func<Node3D> make, float radius) = kind switch
            {
                0 or 1 => ((Func<Node3D>)(() => Bucket(0.9f + _rng.NextSingle() * 0.6f)), 3f),
                2 => (Spade, 5f),
                3 => (() => Mould(), 3f),
                4 => (() => ToyTruck(0.9f + _rng.NextSingle() * 0.4f), 5f),
                5 => (Shell, 2f),
                6 or 7 => (Pebbles, 2.5f),
                8 => (() => SmallCastle(), 3.5f),
                _ => (Starfish, 2.5f),
            };
            PlaceToy(root, track, make, radius, 6, near: true);
        }
    }

    /// <summary>A sand bucket with a handle, open side up (sometimes tipped over).</summary>
    private Node3D Bucket(float scale)
    {
        var root = new Node3D { Scale = Vector3.One * scale };
        Color color = BucketColors[_rng.Next(BucketColors.Length)];
        var plastic = Toon.Paint(color);
        bool tipped = _rng.NextSingle() < 0.3f;
        var body = new Node3D { Position = new Vector3(0, tipped ? 1.1f : 0, 0), RotationDegrees = tipped ? new Vector3(90, 0, 0) : Vector3.Zero };
        root.AddChild(body);
        body.AddChild(Mesh(new CylinderMesh { TopRadius = 1.3f, BottomRadius = 1f, Height = 2.2f }, plastic, new Vector3(0, 1.1f, 0)));
        body.AddChild(Mesh(new CylinderMesh { TopRadius = 1.15f, BottomRadius = 1.15f, Height = 0.05f }, Toon.Material(SandColor.Darkened(0.1f), 1f), new Vector3(0, 2.18f, 0)));
        body.AddChild(Mesh(new TorusMesh { InnerRadius = 1.25f, OuterRadius = 1.4f }, Toon.Paint(color.Darkened(0.15f)), new Vector3(0, 2.2f, 0)));
        var handle = Mesh(new TorusMesh { InnerRadius = 1.2f, OuterRadius = 1.3f }, Toon.Material(color.Lightened(0.3f), 0.3f), new Vector3(0, 2.2f, 0));
        handle.RotationDegrees = new Vector3(90, 0, 0);
        handle.Scale = new Vector3(1f, 1f, 0.9f);
        body.AddChild(handle);
        return root;
    }

    private Node3D Spade()
    {
        var root = new Node3D();
        Color color = BucketColors[_rng.Next(BucketColors.Length)];
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 5f }, Toon.Paint(color), new Vector3(0, 0.25f, 0), new Vector3(0, 0, 90)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(2f, 0.15f, 1.6f) }, Toon.Paint(color.Darkened(0.1f)), new Vector3(3.3f, 0.1f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.3f, 0.3f, 1f) }, Toon.Paint(color.Lightened(0.2f)), new Vector3(-2.5f, 0.25f, 0)));
        return root;
    }

    private Node3D Rake()
    {
        var root = new Node3D();
        Color color = BucketColors[_rng.Next(BucketColors.Length)];
        var plastic = Toon.Paint(color);
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.16f, Height = 5.5f }, plastic, new Vector3(0, 0.2f, 0), new Vector3(0, 0, 90)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.3f, 0.25f, 2.4f) }, plastic, new Vector3(2.8f, 0.2f, 0)));
        for (float z = -1f; z <= 1.01f; z += 0.4f)
        {
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.6f, 0.12f, 0.12f) }, plastic, new Vector3(3.2f, 0.1f, z)));
        }

        return root;
    }

    /// <summary>A sand mould: a little star or fish shape filled with sand, and the sand shape next to it.</summary>
    private Node3D Mould()
    {
        var root = new Node3D();
        Color color = BucketColors[_rng.Next(BucketColors.Length)];
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1f, BottomRadius = 0.8f, Height = 0.6f, RadialSegments = 5 }, Toon.Paint(color), new Vector3(0, 0.3f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.85f, Height = 0.55f, RadialSegments = 5 }, Toon.Material(SandColor, 1f), new Vector3(2f, 0.27f, 0.3f)));
        return root;
    }

    /// <summary>A chunky toy dump truck.</summary>
    private Node3D ToyTruck(float scale)
    {
        var root = new Node3D { Scale = Vector3.One * scale };
        Color color = BucketColors[_rng.Next(BucketColors.Length)];
        var dark = Toon.Material(new Color(0.15f, 0.14f, 0.18f), 0.9f);
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(5f, 0.8f, 2.4f) }, Toon.Paint(color.Darkened(0.2f)), new Vector3(0, 1.1f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.6f, 1.6f, 2.2f) }, Toon.Paint(color), new Vector3(1.8f, 2.2f, 0)));
        var tipper = Mesh(new BoxMesh { Size = new Vector3(3f, 1.4f, 2.4f) }, Toon.Paint(BucketColors[(_rng.Next(4) + 1) % BucketColors.Length]), new Vector3(-0.9f, 2.2f, 0));
        tipper.RotationDegrees = new Vector3(0, 0, _rng.NextSingle() < 0.4f ? 25f : 0f);
        root.AddChild(tipper);
        foreach (float x in new[] { -1.6f, 1.6f })
        {
            foreach (float z in new[] { -1.25f, 1.25f })
            {
                root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.7f, Height = 0.5f }, dark, new Vector3(x, 0.7f, z), new Vector3(90, 0, 0)));
            }
        }

        return root;
    }

    /// <summary>A big sand castle built by the children: walls, towers and a moat ring.</summary>
    private Node3D BigCastle()
    {
        var root = new Node3D();
        var sand = Toon.Material(SandColor, 1f);
        var dark = Toon.Material(SandColor.Darkened(0.18f), 1f);
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(10f, 3f, 10f) }, sand, new Vector3(0, 1.5f, 0)));
        foreach (float x in new[] { -1f, 1f })
        {
            foreach (float z in new[] { -1f, 1f })
            {
                root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.6f, BottomRadius = 1.9f, Height = 5.5f }, sand, new Vector3(x * 5f, 2.75f, z * 5f)));
                root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.05f, BottomRadius = 1.9f, Height = 2f }, dark, new Vector3(x * 5f, 6.5f, z * 5f)));
            }
        }

        root.AddChild(Mesh(new CylinderMesh { TopRadius = 2.4f, BottomRadius = 2.8f, Height = 5f }, sand, new Vector3(0, 5.5f, 0)));
        root.AddChild(Mesh(new TorusMesh { InnerRadius = 8.5f, OuterRadius = 9.8f }, Toon.Material(new Color(0.4f, 0.65f, 0.85f), 0.2f), new Vector3(0, 0.05f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(1f, 0.6f, 0.05f) }, Toon.Paint(BucketColors[_rng.Next(BucketColors.Length)]), new Vector3(0.5f, 9.3f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 2f }, Toon.Material(new Color(0.5f, 0.35f, 0.2f)), new Vector3(0, 8.9f, 0)));
        return root;
    }

    private Node3D SmallCastle()
    {
        var root = new Node3D();
        var sand = Toon.Material(SandColor.Darkened(0.05f), 1f);
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.9f, BottomRadius = 1.3f, Height = 1.6f }, sand, new Vector3(0, 0.8f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.05f, BottomRadius = 1f, Height = 1f }, Toon.Material(SandColor.Darkened(0.18f), 1f), new Vector3(0, 2.1f, 0)));
        return root;
    }

    private Node3D Shell()
    {
        var root = new Node3D();
        var shell = Mesh(new SphereMesh { Radius = 0.9f, Height = 0.9f, IsHemisphere = true, RadialSegments = 10 }, Toon.Material(new Color(1f, 0.85f, 0.78f), 0.4f), Vector3.Zero);
        shell.Scale = new Vector3(1f, 0.6f, 1.1f);
        root.AddChild(shell);
        return root;
    }

    private Node3D Pebbles()
    {
        var root = new Node3D();
        for (int i = 0; i < 4; i++)
        {
            float r = 0.3f + _rng.NextSingle() * 0.35f;
            var pebble = Mesh(new SphereMesh { Radius = r, Height = r * 2f }, Toon.Material(new Color(0.6f + _rng.NextSingle() * 0.2f, 0.58f, 0.55f), 0.9f), new Vector3((_rng.NextSingle() - 0.5f) * 2f, r * 0.6f, (_rng.NextSingle() - 0.5f) * 2f));
            pebble.Scale = new Vector3(1.2f, 0.7f, 1f);
            root.AddChild(pebble);
        }

        return root;
    }

    private Node3D Starfish()
    {
        var root = new Node3D();
        var orange = Toon.Paint(new Color(1f, 0.55f, 0.25f));
        for (int i = 0; i < 5; i++)
        {
            var arm = Mesh(new CapsuleMesh { Radius = 0.25f, Height = 1.6f }, orange, Vector3.Zero);
            arm.RotationDegrees = new Vector3(90, i * 72f, 0);
            arm.Position = new Vector3(MathF.Cos(i * 72f * MathF.PI / 180f) * 0.55f, 0.2f, -MathF.Sin(i * 72f * MathF.PI / 180f) * 0.55f);
            root.AddChild(arm);
        }

        return root;
    }

    /// <summary>Warm sand with soft ripples, a few darker damp patches and fine grains.</summary>
    private const string SandShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }

        void fragment() {
            vec2 p = world_pos.xz;
            vec3 sand = vec3(0.94, 0.81, 0.56);
            vec3 damp = vec3(0.82, 0.66, 0.42);
            float ripple = sin(p.x * 0.35 + sin(p.y * 0.11) * 3.0) * 0.5 + 0.5;
            float patches = smoothstep(0.55, 0.8, sin(p.x * 0.031) * sin(p.y * 0.027) * 0.5 + 0.5);
            float grain = hash(floor(p * 6.0)) * 0.06;
            vec3 c = mix(sand, damp, patches * 0.6) * (0.95 + ripple * 0.05) - grain;
            ALBEDO = c;
            ROUGHNESS = 1.0;
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0));
        }
        """;
}
