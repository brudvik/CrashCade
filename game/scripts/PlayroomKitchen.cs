using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// "Kjøkkenet": the same race furniture as the playroom (gantry, bunting, podium, spectators) on a tiled
/// kitchen floor among giant food and kitchenware: fruit, mugs, plates, cutlery, jars, cheese, bread,
/// cupcakes, doughnuts, a teapot, a rolling pin and a saucepan. All built from primitives.
/// </summary>
public partial class Playroom
{
    private static readonly Vector3 KitchenPodium = new(20, 0, -18);

    private static readonly Color[] MugColors =
    [
        new(0.95f, 0.35f, 0.3f),
        new(0.3f, 0.6f, 0.95f),
        new(1f, 0.8f, 0.25f),
        new(0.45f, 0.82f, 0.5f),
        new(0.98f, 0.96f, 0.9f),
    ];

    private static MeshInstance3D KitchenFloor() => new()
    {
        Name = "Floor",
        Mesh = new PlaneMesh { Size = new Vector2(2400, 2400) },
        MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = TileShader } },
        Position = new Vector3(0, -0.03f, 20),
    };

    private void ScatterKitchen(Track track)
    {
        var root = new Node3D { Name = "Kitchenware" };
        AddChild(root);

        // Landmarks first, then lots of smaller things.
        PlaceToy(root, track, Teapot, 14f, 8, near: false);
        PlaceToy(root, track, RollingPin, 16f, 8, near: false);
        PlaceToy(root, track, Saucepan, 14f, 8, near: false);
        PlaceToy(root, track, Saucepan, 14f, 8, near: false);
        PlaceToy(root, track, () => Bread(9f), 8f, 6, near: true);

        for (int i = 0; i < 130; i++)
        {
            int kind = _rng.Next(14);
            (Func<Node3D> make, float radius) = kind switch
            {
                0 or 1 => ((Func<Node3D>)(() => Apple(1.6f + _rng.NextSingle() * 1.2f)), 3.5f),
                2 => (() => Orange(1.6f + _rng.NextSingle() * 1f), 3.5f),
                3 => (Banana, 5f),
                4 or 5 => (Mug, 3.5f),
                6 => (PlateStack, 4.5f),
                7 => (Cutlery, 6f),
                8 => (Jar, 3f),
                9 => (Cheese, 4f),
                10 => (Cupcake, 3f),
                11 => (Doughnut, 3.5f),
                12 => (Carrot, 5f),
                _ => (Shakers, 3f),
            };
            PlaceToy(root, track, make, radius, 6, near: true);
        }
    }

    private Node3D Apple(float r)
    {
        var root = new Node3D();
        Color skin = _rng.NextSingle() < 0.7f ? new Color(0.9f, 0.18f, 0.15f) : new Color(0.55f, 0.82f, 0.25f);
        root.AddChild(Mesh(new SphereMesh { Radius = r, Height = r * 1.8f }, Toon.Material(skin, 0.35f), new Vector3(0, r * 0.9f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.16f, Height = r * 0.6f }, Toon.Material(new Color(0.4f, 0.25f, 0.12f)), new Vector3(0, r * 1.9f, 0), new Vector3(0, 0, 12)));
        root.AddChild(Mesh(new SphereMesh { Radius = r * 0.35f, Height = r * 0.2f }, Toon.Material(new Color(0.3f, 0.7f, 0.25f)), new Vector3(r * 0.3f, r * 1.95f, 0), new Vector3(0, 0, -25)));
        return root;
    }

    private Node3D Orange(float r)
    {
        var root = new Node3D();
        root.AddChild(Mesh(new SphereMesh { Radius = r, Height = r * 2f }, Toon.Material(new Color(1f, 0.55f, 0.1f), 0.6f), new Vector3(0, r, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.25f, Height = 0.1f }, Toon.Material(new Color(0.3f, 0.55f, 0.2f)), new Vector3(0, r * 2f, 0)));
        return root;
    }

    private Node3D Banana()
    {
        var root = new Node3D();
        var yellow = Toon.Material(new Color(1f, 0.85f, 0.25f), 0.5f);
        var tip = Toon.Material(new Color(0.35f, 0.25f, 0.12f));
        const int pieces = 7;
        for (int i = 0; i < pieces; i++)
        {
            float t = i / (float)(pieces - 1) - 0.5f;
            float angle = t * 1.6f;
            var at = new Vector3(Mathf.Sin(angle) * 6f, 0.85f, Mathf.Cos(angle) * 6f - 6f);
            float thick = 0.85f * (1f - Mathf.Abs(t) * 0.8f);
            bool end = i == 0 || i == pieces - 1;
            root.AddChild(Mesh(new CapsuleMesh { Radius = thick, Height = 2.2f }, end ? tip : yellow, at, new Vector3(0, Mathf.RadToDeg(angle), 90)));
        }

        return root;
    }

    private Node3D Mug()
    {
        var root = new Node3D();
        Color color = MugColors[_rng.Next(MugColors.Length)];
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.5f, BottomRadius = 1.4f, Height = 3f }, Toon.Material(color, 0.3f), new Vector3(0, 1.5f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.3f, BottomRadius = 1.3f, Height = 0.05f }, Toon.Material(new Color(0.35f, 0.2f, 0.1f), 0.2f), new Vector3(0, 2.8f, 0)));
        root.AddChild(Mesh(new TorusMesh { InnerRadius = 0.55f, OuterRadius = 0.95f }, Toon.Material(color, 0.3f), new Vector3(1.6f, 1.6f, 0), new Vector3(90, 0, 0)));
        return root;
    }

    private Node3D PlateStack()
    {
        var root = new Node3D();
        int count = 1 + _rng.Next(5);
        var white = Toon.Material(new Color(0.97f, 0.97f, 0.94f), 0.2f);
        var rim = Toon.Material(new Color(0.3f, 0.5f, 0.9f), 0.3f);
        for (int i = 0; i < count; i++)
        {
            float y = 0.15f + i * 0.32f;
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 3.4f, BottomRadius = 2.6f, Height = 0.3f }, white, new Vector3(0, y, 0)));
            root.AddChild(Mesh(new TorusMesh { InnerRadius = 3.15f, OuterRadius = 3.4f }, rim, new Vector3(0, y + 0.15f, 0)));
        }

        return root;
    }

    private Node3D Cutlery()
    {
        var root = new Node3D();
        var steel = Toon.Material(new Color(0.78f, 0.8f, 0.86f), 0.15f);
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(7f, 0.25f, 0.7f) }, steel, new Vector3(-1.5f, 0.15f, 0)));
        if (_rng.NextSingle() < 0.5f)
        {
            // Fork: a head and four tines.
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.4f, 0.25f, 2f) }, steel, new Vector3(2.6f, 0.15f, 0)));
            for (int i = 0; i < 4; i++)
            {
                root.AddChild(Mesh(new BoxMesh { Size = new Vector3(2.2f, 0.22f, 0.28f) }, steel, new Vector3(4.3f, 0.15f, -0.75f + i * 0.5f)));
            }
        }
        else
        {
            // Spoon: a shallow bowl.
            root.AddChild(Mesh(new SphereMesh { Radius = 1.5f, Height = 0.6f }, steel, new Vector3(3.3f, 0.2f, 0), scale: new Vector3(1.3f, 1f, 1f)));
        }

        return root;
    }

    private Node3D Jar()
    {
        var root = new Node3D();
        Color jam = _rng.NextSingle() < 0.5f ? new Color(0.75f, 0.1f, 0.2f) : new Color(1f, 0.6f, 0.15f);
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.3f, BottomRadius = 1.3f, Height = 3f }, Toon.Material(jam, 0.15f), new Vector3(0, 1.5f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.35f, BottomRadius = 1.35f, Height = 1.2f }, Toon.Material(new Color(0.98f, 0.96f, 0.88f)), new Vector3(0, 1.6f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.45f, BottomRadius = 1.45f, Height = 0.5f }, Toon.Material(new Color(0.9f, 0.2f, 0.2f), 0.4f), new Vector3(0, 3.2f, 0)));
        return root;
    }

    private Node3D Cheese()
    {
        var root = new Node3D();
        var yellow = Toon.Material(new Color(1f, 0.8f, 0.3f), 0.6f);
        root.AddChild(Mesh(new PrismMesh { Size = new Vector3(5f, 2.4f, 3f), LeftToRight = 0f }, yellow, new Vector3(0, 1.2f, 0)));
        var hole = Toon.Material(new Color(0.85f, 0.62f, 0.2f), 0.8f);
        for (int i = 0; i < 4; i++)
        {
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.3f, Height = 0.05f }, hole, new Vector3(-1.8f + i * 1.1f, 0.4f + (i % 2) * 0.6f, 1.51f), new Vector3(90, 0, 0)));
        }

        return root;
    }

    private Node3D Bread(float length)
    {
        var root = new Node3D();
        root.AddChild(Mesh(new CapsuleMesh { Radius = 2.2f, Height = length }, Toon.Material(new Color(0.85f, 0.55f, 0.25f), 0.8f), new Vector3(0, 1.8f, 0), new Vector3(0, 0, 90), new Vector3(1f, 0.8f, 1f)));
        var cut = Toon.Material(new Color(0.6f, 0.35f, 0.15f));
        for (int i = 0; i < 4; i++)
        {
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.3f, 0.2f, 2.6f) }, cut, new Vector3(-2.4f + i * 1.6f, 3.55f, 0), new Vector3(0, 25, 0)));
        }

        return root;
    }

    private Node3D Cupcake()
    {
        var root = new Node3D();
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.4f, BottomRadius = 1f, Height = 1.6f }, Toon.Material(ToyColors[_rng.Next(ToyColors.Length)]), new Vector3(0, 0.8f, 0)));
        root.AddChild(Mesh(new SphereMesh { Radius = 1.45f, Height = 1.8f }, Toon.Material(new Color(1f, 0.75f, 0.85f), 0.4f), new Vector3(0, 1.9f, 0)));
        root.AddChild(Mesh(new SphereMesh { Radius = 0.4f, Height = 0.8f }, Toon.Material(new Color(0.85f, 0.05f, 0.15f), 0.2f), new Vector3(0, 2.9f, 0)));
        return root;
    }

    private Node3D Doughnut()
    {
        var root = new Node3D();
        root.AddChild(Mesh(new TorusMesh { InnerRadius = 0.8f, OuterRadius = 2.4f }, Toon.Material(new Color(0.8f, 0.55f, 0.3f)), new Vector3(0, 0.75f, 0)));
        Color icing = _rng.NextSingle() < 0.5f ? new Color(1f, 0.55f, 0.75f) : new Color(0.45f, 0.25f, 0.15f);
        root.AddChild(Mesh(new TorusMesh { InnerRadius = 0.9f, OuterRadius = 2.3f }, Toon.Material(icing, 0.3f), new Vector3(0, 1.05f, 0), scale: new Vector3(1f, 0.6f, 1f)));
        for (int i = 0; i < 10; i++)
        {
            float a = i * Mathf.Tau / 10f + _rng.NextSingle() * 0.3f;
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.4f, 0.12f, 0.12f) }, Toon.Material(ToyColors[_rng.Next(ToyColors.Length)]), new Vector3(Mathf.Cos(a) * 1.6f, 1.45f, Mathf.Sin(a) * 1.6f), new Vector3(0, _rng.Next(180), 0)));
        }

        return root;
    }

    private Node3D Carrot()
    {
        var root = new Node3D();
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1f, BottomRadius = 0.1f, Height = 7f }, Toon.Material(new Color(1f, 0.5f, 0.1f), 0.6f), new Vector3(0, 1f, 0), new Vector3(0, 0, 90)));
        var leaf = Toon.Material(new Color(0.3f, 0.7f, 0.25f));
        for (int i = -1; i <= 1; i++)
        {
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.25f, Height = 2.5f }, leaf, new Vector3(-4.3f, 1.1f, i * 0.4f), new Vector3(i * 15f, 0, 80)));
        }

        return root;
    }

    private Node3D Shakers()
    {
        var root = new Node3D();
        var top = Toon.Material(new Color(0.8f, 0.82f, 0.88f), 0.15f);
        foreach ((float x, Color color) in new[] { (-1.1f, new Color(0.97f, 0.97f, 0.95f)), (1.1f, new Color(0.2f, 0.2f, 0.24f)) })
        {
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.8f, BottomRadius = 0.95f, Height = 2.6f }, Toon.Material(color, 0.3f), new Vector3(x, 1.3f, 0)));
            root.AddChild(Mesh(new SphereMesh { Radius = 0.82f, Height = 0.9f }, top, new Vector3(x, 2.6f, 0)));
        }

        return root;
    }

    private Node3D Teapot()
    {
        var root = new Node3D();
        Color color = new(0.35f, 0.65f, 0.9f);
        var glaze = Toon.Material(color, 0.25f);
        root.AddChild(Mesh(new SphereMesh { Radius = 6f, Height = 10f }, glaze, new Vector3(0, 5f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.6f, BottomRadius = 1.4f, Height = 6f }, glaze, new Vector3(6.8f, 6f, 0), new Vector3(0, 0, -50)));
        root.AddChild(Mesh(new TorusMesh { InnerRadius = 2f, OuterRadius = 3f }, glaze, new Vector3(-6f, 5.5f, 0), new Vector3(90, 0, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 2.5f, BottomRadius = 3.2f, Height = 1f }, Toon.Material(new Color(0.98f, 0.96f, 0.9f), 0.25f), new Vector3(0, 10.2f, 0)));
        root.AddChild(Mesh(new SphereMesh { Radius = 0.9f, Height = 1.8f }, glaze, new Vector3(0, 11.2f, 0)));
        // Steam curling out of the spout.
        CpuParticles3D steam = Steam(2.2f);
        steam.Position = new Vector3(8.6f, 8.4f, 0);
        root.AddChild(steam);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.Tau / 6f;
            root.AddChild(Mesh(new SphereMesh { Radius = 0.9f, Height = 1.8f }, Toon.Material(new Color(0.98f, 0.96f, 0.9f)), new Vector3(Mathf.Cos(a) * 5.4f, 5.5f, Mathf.Sin(a) * 5.4f)));
        }

        return root;
    }

    private Node3D RollingPin()
    {
        var root = new Node3D();
        var wood = Toon.Material(new Color(0.88f, 0.68f, 0.42f), 0.8f);
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 2.2f, BottomRadius = 2.2f, Height = 22f }, wood, new Vector3(0, 2.2f, 0), new Vector3(0, 0, 90)));
        foreach (float x in new[] { -13.5f, 13.5f })
        {
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.8f, BottomRadius = 0.8f, Height = 5f }, Toon.Material(new Color(0.75f, 0.2f, 0.2f), 0.5f), new Vector3(x, 2.2f, 0), new Vector3(0, 0, 90)));
        }

        return root;
    }

    private Node3D Saucepan()
    {
        var root = new Node3D();
        var steel = Toon.Material(new Color(0.75f, 0.77f, 0.83f), 0.15f);
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 6f, BottomRadius = 5.6f, Height = 5f }, steel, new Vector3(0, 2.5f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 5.5f, BottomRadius = 5.5f, Height = 0.05f }, Toon.Material(new Color(0.95f, 0.65f, 0.3f), 0.3f), new Vector3(0, 4.3f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(10f, 0.8f, 1.4f) }, Toon.Material(new Color(0.15f, 0.15f, 0.18f), 0.5f), new Vector3(10.5f, 4.3f, 0)));
        CpuParticles3D steam = Steam(7f);
        steam.Position = new Vector3(0, 4.6f, 0);
        root.AddChild(steam);
        return root;
    }

    private const string TileShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        uniform vec3 tile_a : source_color = vec3(0.96, 0.92, 0.82);
        uniform vec3 tile_b : source_color = vec3(0.86, 0.5, 0.38);
        uniform vec3 grout : source_color = vec3(0.72, 0.66, 0.58);
        uniform float tile = 6.0;

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        void fragment() {
            vec2 cell = floor(world_pos.xz / tile);
            vec2 f = fract(world_pos.xz / tile);
            vec3 c = mod(cell.x + cell.y, 2.0) < 0.5 ? tile_a : tile_b;
            float edge = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
            c = mix(grout, c, step(0.02, edge));
            ALBEDO = c;
            ROUGHNESS = 0.2;
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0)) + vec3(1.0, 0.95, 0.85) * toon_fresnel(NORMAL, VIEW) * 0.25 * night_tint;
        }
        """;
}
