using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// The garage parts of a car: paint patterns (a toon shader that paints a pattern over the colour), stickers (flat
/// shapes on the doors) and wheel styles. Names are Norwegian keys for <see cref="Loc"/>, in enum order.
/// </summary>
public static class CarParts
{
    public static readonly string[] PatternNames = ["Ingen", "Racingstriper", "Prikker", "Rutete", "Flammer", "Lyn", "Tigerstriper"];
    public static readonly string[] StickerNames = ["Ingen", "Startnummer", "Stjerne", "Hjerte", "Lyn", "Blomst", "Smilefjes"];
    public static readonly string[] WheelNames = ["Vanlige", "Eiker", "Gull", "Hvite sidevegger", "Grove dekk", "Regnbue"];
    public static readonly string[] ClassNames = ["Allround", "Lettvekt", "Bølle", "Driftkonge"];

    public static readonly string[] ClassBlurbs =
    [
        "Bilen slik den alltid har vært: god på alt.",
        "Kjapp fra start og skarp i svingene, men lett: blir dyttet rundt i smell.",
        "Tung: dytter andre lett og tåler smell, men tregere å få opp farta og å svinge.",
        "Løst grep, sklir lett og lader drift-boost fortere.",
    ];

    private static readonly Shader PatternShader = new() { Code = PatternShaderCode };
    private static readonly Dictionary<(Color, PaintPattern), ShaderMaterial> Cache = [];

    /// <summary>Shiny car paint with a pattern over it (plain <see cref="Toon.Paint"/> for no pattern).</summary>
    public static Material Paint(Color color, PaintPattern pattern)
    {
        if (pattern == PaintPattern.None) return Toon.Paint(color);
        if (Cache.TryGetValue((color, pattern), out ShaderMaterial? cached)) return cached;

        // Light cars get dark details, dark ones light details.
        bool light = color.Luminance > 0.62f;
        Color accent = pattern switch
        {
            PaintPattern.Flames => new Color(1f, 0.55f, 0.1f),
            PaintPattern.Lightning => new Color(1f, 0.9f, 0.2f),
            PaintPattern.Tiger or PaintPattern.Checks => light ? new Color(0.15f, 0.12f, 0.2f) : new Color(0.12f, 0.1f, 0.15f),
            _ => light ? new Color(0.2f, 0.25f, 0.5f) : new Color(0.98f, 0.97f, 0.93f),
        };
        Color accent2 = pattern == PaintPattern.Flames ? new Color(1f, 0.9f, 0.25f) : accent;
        if (pattern == PaintPattern.Lightning && color.Luminance > 0.7f) accent = new Color(0.25f, 0.35f, 0.9f);

        var material = new ShaderMaterial { Shader = PatternShader };
        material.SetShaderParameter("albedo", color);
        material.SetShaderParameter("accent", accent);
        material.SetShaderParameter("accent2", accent2);
        material.SetShaderParameter("pattern", (int)pattern);
        material.SetShaderParameter("roughness", 0.3f);
        material.SetShaderParameter("rim", 0.55f);
        material.SetShaderParameter("sheen", 0.45f);
        Cache[(color, pattern)] = material;
        return material;
    }

    /// <summary>Stripes and flames follow the body's length, so the round wheel arches keep the plain colour for those.</summary>
    public static bool PatternOnArches(PaintPattern pattern) => pattern is PaintPattern.Dots or PaintPattern.Checks or PaintPattern.Tiger;

