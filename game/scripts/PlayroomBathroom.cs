using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// "Badet": the same race furniture as the playroom (gantry, bunting, podium) on small bathroom tiles, with a
/// bath mat under the track, rubber ducks as spectators and giant bathroom things around it: a bathtub,
/// toilet rolls, toothbrush mugs, soap bars, shampoo bottles, sponges, bath bombs and big rubber ducks.
/// All built from primitives.
/// </summary>
public partial class Playroom
{
    private static readonly Color[] BottleColors =
    [
        new(0.35f, 0.75f, 0.95f),
        new(1f, 0.55f, 0.7f),
        new(0.55f, 0.85f, 0.5f),
        new(0.75f, 0.55f, 0.95f),
        new(1f, 0.75f, 0.3f),
    ];

    private static readonly Color[] SoapColors =
    [
        new(1f, 0.72f, 0.8f),
        new(0.7f, 0.92f, 0.82f),
        new(0.8f, 0.75f, 1f),
        new(0.98f, 0.97f, 0.93f),
        new(1f, 0.88f, 0.6f),
    ];

    private static readonly Color DuckYellow = new(1f, 0.82f, 0.15f);

    private static MeshInstance3D BathroomFloor() => new()
    {
        Name = "Floor",
        Mesh = new PlaneMesh { Size = new Vector2(2400, 2400) },
        MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = BathTileShader } },
        Position = new Vector3(0, -0.03f, 20),
    };

    /// <summary>A soft bath mat under the track instead of the rug: a white border round a striped aqua middle.</summary>
    private Node3D BathMat()
    {
        Vector2 size = new(_analysis.Size.X * 0.84f, _analysis.Size.Y * 0.84f);
        Vector3 at = _analysis.Center.ToGodot();
        var mat = new Node3D { Name = "BathMat" };
        mat.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = size },
            MaterialOverride = Toon.Material(new Color(0.97f, 0.97f, 0.95f), 1f),
            Position = at + new Vector3(0, -0.02f, 0),
        });
        mat.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = size - new Vector2(10, 10) },
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = BathMatShader } },
            Position = at + new Vector3(0, -0.01f, 0),
        });
        return mat;
    }

    private void ScatterBathroom(Track track)
    {
        var root = new Node3D { Name = "Bathroom" };
        AddChild(root);

        // Landmarks first, then lots of smaller things.
        PlaceToy(root, track, Bathtub, 26f, 14, near: false);
        PlaceToy(root, track, () => RubberDuck(5f, DuckYellow), 10f, 8, near: false);
        PlaceToy(root, track, () => RubberDuck(4f, DuckYellow), 9f, 8, near: false);
        PlaceToy(root, track, () => ShampooBottle(1.6f), 4f, 6, near: true);
        PlaceToy(root, track, ToothbrushMug, 4f, 6, near: true);

        for (int i = 0; i < 130; i++)
        {
            int kind = _rng.Next(12);
            (Func<Node3D> make, float radius) = kind switch
            {
                0 or 1 => ((Func<Node3D>)(() => SoapBar(SoapColors[_rng.Next(SoapColors.Length)])), 3.5f),
                2 or 3 => (() => ShampooBottle(0.9f + _rng.NextSingle() * 0.5f), 3f),
                4 => (ToiletRoll, 3.5f),
                5 => (ToothbrushMug, 3f),
                6 => (BathSponge, 3.5f),
                7 => (() => BathBomb(1f + _rng.NextSingle() * 0.6f), 2.5f),
                8 or 9 => (() => RubberDuck(1.2f + _rng.NextSingle() * 1f, _rng.NextSingle() < 0.8f ? DuckYellow : RandomToyColor()), 3f),
                10 => (Comb, 5f),
                _ => (FoldedTowel, 5f),
            };
            PlaceToy(root, track, make, radius, 6, near: true);
        }
    }

    /// <summary>
    /// A rubber duck facing +X, <paramref name="size"/> metres tall-ish: round body, upturned tail, head with an
    /// orange beak and big eyes. Shared with the track props (the duck family crossing the road).
    /// </summary>
    public static Node3D RubberDuck(float size, Color body)
    {
        var duck = new Node3D { Name = "Duck" };
        var inner = new Node3D { Scale = Vector3.One * (size / 2.3f) };
        duck.AddChild(inner);
        var skin = Toon.Paint(body);
        var beak = Toon.Paint(new Color(1f, 0.45f, 0.1f));
        var ink = Toon.Material(UiTheme.Ink, 0.3f);
        var white = Toon.Material(Colors.White, 0.2f);
        inner.AddChild(Mesh(new SphereMesh { Radius = 1f, Height = 1.5f }, skin, new Vector3(0, 0.72f, 0), scale: new Vector3(1.35f, 1f, 1.05f)));
        inner.AddChild(Mesh(new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.45f, Height = 0.8f }, skin, new Vector3(-1.25f, 1.05f, 0), new Vector3(0, 0, 55)));
        foreach (float side in new[] { -1f, 1f })
        {
            inner.AddChild(Mesh(new SphereMesh { Radius = 0.6f, Height = 1.2f }, skin, new Vector3(-0.15f, 0.9f, side * 0.88f), new Vector3(0, 0, -10), new Vector3(1.2f, 0.55f, 0.35f)));
        }

        inner.AddChild(Mesh(new SphereMesh { Radius = 0.62f, Height = 1.24f }, skin, new Vector3(0.6f, 1.75f, 0)));
        inner.AddChild(Mesh(new SphereMesh { Radius = 0.32f, Height = 0.64f }, beak, new Vector3(1.2f, 1.62f, 0), scale: new Vector3(1.3f, 0.45f, 1f)));
        foreach (float side in new[] { -1f, 1f })
        {
            inner.AddChild(Mesh(new SphereMesh { Radius = 0.14f, Height = 0.28f }, white, new Vector3(0.98f, 1.9f, side * 0.27f)));
            inner.AddChild(Mesh(new SphereMesh { Radius = 0.08f, Height = 0.16f }, ink, new Vector3(1.09f, 1.92f, side * 0.28f)));
        }

        return duck;
    }

    /// <summary>A rubber duck that cheers like the peg figures (spectators in the bathroom).</summary>
    private Node3D DuckSpectator()
    {
        Color body = _rng.NextSingle() < 0.75f ? DuckYellow : RandomToyColor();
        Node3D duck = RubberDuck(1.2f + _rng.NextSingle() * 0.4f, body);
        // The spectator sway owns the outer node's rotation, so the duck turns inside it.
        duck.RotateY(_rng.NextSingle() * Mathf.Tau);
        var holder = new Node3D();
        holder.AddChild(duck);
        return holder;
    }

    /// <summary>A big white bathtub on clawed feet, full of foamy water, with chrome taps.</summary>
    private Node3D Bathtub()
    {
        var root = new Node3D();
        var enamel = Toon.Material(new Color(0.98f, 0.98f, 0.97f), 0.2f);
        var chrome = Toon.Material(new Color(0.8f, 0.83f, 0.88f), 0.1f);
        var gold = Toon.Material(new Color(0.95f, 0.75f, 0.3f), 0.3f);
        const float length = 34f;
        const float width = 16f;
        const float height = 9f;
        const float lift = 1.6f;
        // Outer shell as rounded walls round a sunken water surface.
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length, 1f, width) }, enamel, new Vector3(0, lift + 0.5f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length, height, 1.4f) }, enamel, new Vector3(0, lift + height / 2f, width / 2f - 0.7f)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length, height, 1.4f) }, enamel, new Vector3(0, lift + height / 2f, -width / 2f + 0.7f)));
        foreach (float x in new[] { -1f, 1f })
        {
            root.AddChild(Mesh(new CylinderMesh { TopRadius = width / 2f, BottomRadius = width / 2f, Height = height }, enamel, new Vector3(x * (length / 2f - 1f), lift + height / 2f, 0), scale: new Vector3(0.35f, 1f, 1f)));
        }

        // The rolled rim.
        foreach (float z in new[] { -1f, 1f })
        {
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.9f, BottomRadius = 0.9f, Height = length }, enamel, new Vector3(0, lift + height, z * (width / 2f - 0.7f)), new Vector3(0, 0, 90)));
        }

        var water = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(length - 2f, width - 2.6f) },
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = TrackProps.BathWaterShader } },
            Position = new Vector3(0, lift + height - 1.4f, 0),
        };
        root.AddChild(water);

        // Foam heaped on the water, and a duck having a bath.
        var foam = Toon.Material(new Color(0.97f, 0.98f, 1f), 0.4f);
        for (int i = 0; i < 18; i++)
        {
            float r = 0.9f + _rng.NextSingle() * 1.3f;
            var at = new Vector3((_rng.NextSingle() - 0.5f) * (length - 6f), lift + height - 1.4f, (_rng.NextSingle() - 0.5f) * (width - 5f));
            root.AddChild(Mesh(new SphereMesh { Radius = r, Height = r, IsHemisphere = true }, foam, at));
        }

        Node3D duck = RubberDuck(2.4f, DuckYellow);
        duck.Position = new Vector3(4f, lift + height - 1.6f, 1f);
        duck.RotateY(0.7f);
        root.AddChild(duck);

        // Taps at one end and four golden feet.
        float end = -length / 2f + 2.5f;
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.6f, Height = 3f }, chrome, new Vector3(end, lift + height + 1.5f, 0)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.4f, BottomRadius = 0.4f, Height = 3f }, chrome, new Vector3(end + 1.3f, lift + height + 2.8f, 0), new Vector3(0, 0, 90)));
        foreach (float z in new[] { -1.8f, 1.8f })
        {
            root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.3f, Height = 1.6f }, chrome, new Vector3(end, lift + height + 0.8f, z)));
            root.AddChild(Mesh(new SphereMesh { Radius = 0.55f, Height = 1.1f }, Toon.Material(z < 0 ? new Color(0.95f, 0.3f, 0.3f) : new Color(0.3f, 0.55f, 0.95f), 0.3f), new Vector3(end, lift + height + 1.8f, z)));
        }

        foreach (float x in new[] { -1f, 1f })
        {
            foreach (float z in new[] { -1f, 1f })
            {
                root.AddChild(Mesh(new SphereMesh { Radius = 1f, Height = 2f }, gold, new Vector3(x * (length / 2f - 4f), 0.9f, z * (width / 2f - 2f)), scale: new Vector3(1f, 1f, 0.8f)));
            }
        }

        return root;
    }

    private Node3D SoapBar(Color color)
    {
        var root = new Node3D();
        var soap = Toon.Material(color, 0.25f);
        root.AddChild(Mesh(new CapsuleMesh { Radius = 1.1f, Height = 4.6f }, soap, new Vector3(0, 0.7f, 0), new Vector3(0, 0, 90), new Vector3(1f, 0.6f, 1.2f)));
        // A few bubbles on top.
        var bubble = Toon.Material(new Color(0.96f, 0.98f, 1f), 0.15f);
        for (int i = 0; i < 3; i++)
        {
            float r = 0.25f + _rng.NextSingle() * 0.2f;
            root.AddChild(Mesh(new SphereMesh { Radius = r, Height = r * 2f }, bubble, new Vector3(-0.8f + i * 0.7f, 1.45f + _rng.NextSingle() * 0.15f, (_rng.NextSingle() - 0.5f) * 0.8f)));
        }

        return root;
    }

    private Node3D ShampooBottle(float scale)
    {
        var root = new Node3D { Scale = Vector3.One * scale };
        Color color = BottleColors[_rng.Next(BottleColors.Length)];
        root.AddChild(Mesh(new CapsuleMesh { Radius = 1.2f, Height = 5f }, Toon.Paint(color), new Vector3(0, 2.5f, 0), scale: new Vector3(1f, 1f, 0.65f)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.6f, 1.8f, 0.05f) }, Toon.Material(new Color(0.98f, 0.97f, 0.92f)), new Vector3(0, 2.4f, 0.79f)));
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 0.55f, BottomRadius = 0.7f, Height = 1f }, Toon.Material(color.Darkened(0.35f), 0.3f), new Vector3(0, 5.3f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.9f, 0.35f, 0.35f) }, Toon.Material(color.Darkened(0.35f), 0.3f), new Vector3(0.45f, 5.75f, 0)));
        return root;
    }

    private Node3D ToiletRoll()
    {
        var root = new Node3D();
        var paper = Toon.Material(new Color(0.98f, 0.98f, 0.96f), 0.9f);
        bool standing = _rng.NextSingle() < 0.5f;
        var roll = new Node3D { Position = new Vector3(0, standing ? 0 : 1.8f, 0), RotationDegrees = standing ? Vector3.Zero : new Vector3(90, 0, 0) };
        root.AddChild(roll);
        roll.AddChild(Mesh(new CylinderMesh { TopRadius = 1.8f, BottomRadius = 1.8f, Height = 3.4f }, paper, new Vector3(0, 1.7f, 0)));
        roll.AddChild(Mesh(new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.7f, Height = 3.44f }, Toon.Material(new Color(0.75f, 0.58f, 0.4f)), new Vector3(0, 1.7f, 0)));
        if (!standing)
        {
            // A sheet unrolled across the floor.
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(6f, 0.04f, 3.3f) }, paper, new Vector3(3f, 0.03f, 0)));
        }

        return root;
    }

    private Node3D ToothbrushMug()
    {
        var root = new Node3D();
        Color color = BottleColors[_rng.Next(BottleColors.Length)];
        root.AddChild(Mesh(new CylinderMesh { TopRadius = 1.3f, BottomRadius = 1.1f, Height = 2.8f }, Toon.Material(color, 0.25f), new Vector3(0, 1.4f, 0)));
        for (int i = 0; i < 2; i++)
        {
            float tilt = i == 0 ? 14f : -12f;
            var brush = new Node3D { Position = new Vector3(0, 1.5f, i == 0 ? 0.35f : -0.35f), RotationDegrees = new Vector3(tilt, 0, i == 0 ? 10f : -8f) };
            root.AddChild(brush);
            Color handle = BottleColors[(i * 2 + _rng.Next(3)) % BottleColors.Length];
            brush.AddChild(Mesh(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.22f, Height = 5f }, Toon.Material(handle, 0.3f), new Vector3(0, 1.5f, 0)));
            brush.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.5f, 1f, 0.3f) }, Toon.Material(new Color(0.97f, 0.97f, 1f), 0.6f), new Vector3(0.3f, 3.6f, 0)));
        }

        return root;
    }

    private Node3D BathSponge()
    {
        var root = new Node3D();
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(4.4f, 1.4f, 2.8f) }, Toon.Material(new Color(1f, 0.85f, 0.35f), 1f), new Vector3(0, 0.7f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(4.4f, 0.4f, 2.8f) }, Toon.Material(new Color(0.3f, 0.7f, 0.35f), 1f), new Vector3(0, 1.6f, 0)));
        return root;
    }

    private Node3D BathBomb(float r)
    {
        var root = new Node3D();
        Color color = SoapColors[_rng.Next(SoapColors.Length)];
        root.AddChild(Mesh(new SphereMesh { Radius = r, Height = r * 2f }, Toon.Material(color, 0.9f), new Vector3(0, r, 0)));
        root.AddChild(Mesh(new TorusMesh { InnerRadius = r * 0.95f, OuterRadius = r * 1.05f }, Toon.Material(color.Darkened(0.2f), 0.9f), new Vector3(0, r, 0)));
        return root;
    }

    private Node3D Comb()
    {
        var root = new Node3D();
        var plastic = Toon.Material(BottleColors[_rng.Next(BottleColors.Length)], 0.3f);
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(8f, 0.3f, 1f) }, plastic, new Vector3(0, 0.15f, 0)));
        for (float x = -3.7f; x <= 3.7f; x += 0.5f)
        {
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.2f, 0.25f, 1.6f) }, plastic, new Vector3(x, 0.13f, 1.25f)));
        }

        return root;
    }

    private Node3D FoldedTowel()
    {
        var root = new Node3D();
        Color color = BottleColors[_rng.Next(BottleColors.Length)].Lightened(0.25f);
        int folds = 2 + _rng.Next(3);
        for (int i = 0; i < folds; i++)
        {
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(8f, 0.9f, 5f) }, Toon.Material(i % 2 == 0 ? color : color.Darkened(0.08f), 1f), new Vector3(0, 0.45f + i * 0.9f, 0)));
        }

        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(8.05f, 0.35f, 5.05f) }, Toon.Material(new Color(0.98f, 0.98f, 0.96f), 1f), new Vector3(0, 0.45f, 0)));
        return root;
    }

    private const string BathTileShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        uniform vec3 tile_a : source_color = vec3(0.97, 0.98, 0.99);
        uniform vec3 tile_b : source_color = vec3(0.62, 0.84, 0.93);
        uniform vec3 grout : source_color = vec3(0.68, 0.74, 0.8);
        uniform float tile = 3.0;

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }

        void fragment() {
            vec2 cell = floor(world_pos.xz / tile);
            vec2 f = fract(world_pos.xz / tile);
            // Mostly white tiles with a light blue one here and there, and a blue band every 8 tiles.
            float h = hash(cell);
            bool band = mod(cell.x, 8.0) < 0.5 || mod(cell.y, 8.0) < 0.5;
            vec3 c = band || h > 0.86 ? tile_b : tile_a * (0.97 + h * 0.03);
            float edge = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
            c = mix(grout, c, step(0.035, edge));
            ALBEDO = c;
            // Glazed tiles: glossy (screen-space reflections on high) and a sheen at low angles.
            ROUGHNESS = step(0.035, edge) * 0.12 + 0.2 * (1.0 - step(0.035, edge));
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0)) + vec3(0.85, 0.93, 1.0) * toon_fresnel(NORMAL, VIEW) * 0.35 * night_tint;
        }
        """;

    private const string BathMatShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        void fragment() {
            // Soft aqua with wide pale stripes, like a fluffy bath mat.
            vec3 aqua = vec3(0.42, 0.74, 0.8);
            vec3 pale = vec3(0.6, 0.85, 0.88);
            float s = step(0.5, fract(world_pos.x / 14.0));
            vec3 c = mix(aqua, pale, s * 0.6);
            ALBEDO = c;
            ROUGHNESS = 1.0;
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0));
        }
        """;
}
