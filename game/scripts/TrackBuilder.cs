using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// Builds the visual track from the same <see cref="Track"/> the simulation uses, so what you see is
/// exactly what you collide with. Styled as a toy road mat: blue-grey road, dashed centre line,
/// red/white curbs and chunky toy-block rails. Over a bridge there is neither road nor rails: the bridge deck
/// and what it crosses are built by <see cref="TrackProps"/>.
/// </summary>
public static class TrackBuilder
{
    private const float CurbWidth = 1.2f;
    public const float RailThickness = 0.9f;
    private const float RailHeight = 1.0f;

    private static readonly Color Road = new(0.3f, 0.32f, 0.42f);
    private static readonly Color RoadEdge = new(0.26f, 0.28f, 0.37f);
    private static readonly Color Dash = new(0.97f, 0.95f, 0.85f);
    private static readonly Color CurbRed = new(0.92f, 0.22f, 0.2f);
    private static readonly Color CurbWhite = new(0.97f, 0.96f, 0.92f);

    /// <summary>Toy-block colours for the rails, repeating around the track.</summary>
    private static readonly Color[] RailColors =
    [
        new(0.95f, 0.3f, 0.25f),
        new(1f, 0.8f, 0.2f),
        new(0.25f, 0.55f, 0.95f),
        new(0.35f, 0.8f, 0.35f),
    ];

    /// <summary>Kitchen rails: pastel enamel instead of bright toy blocks.</summary>
    private static readonly Color[] KitchenRailColors =
    [
        new(0.97f, 0.93f, 0.84f),
        new(0.55f, 0.85f, 0.78f),
        new(0.6f, 0.75f, 0.95f),
        new(1f, 0.85f, 0.45f),
    ];

    private static Color[] _railColors = RailColors;

    /// <summary>Segments (from point i to i+1) that lie on a bridge.</summary>
    private static bool[] _onBridge = [];

    public static Node3D Build(Track track)
    {
        _railColors = track.Theme == TrackTheme.Kitchen ? KitchenRailColors : RailColors;
        _onBridge = BridgeSegments(track);
        var root = new Node3D { Name = "Track" };
        root.AddChild(Surface(track));
        root.AddChild(Rails(track));
        root.AddChild(StartLine(track));
        return root;
    }

    private static MeshInstance3D Surface(Track track)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hw = track.HalfWidth;
        float road = hw - CurbWidth;

        Strip(st, track, -road, -road + 0.6f, 0.03f, 0.03f, _ => RoadEdge);
        Strip(st, track, -road + 0.6f, road - 0.6f, 0.03f, 0.03f, _ => Road);
        Strip(st, track, road - 0.6f, road, 0.03f, 0.03f, _ => RoadEdge);
        Strip(st, track, -0.18f, 0.18f, 0.04f, 0.04f, i => (i / 3) % 2 == 0 ? Dash : Road, skip: i => (i / 3) % 2 != 0);
        Strip(st, track, road, hw, 0.05f, 0.05f, CurbColor);
        Strip(st, track, -hw, -road, 0.05f, 0.05f, CurbColor);

