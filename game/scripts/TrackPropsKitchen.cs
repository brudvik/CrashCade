using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// Kitchen track features: the ruler bridge over a dish of spaghetti, butter and syrup on the road, the
/// cutting-board ramp and sugar cubes for the narrowing. Same <see cref="TrackFeatures"/> as the simulation.
/// </summary>
public partial class TrackProps
{
    /// <summary>How far the spaghetti dish reaches beyond the road edge on each side.</summary>
    public const float DishMargin = 4f;

    private static readonly Color[] SugarColors =
    [
        new(0.98f, 0.97f, 0.94f),
        new(0.93f, 0.92f, 0.88f),
        new(1f, 0.95f, 0.85f),
    ];

    /// <summary>
    /// A wooden ruler laid across a baking dish full of spaghetti and tomato sauce. The road and rails stop at
    /// the dish (see <see cref="TrackBuilder"/>); the food sits just above the floor so a car that falls in
    /// sinks out of sight.
    /// </summary>
    private Node3D SpaghettiBridge(Bridge bridge)
    {
        var root = new Node3D { Name = "Bridge" };
        float hw = _track.HalfWidth;
        float outer = hw + DishMargin;
        var food = new ShaderMaterial { Shader = new Shader { Code = SpaghettiShader } };
        var wood = Toon.Material(new Color(0.93f, 0.78f, 0.52f), 0.8f);
        var tick = Toon.Material(new Color(0.3f, 0.2f, 0.12f));
        var ceramic = Toon.Material(new Color(0.97f, 0.97f, 0.95f), 0.2f);
        var band = Toon.Material(new Color(0.3f, 0.5f, 0.9f), 0.3f);
        const float step = 2f;

        for (float d = bridge.Start; d < bridge.End - 0.01f; d += step)
        {
            float length = MathF.Min(step, bridge.End - d);
            float mid = d + length / 2f;

            (Vector3 foodAt, float yaw) = Frame(mid, 0f, 0.01f);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(length + 0.15f, outer * 2f) },
                MaterialOverride = food,
                Position = foodAt,
                Rotation = new Vector3(0, yaw, 0),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });

            (Vector3 deckAt, _) = Frame(mid, bridge.Center, -0.18f);
            root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.02f, 0.5f, bridge.Width) }, wood, deckAt, new Vector3(0, yaw, 0)));

            // Ruler marks along both edges, a long one every other metre.
            for (int m = 0; m < (int)length; m++)
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    float markLength = m % 2 == 0 ? 1.1f : 0.6f;
                    float lateral = bridge.Center + side * (bridge.Width / 2f - markLength / 2f - 0.05f);
                    (Vector3 at, _) = Frame(d + m + 0.5f, lateral, 0.08f);
                    root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.1f, 0.02f, markLength) }, tick, at, new Vector3(0, yaw, 0)));
                }
            }

            // The dish's long sides.
            foreach (float side in new[] { -1f, 1f })
            {
                (Vector3 wallAt, _) = Frame(mid, side * (outer + 0.5f), 0.7f);
                root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.05f, 1.4f, 1f) }, ceramic, wallAt, new Vector3(0, yaw, 0)));
                (Vector3 bandAt, _) = Frame(mid, side * (outer + 0.5f), 0.95f);
                root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.06f, 0.3f, 1.04f) }, band, bandAt, new Vector3(0, yaw, 0)));
            }
        }

        // Low ends of the dish, open where the ruler crosses, and caps on the cut-off rails.
        foreach ((float distance, float outward) in new[] { (bridge.Start - 0.5f, -1f), (bridge.End + 0.5f, 1f) })
        {
            (_, float yaw) = Frame(distance, 0f);
            AddDishEnd(root, distance, -outer - 1f, bridge.MinLateral - 0.15f, yaw, ceramic);
            AddDishEnd(root, distance, bridge.MaxLateral + 0.15f, outer + 1f, yaw, ceramic);
            foreach (float side in new[] { -1f, 1f })
            {
                (Vector3 capAt, _) = Frame(distance - outward * 0.65f, side * (hw + TrackBuilder.RailThickness / 2f), 0.5f);
                root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.3f, 1f, TrackBuilder.RailThickness) }, Toon.Material(new Color(0.97f, 0.93f, 0.84f)), capAt, new Vector3(0, yaw, 0)));
            }
        }

        // Meatballs and basil in the sauce, clear of the ruler.
        var meat = Toon.Material(new Color(0.45f, 0.25f, 0.15f), 0.8f);
        var basil = Toon.Material(new Color(0.25f, 0.6f, 0.2f), 0.5f);
        for (int i = 0; i < 26; i++)
        {
            float d = bridge.Start + 1f + _rng.NextSingle() * (bridge.End - bridge.Start - 2f);
            float side = _rng.NextSingle() < 0.5f ? -1f : 1f;
            float edge = side < 0f ? bridge.MinLateral : bridge.MaxLateral;
            float lateral = edge + side * (1.4f + _rng.NextSingle() * (outer - MathF.Abs(edge) - 2.2f));
            bool ball = i % 3 != 2;
            (Vector3 at, float yaw) = Frame(d, lateral, ball ? 0.15f : 0.06f);
            if (ball)
            {
                float r = 0.8f + _rng.NextSingle() * 0.5f;
                root.AddChild(Mesh(new SphereMesh { Radius = r, Height = r * 2f }, meat, at));
            }
            else
            {
                var leaf = Mesh(new SphereMesh { Radius = 0.7f, Height = 0.15f }, basil, at, new Vector3(0, yaw + _rng.NextSingle() * 3f, 0));
                leaf.Scale = new Vector3(1.6f, 1f, 0.8f);
                root.AddChild(leaf);
            }
        }

        return root;
    }

    private void AddDishEnd(Node3D root, float distance, float fromLateral, float toLateral, float yaw, Material material)
    {
        float width = toLateral - fromLateral;
        if (width < 0.2f) return;
        (Vector3 at, _) = Frame(distance, (fromLateral + toLateral) / 2f, 0.2f);
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(1f, 0.4f, width) }, material, at, new Vector3(0, yaw, 0)));
    }

    /// <summary>Butter (pale, glossy) or syrup (amber) smeared over a patch of road as overlapping blobs.</summary>
    private Node3D Smear(SurfacePatch patch)
    {
        if (patch.Kind == SurfaceKind.Grater) return Grater(patch);
        if (patch.Kind == SurfaceKind.Soap) return Suds(patch);
        var root = new Node3D { Name = patch.Kind.ToString() };
        bool butter = patch.Kind == SurfaceKind.Butter;
        var material = Toon.Material(butter ? new Color(1f, 0.9f, 0.45f) : new Color(0.62f, 0.3f, 0.08f), butter ? 0.35f : 0.1f);
        var shine = Toon.Material(butter ? new Color(1f, 0.97f, 0.8f) : new Color(0.85f, 0.5f, 0.18f), 0.1f);
        int count = Math.Max(5, (int)(patch.Length * patch.Width / 7f));
        for (int i = 0; i < count; i++)
        {
            float r = 1.1f + _rng.NextSingle() * 1.1f;
            float d = patch.Distance + r * 0.6f + _rng.NextSingle() * MathF.Max(0f, patch.Length - r * 1.2f);
            float lateral = patch.MinLateral + r * 0.6f + _rng.NextSingle() * MathF.Max(0f, patch.Width - r * 1.2f);
            (Vector3 at, float yaw) = Frame(d, lateral, 0.06f + i * 0.0005f);
            var rotation = new Vector3(0, yaw + _rng.NextSingle() * Mathf.Tau, 0);
            var blob = Mesh(new CylinderMesh { TopRadius = r, BottomRadius = r, Height = 0.04f, RadialSegments = 20 }, material, at, rotation);
            blob.Scale = new Vector3(1f + _rng.NextSingle() * 0.6f, 1f, 1f);
            blob.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            root.AddChild(blob);
            if (i % 3 == 0)
            {
                var glint = Mesh(new CylinderMesh { TopRadius = r * 0.25f, BottomRadius = r * 0.25f, Height = 0.02f }, shine, at + new Vector3(0.3f, 0.025f, 0.2f), rotation);
                glint.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                root.AddChild(glint);
            }
        }

        return root;
    }

    /// <summary>
    /// A flat cheese grater lying on the road: a steel plate with a dark rim and rows of raised cutting ridges
    /// across it, built in short pieces so it follows the road.
    /// </summary>
    private Node3D Grater(SurfacePatch patch)
    {
        var root = new Node3D { Name = "Grater" };
        var steel = Toon.Material(new Color(0.78f, 0.8f, 0.84f), 0.25f);
        var ridge = Toon.Material(new Color(0.93f, 0.94f, 0.96f), 0.15f);
        var hole = Toon.Material(new Color(0.18f, 0.19f, 0.22f), 0.6f);
        var rim = Toon.Material(new Color(0.35f, 0.36f, 0.4f), 0.4f);
        const float step = 0.8f;
        int pieces = Math.Max(1, (int)MathF.Round(patch.Length / step));
        float length = patch.Length / pieces;
        float width = patch.Width;
        for (int i = 0; i < pieces; i++)
        {
            float d = patch.Distance + (i + 0.5f) * length;
            (Vector3 at, float yaw) = Frame(d, patch.CenterLateral, 0.05f);
            var piece = new Node3D { Position = at, Rotation = new Vector3(0, yaw, 0) };
            root.AddChild(piece);
            piece.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.03f, 0.1f, width) }, steel, Vector3.Zero));
            // A cutting ridge with its dark hole behind it, staggered every other row like a real grater.
            float shift = i % 2 == 0 ? 0f : 0.45f;
            for (float z = -width / 2f + 0.6f + shift; z < width / 2f - 0.5f; z += 0.9f)
            {
                piece.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.22f, 0.06f, 0.55f) }, ridge, new Vector3(-0.1f, 0.08f, z)));
                piece.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.2f, 0.012f, 0.55f) }, hole, new Vector3(0.12f, 0.055f, z)));
            }

            foreach (float side in new[] { -1f, 1f })
            {
                piece.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.03f, 0.16f, 0.25f) }, rim, new Vector3(0, 0.03f, side * (width / 2f - 0.12f))));
            }

            if (i == 0 || i == pieces - 1)
            {
                float end = (i == 0 ? -1f : 1f) * (length / 2f - 0.12f);
                piece.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.25f, 0.16f, width) }, rim, new Vector3(end, 0.03f, 0)));
            }
        }

        return root;
    }

    /// <summary>A thick wooden cutting board lying on the road as a ramp.</summary>
    private Node3D CuttingBoard(Ramp ramp)
    {
        const float rise = 0.75f;
        float depth = ramp.Depth + 0.4f;
        (Vector3 position, float yaw) = Frame(ramp.Distance - depth / 2f, ramp.CenterLateral, rise / 2f);
        var root = new Node3D { Name = "Ramp", Position = position, Rotation = new Vector3(0, yaw, 0) };
        var wood = Toon.Material(new Color(0.78f, 0.55f, 0.3f), 0.8f);
        root.AddChild(Mesh(new PrismMesh { Size = new Vector3(depth, rise, ramp.Width), LeftToRight = 1f }, wood, Vector3.Zero));
        float slope = MathF.Atan2(rise, depth);
        float length = MathF.Sqrt(depth * depth + rise * rise);
        var top = new Node3D { Position = new Vector3(0, 0.06f, 0), Rotation = new Vector3(0, 0, slope) };
        root.AddChild(top);
        top.AddChild(Mesh(new BoxMesh { Size = new Vector3(length + 0.1f, 0.1f, ramp.Width) }, Toon.Material(new Color(0.9f, 0.7f, 0.45f), 0.8f), Vector3.Zero));
        // The juice groove round the edge.
        foreach (float z in new[] { -1f, 1f })
        {
            top.AddChild(Mesh(new BoxMesh { Size = new Vector3(length - 0.4f, 0.11f, 0.15f) }, Toon.Material(new Color(0.6f, 0.4f, 0.2f)), new Vector3(0, 0.01f, z * (ramp.Width / 2f - 0.5f))));
        }

        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(0.16f, rise + 0.12f, ramp.Width) }, wood, new Vector3(depth / 2f, 0f, 0)));
        return root;
    }

    private const string SpaghettiShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        float noodle(vec2 p, float angle) {
            vec2 d = vec2(cos(angle), sin(angle));
            vec2 q = vec2(dot(p, d), dot(p, vec2(-d.y, d.x)));
            float wave = sin(q.x * 0.9 + sin(q.y * 0.35) * 2.0) * 0.6;
            return abs(fract((q.y + wave) * 0.9) - 0.5);
        }

        void fragment() {
            vec2 p = world_pos.xz;
            vec3 sauce = vec3(0.78, 0.16, 0.1);
            vec3 pasta = vec3(1.0, 0.86, 0.45);
            float n = min(noodle(p, 0.3), min(noodle(p * 1.1 + 3.0, 1.9), noodle(p * 0.9 - 7.0, 3.6)));
            // Sauce lies in blobs on top of the pasta.
            float blob = sin(p.x * 0.45) * sin(p.y * 0.52) + sin(p.x * 0.21 + p.y * 0.17) * 0.8;
            vec3 c = n < 0.12 ? pasta * (0.85 + n * 1.2) : mix(pasta * 0.8, sauce, 0.55);
            if (blob > 0.55) c = mix(c, sauce, 0.85);
            ALBEDO = c;
            ROUGHNESS = 0.3;
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0));
        }
        """;

    private const string EggShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        float hash(vec2 p) {
            return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
        }

        void fragment() {
            vec3 c = vec3(0.98, 0.9, 0.78);
            // A few brown speckles on the shell, so you can see it roll.
            vec2 cell = floor(UV * vec2(40.0, 20.0));
            if (hash(cell) > 0.93) c *= vec3(0.75, 0.62, 0.5);
            ALBEDO = c;
            ROUGHNESS = 0.4;
            EMISSION = c * toon_ambient((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
        }
        """;
}