    /// <summary>
    /// A sticker, about 0.55 m across, lying in the XY plane facing +Z, with a white backing like a real sticker.
    /// <paramref name="number"/> is the start number for <see cref="StickerKind.Number"/>.
    /// </summary>
    public static Node3D Sticker(StickerKind kind, int number)
    {
        var root = new Node3D();
        var white = Toon.Material(new Color(0.99f, 0.99f, 0.97f), 0.5f);
        var ink = Toon.Material(new Color(0.12f, 0.1f, 0.15f), 0.6f);
        switch (kind)
        {
            case StickerKind.Number:
                root.AddChild(Flat(Circle(0.3f, 24), white, 0f));
                root.AddChild(Band(ArcPoints(0.3f, 0f, 360f, 32), ArcPoints(0.25f, 0f, 360f, 32), ink, 0.004f));
                root.AddChild(new Label3D
                {
                    Text = Math.Clamp(number, 0, 99).ToString(),
                    Font = UiTheme.Comic,
                    FontSize = 96,
                    PixelSize = 0.0042f,
                    Modulate = new Color(0.12f, 0.1f, 0.15f),
                    OutlineSize = 0,
                    Position = new Vector3(0, -0.01f, 0.012f),
                    Shaded = false,
                    DoubleSided = false,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                });
                break;
            case StickerKind.Star:
                Backed(root, Star(0.32f, 0.14f), new Color(1f, 0.82f, 0.15f), white);
                break;
            case StickerKind.Heart:
                Backed(root, Heart(0.3f), new Color(0.95f, 0.2f, 0.35f), white);
                break;
            case StickerKind.Bolt:
                Backed(root, Bolt(0.32f), new Color(1f, 0.85f, 0.1f), white);
                break;
            case StickerKind.Flower:
                Backed(root, Flower(0.3f), new Color(1f, 0.5f, 0.75f), white);
                root.AddChild(Flat(Circle(0.09f, 16), Toon.Material(new Color(1f, 0.85f, 0.2f), 0.6f), 0.008f));
                break;
            case StickerKind.Smiley:
                Backed(root, Circle(0.28f, 28), new Color(1f, 0.85f, 0.15f), white);
                foreach (float x in new[] { -0.09f, 0.09f }) root.AddChild(Flat(Circle(0.04f, 10), ink, 0.008f, new Vector2(x, 0.07f)));
                root.AddChild(Band(ArcPoints(0.16f, 200f, 340f, 14), ArcPoints(0.12f, 200f, 340f, 14), ink, 0.008f));
                break;
        }

        return root;
    }

    /// <summary>Adds the coloured shape with a slightly bigger white backing behind it.</summary>
    private static void Backed(Node3D root, Vector2[] outline, Color color, Material backing)
    {
        root.AddChild(Flat(outline.Select(p => p * 1.22f).ToArray(), backing, 0f));
        root.AddChild(Flat(outline, Toon.Material(color, 0.5f), 0.004f));
    }

    /// <summary>A flat mesh from a 2D outline (any winding), drawn from the +Z side whatever the triangulation's order.</summary>
    private static MeshInstance3D Flat(Vector2[] outline, Material material, float z, Vector2 offset = default)
    {
        int[] triangles = Geometry2D.TriangulatePolygon(outline);
        if (triangles.Length == 0)
        {
            // Fan from the middle: fine for the star-like shapes used here.
            Vector2 centre = outline.Aggregate(Vector2.Zero, (a, b) => a + b) / outline.Length;
            outline = [centre, .. outline];
            triangles = Enumerable.Range(1, outline.Length - 1).SelectMany(i => new[] { 0, i, i % (outline.Length - 1) + 1 }).ToArray();
        }

        return FlatMesh(outline, triangles, material, z, offset);
    }

    /// <summary>A band between two matching rows of points (a ring or an arc), as a strip of quads.</summary>
    private static MeshInstance3D Band(Vector2[] outer, Vector2[] inner, Material material, float z)
    {
        Vector2[] points = [.. outer, .. inner];
        var triangles = new List<int>();
        int n = outer.Length;
        for (int i = 0; i < n - 1; i++) triangles.AddRange([i, i + 1, n + i, i + 1, n + i + 1, n + i]);
        return FlatMesh(points, triangles.ToArray(), material, z, default);
    }