        return new MeshInstance3D
        {
            Name = "RoadSurface",
            Mesh = st.Commit(),
            MaterialOverride = Toon.Material(Colors.White, 0.9f, vertexColor: true),
        };
    }

    /// <summary>Low walls on both sides, built as blocks of alternating toy colours.</summary>
    private static MeshInstance3D Rails(Track track)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float hw = track.HalfWidth;

        foreach (float side in new[] { -1f, 1f })
        {
            float inner = hw * side;
            float outer = (hw + RailThickness) * side;
            Wall(st, track, inner, side, towardsRoad: true);
            Strip(st, track, Mathf.Min(inner, outer), Mathf.Max(inner, outer), RailHeight, RailHeight, RailColor);
            Wall(st, track, outer, side, towardsRoad: false);
        }

        return new MeshInstance3D
        {
            Name = "Rails",
            Mesh = st.Commit(),
            MaterialOverride = Toon.Material(Colors.White, 1f, vertexColor: true),
        };
    }

    private static Color CurbColor(int segment) => (segment / 2) % 2 == 0 ? CurbRed : CurbWhite;

    private static Color RailColor(int segment) => _railColors[(segment / 5) % _railColors.Length];

    private static bool[] BridgeSegments(Track track)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        var result = new bool[pts.Length];
        float distance = 0f;
        for (int i = 0; i < pts.Length; i++)
        {
            float length = SVector2.Distance(pts[i], pts[(i + 1) % pts.Length]);
            result[i] = track.Features.BridgeAt(track, distance + length / 2f) != null;
            distance += length;
        }

        return result;
    }

    private static void Strip(SurfaceTool st, Track track, float latA, float latB, float hA, float hB, Func<int, Color> color, Func<int, bool>? skip = null)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        int n = pts.Length;
        for (int i = 0; i < n; i++)
        {
            if (skip?.Invoke(i) == true || _onBridge[i]) continue;
            int j = (i + 1) % n;
            SVector2 ni = VertexNormal(pts, i);
            SVector2 nj = VertexNormal(pts, j);

            Vector3 a0 = (pts[i] + ni * latA).ToGodot(hA);
            Vector3 b0 = (pts[i] + ni * latB).ToGodot(hB);
            Vector3 a1 = (pts[j] + nj * latA).ToGodot(hA);
            Vector3 b1 = (pts[j] + nj * latB).ToGodot(hB);
            Quad(st, a0, b0, b1, a1, Vector3.Up, color(i));
        }
    }

    private static void Wall(SurfaceTool st, Track track, float lateral, float side, bool towardsRoad)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        int n = pts.Length;
        for (int i = 0; i < n; i++)
        {
            if (_onBridge[i]) continue;
            int j = (i + 1) % n;
            SVector2 ni = VertexNormal(pts, i);
            SVector2 nj = VertexNormal(pts, j);
            SVector2 faceDir = ni * (towardsRoad ? -side : side);

            Vector3 bottom0 = (pts[i] + ni * lateral).ToGodot(0f);
            Vector3 bottom1 = (pts[j] + nj * lateral).ToGodot(0f);
            Vector3 top0 = bottom0 with { Y = RailHeight };
            Vector3 top1 = bottom1 with { Y = RailHeight };
            Quad(st, bottom0, top0, top1, bottom1, faceDir.ToGodot(), RailColor(i));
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
                Vector3 a = corner.ToGodot(0.06f);
                Vector3 b = (corner + normal * square).ToGodot(0.06f);
                Vector3 c = (corner + normal * square + tangent * square).ToGodot(0.06f);
                Vector3 d = (corner + tangent * square).ToGodot(0.06f);
                Quad(st, a, b, c, d, Vector3.Up, (row + col) % 2 == 0 ? Colors.White : UiTheme.Ink);
            }
        }

        return new MeshInstance3D
        {
            Name = "StartLine",
            Mesh = st.Commit(),
            MaterialOverride = Toon.Material(Colors.White, 0.9f, vertexColor: true),
        };
    }

    /// <summary>Normal at a centreline point, averaged over its neighbours so offsets stay smooth.</summary>
    public static SVector2 VertexNormal(ReadOnlySpan<SVector2> pts, int i)
    {
        int n = pts.Length;
        SVector2 t = SVector2.Normalize(pts[(i + 1) % n] - pts[(i - 1 + n) % n]);
        return new SVector2(-t.Y, t.X);
    }

    /// <summary>Adds a quad whose front face looks along <paramref name="normal"/>, whatever order the corners come in.</summary>
    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color)
    {
        // Godot treats clockwise triangles as front-facing; flip the winding when it points the wrong way.
        bool flip = (b - a).Cross(c - a).Dot(normal) > 0f;
        st.SetColor(color);
        st.SetNormal(normal);
        if (flip)
        {
            st.AddVertex(a); st.AddVertex(c); st.AddVertex(b);
            st.AddVertex(a); st.AddVertex(d); st.AddVertex(c);
        }
        else
        {
            st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
            st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
        }
    }
}
