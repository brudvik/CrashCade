using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// Builds the visual track from the same <see cref="Track"/> the simulation uses, so what you see is
/// exactly what you collide with. Placeholder look: flat colours, curbs, low walls and toy-block props.
/// </summary>
public static class TrackBuilder
{
    private const float CurbWidth = 1.2f;
    private const float WallThickness = 0.7f;
    private const float WallHeight = 0.9f;

    private static readonly Color Asphalt = new(0.22f, 0.23f, 0.27f);
    private static readonly Color CurbRed = new(0.9f, 0.22f, 0.2f);
    private static readonly Color CurbWhite = new(0.95f, 0.95f, 0.95f);
    private static readonly Color WallColor = new(0.95f, 0.78f, 0.25f);
    private static readonly Color WallTop = new(1f, 0.9f, 0.5f);
    private static readonly Color Grass = new(0.30f, 0.52f, 0.25f);

    private static readonly Color[] PropColors =
    [
        new(0.95f, 0.36f, 0.3f),
        new(0.3f, 0.6f, 0.95f),
        new(1f, 0.82f, 0.25f),
        new(0.55f, 0.85f, 0.4f),
        new(0.75f, 0.45f, 0.9f),
        new(1f, 0.6f, 0.2f),
    ];

    public static Node3D Build(Track track)
    {
        var root = new Node3D { Name = "Track" };
        root.AddChild(Ground());
        root.AddChild(TrackSurface(track));
        root.AddChild(StartLine(track));
        root.AddChild(Props(track));
        return root;
    }

    private static MeshInstance3D Ground() => new()
    {
        Name = "Ground",
        Mesh = new PlaneMesh { Size = new Vector2(700, 700) },
        MaterialOverride = new StandardMaterial3D { AlbedoColor = Grass, Roughness = 1f },
        Position = new Vector3(0, -0.01f, 20),
    };

    private static MeshInstance3D TrackSurface(Track track)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hw = track.HalfWidth;
        float road = hw - CurbWidth;

        // Road and curbs.
        Strip(st, track, -road, road, 0.02f, 0.02f, Vector3.Up, _ => Asphalt);
        Strip(st, track, road, hw, 0.04f, 0.04f, Vector3.Up, CurbColor);
        Strip(st, track, -hw, -road, 0.04f, 0.04f, Vector3.Up, CurbColor);

        // Walls on both sides: inner face, top, outer face.
        foreach (float side in new[] { -1f, 1f })
        {
            float inner = hw * side;
            float outer = (hw + WallThickness) * side;
            Wall(st, track, inner, side, towardsRoad: true);
            Strip(st, track, Mathf.Min(inner, outer), Mathf.Max(inner, outer), WallHeight, WallHeight, Vector3.Up, _ => WallTop);
            Wall(st, track, outer, side, towardsRoad: false);
        }