    private static MeshInstance3D FlatMesh(Vector2[] outline, int[] triangles, Material material, float z, Vector2 offset)
    {
        var vertices = new Vector3[outline.Length];
        var normals = new Vector3[outline.Length];
        for (int i = 0; i < outline.Length; i++)
        {
            vertices[i] = new Vector3(outline[i].X + offset.X, outline[i].Y + offset.Y, z);
            normals[i] = Vector3.Back;
        }

        // Both windings, so the face towards +Z is always drawn (the other is culled).
        var indices = new int[triangles.Length * 2];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            indices[i] = triangles[i];
            indices[i + 1] = triangles[i + 1];
            indices[i + 2] = triangles[i + 2];
            indices[triangles.Length + i] = triangles[i];
            indices[triangles.Length + i + 1] = triangles[i + 2];
            indices[triangles.Length + i + 2] = triangles[i + 1];
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private static Vector2[] Circle(float r, int n) =>
        Enumerable.Range(0, n).Select(i => new Vector2(Mathf.Cos(i * Mathf.Tau / n), Mathf.Sin(i * Mathf.Tau / n)) * r).ToArray();

    private static Vector2[] ArcPoints(float r, float fromDeg, float toDeg, int n) =>
        Enumerable.Range(0, n + 1).Select(i =>
        {
            float a = Mathf.DegToRad(Mathf.Lerp(fromDeg, toDeg, i / (float)n));
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }).ToArray();

    private static Vector2[] Star(float outer, float inner) =>
        Enumerable.Range(0, 10).Select(i =>
        {
            float a = Mathf.Pi / 2f + i * Mathf.Pi / 5f;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? outer : inner);
        }).ToArray();