        return new MeshInstance3D
        {
            Name = "TrackSurface",
            Mesh = st.Commit(),
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.85f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            },
        };
    }

    private static Color CurbColor(int segment) => (segment / 2) % 2 == 0 ? CurbRed : CurbWhite;

    /// <summary>A horizontal ribbon between two lateral offsets from the centreline.</summary>
    private static void Strip(SurfaceTool st, Track track, float latA, float latB, float hA, float hB, Vector3 normal, Func<int, Color> color)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        int n = pts.Length;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            SVector2 ni = VertexNormal(pts, i);
            SVector2 nj = VertexNormal(pts, j);

            Vector3 a0 = (pts[i] + ni * latA).ToGodot(hA);
            Vector3 b0 = (pts[i] + ni * latB).ToGodot(hB);
            Vector3 a1 = (pts[j] + nj * latA).ToGodot(hA);
            Vector3 b1 = (pts[j] + nj * latB).ToGodot(hB);
            Quad(st, a0, b0, b1, a1, normal, color(i));
        }
    }

    private static void Wall(SurfaceTool st, Track track, float lateral, float side, bool towardsRoad)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        int n = pts.Length;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            SVector2 ni = VertexNormal(pts, i);
            SVector2 nj = VertexNormal(pts, j);
            SVector2 faceDir = ni * (towardsRoad ? -side : side);

            Vector3 bottom0 = (pts[i] + ni * lateral).ToGodot(0f);
            Vector3 bottom1 = (pts[j] + nj * lateral).ToGodot(0f);
            Vector3 top0 = bottom0 with { Y = WallHeight };
            Vector3 top1 = bottom1 with { Y = WallHeight };
            Color c = (i / 4) % 2 == 0 ? WallColor : WallColor.Darkened(0.12f);
            Quad(st, bottom0, top0, top1, bottom1, faceDir.ToGodot(), c);
        }
    }

    private static MeshInstance3D StartLine(Track track)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        (SVector2 origin, SVector2 tangent) = track.SampleAt(0f);
        var normal = new SVector2(-tangent.Y, tangent.X);
        const float square = 1f;
        int across = (int)(track.HalfWidth * 2f / square);

        for (int row = 0; row < 2; row++)
        {
            for (int col = 0; col < across; col++)
            {
                SVector2 corner = origin + tangent * (row * square - square) + normal * (col * square - track.HalfWidth);
                Vector3 a = corner.ToGodot(0.05f);
                Vector3 b = (corner + normal * square).ToGodot(0.05f);
                Vector3 c = (corner + normal * square + tangent * square).ToGodot(0.05f);
                Vector3 d = (corner + tangent * square).ToGodot(0.05f);
                Quad(st, a, b, c, d, Vector3.Up, (row + col) % 2 == 0 ? Colors.White : new Color(0.08f, 0.08f, 0.1f));
            }
        }

        return new MeshInstance3D
        {
            Name = "StartLine",
            Mesh = st.Commit(),
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        };
    }

    /// <summary>Scattered toy blocks outside the walls, for depth and a sense of speed.</summary>
    private static Node3D Props(Track track)
    {
        var root = new Node3D { Name = "Props" };
        var rng = new Random(42);
        var materials = PropColors.Select(c => new StandardMaterial3D { AlbedoColor = c, Roughness = 0.6f }).ToArray();

        int placed = 0;
        for (int attempt = 0; attempt < 600 && placed < 140; attempt++)
        {
            var pos = new SVector2(rng.NextSingle() * 340f - 170f, rng.NextSingle() * 300f - 130f);
            float size = 1.5f + rng.NextSingle() * 4.5f;
            if (MathF.Abs(track.Query(pos).Lateral) < track.HalfWidth + WallThickness + size + 2f) continue;

            bool cylinder = rng.NextSingle() < 0.3f;
            float height = 1f + rng.NextSingle() * 4f;
            Mesh mesh = cylinder
                ? new CylinderMesh { TopRadius = size * 0.5f, BottomRadius = size * 0.5f, Height = height }
                : new BoxMesh { Size = new Vector3(size, height, size * (0.6f + rng.NextSingle() * 0.8f)) };

            root.AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = materials[rng.Next(materials.Length)],
                Position = pos.ToGodot(height / 2f),
                Rotation = new Vector3(0, rng.NextSingle() * Mathf.Tau, 0),
            });
            placed++;
        }

        return root;
    }

    /// <summary>Normal at a centreline point, averaged over its neighbours so offsets stay smooth.</summary>
    private static SVector2 VertexNormal(ReadOnlySpan<SVector2> pts, int i)
    {
        int n = pts.Length;
        SVector2 t = SVector2.Normalize(pts[(i + 1) % n] - pts[(i - 1 + n) % n]);
        return new SVector2(-t.Y, t.X);
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color)
    {
        st.SetColor(color);
        st.SetNormal(normal);
        st.AddVertex(a);
        st.AddVertex(b);
        st.AddVertex(c);
        st.AddVertex(a);
        st.AddVertex(c);
        st.AddVertex(d);
    }
}