    private static Vector2[] Heart(float size) =>
        Enumerable.Range(0, 40).Select(i =>
        {
            float t = i * Mathf.Tau / 40f;
            float x = 16f * Mathf.Pow(Mathf.Sin(t), 3);
            float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t);
            return new Vector2(x, y + 2f) * (size / 17f);
        }).ToArray();

    private static Vector2[] Bolt(float size) =>
        new Vector2[] { new(0.15f, 1f), new(-0.45f, -0.05f), new(-0.02f, -0.05f), new(-0.2f, -1f), new(0.45f, 0.15f), new(0.04f, 0.15f) }
            .Select(p => p * size).ToArray();

    private static Vector2[] Flower(float size) =>
        Enumerable.Range(0, 50).Select(i =>
        {
            float t = i * Mathf.Tau / 50f;
            float r = size * (0.62f + 0.38f * Mathf.Abs(Mathf.Cos(2.5f * t)));
            return new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r;
        }).ToArray();

    /// <summary>
    /// The rolling part of a wheel (the spinner turns it): tyre, rim and hub in the given style. Radius
    /// <paramref name="radius"/>; the axle runs along local Z.
    /// </summary>
    public static Node3D WheelSpinner(WheelStyle style, float radius)
    {
        var spinner = new Node3D();
        var tyre = Toon.Material(new Color(0.12f, 0.1f, 0.15f), 0.9f);
        var hub = Toon.Material(new Color(0.95f, 0.92f, 0.85f), 0.4f);
        var axle = new Vector3(90, 0, 0);
        MeshInstance3D Disc(float r, float h, Material m) => new()
        {
            Mesh = new CylinderMesh { TopRadius = r, BottomRadius = r, Height = h, RadialSegments = 20 },
            MaterialOverride = m,
            RotationDegrees = axle,
        };

        spinner.AddChild(Disc(radius, 0.38f, tyre));
        switch (style)
        {
            case WheelStyle.Spokes:
                spinner.AddChild(Disc(radius * 0.78f, 0.39f, Toon.Paint(new Color(0.78f, 0.8f, 0.85f))));
                spinner.AddChild(Disc(radius * 0.66f, 0.4f, tyre));
                for (int k = 0; k < 5; k++)
                {
                    spinner.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(radius * 1.3f, 0.06f, 0.41f) },
                        MaterialOverride = Toon.Paint(new Color(0.85f, 0.87f, 0.9f)),
                        RotationDegrees = new Vector3(0, 0, k * 36f),
                    });
                }

                spinner.AddChild(Disc(0.1f, 0.43f, hub));
                break;
            case WheelStyle.Gold:
                var gold = Toon.Paint(new Color(1f, 0.78f, 0.22f));
                spinner.AddChild(Disc(radius * 0.62f, 0.42f, gold));
                spinner.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(radius * 1.2f, 0.1f, 0.43f) }, MaterialOverride = gold });
                spinner.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.1f, radius * 1.2f, 0.43f) }, MaterialOverride = gold });
                break;
            case WheelStyle.Whitewall:
                spinner.AddChild(Disc(radius * 0.8f, 0.39f, Toon.Material(new Color(0.98f, 0.98f, 0.96f), 0.5f)));
                spinner.AddChild(Disc(radius * 0.58f, 0.4f, tyre));
                spinner.AddChild(Disc(radius * 0.4f, 0.42f, Toon.Paint(new Color(0.9f, 0.25f, 0.25f))));
                spinner.AddChild(Disc(0.08f, 0.44f, hub));
                break;
            case WheelStyle.Chunky:
                for (int k = 0; k < 10; k++)
                {
                    float a = k * Mathf.Tau / 10f;
                    spinner.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.12f, 0.42f) },
                        MaterialOverride = tyre,
                        Position = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * radius,
                        Rotation = new Vector3(0, 0, a),
                    });
                }

                spinner.AddChild(Disc(radius * 0.5f, 0.41f, Toon.Paint(new Color(0.95f, 0.75f, 0.2f))));
                spinner.AddChild(Disc(0.1f, 0.43f, tyre));
                break;
            case WheelStyle.Rainbow:
                Color[] rainbow = [new(0.95f, 0.25f, 0.25f), new(1f, 0.6f, 0.15f), new(1f, 0.9f, 0.2f), new(0.35f, 0.8f, 0.35f), new(0.3f, 0.55f, 1f)];
                for (int k = 0; k < rainbow.Length; k++) spinner.AddChild(Disc(radius * (0.8f - k * 0.13f), 0.39f + k * 0.01f, Toon.Paint(rainbow[k])));
                break;
            default:
                spinner.AddChild(Disc(0.2f, 0.42f, hub));
                spinner.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.08f, 0.43f) }, MaterialOverride = hub });
                break;
        }

        return spinner;
    }

    /// <summary>The toon paint shader with a pattern over the colour, from the mesh's own coordinates (a unit sphere for the body).</summary>
    private const string PatternShaderCode = """
        shader_type spatial;
        """ + Toon.LightCode + """

        uniform vec4 albedo : source_color = vec4(1.0);
        uniform vec4 accent : source_color = vec4(1.0);
        uniform vec4 accent2 : source_color = vec4(1.0);
        uniform int pattern = 0;
        uniform float roughness : hint_range(0.0, 1.0) = 0.3;

        varying vec3 local_pos;

        void vertex() {
            local_pos = VERTEX;
        }

        float tri(float x) {
            return abs(fract(x) - 0.5) * 2.0;
        }

        void fragment() {
            vec3 p = local_pos;
            vec3 c = albedo.rgb;
            if (pattern == 1) {
                // Two racing stripes along the top, nose to tail.
                float s = step(abs(abs(p.z) - 0.16), 0.07) * step(-0.1, p.y);
                c = mix(c, accent.rgb, s);
            } else if (pattern == 2) {
                vec3 cell = fract(p * 2.2) - 0.5;
                c = mix(c, accent.rgb, 1.0 - smoothstep(0.27, 0.3, length(cell)));
            } else if (pattern == 3) {
                vec3 q = floor(p * 3.0);
                c = mix(c, accent.rgb, mod(q.x + q.y + q.z, 2.0));
            } else if (pattern == 4) {
                // Flames licking back from the nose: an outer orange and an inner yellow tongue.
                float edge = 0.05 + 0.32 * tri(p.z * 2.6 + 0.25) + 0.1 * tri(p.y * 3.0);
                float inner = edge + 0.22;
                c = mix(c, accent.rgb, step(edge, p.x));
                c = mix(c, accent2.rgb, step(inner, p.x));
            } else if (pattern == 5) {
                // A zig-zag bolt along each side.
                float centre = 0.05 + 0.22 * (tri(p.x * 2.2) - 0.5);
                float s = step(abs(p.y - centre), 0.09) * step(0.35, abs(p.z));
                c = mix(c, accent.rgb, s);
            } else if (pattern == 6) {
                float wave = sin(p.x * 13.0 + sin(p.z * 5.0) * 1.6 + p.y * 2.0);
                c = mix(c, accent.rgb, step(0.6, wave) * step(-0.3, p.y));
            }

            vec3 world_normal = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz;
            ALBEDO = c;
            ROUGHNESS = roughness;
            EMISSION = c * toon_ambient(world_normal);
            vec3 wr = (INV_VIEW_MATRIX * vec4(reflect(-VIEW, NORMAL), 0.0)).xyz;
            EMISSION += mix(vec3(1.0), c, 0.25) * toon_sheen(wr) * sheen * night_tint;
        }
        """;
}
