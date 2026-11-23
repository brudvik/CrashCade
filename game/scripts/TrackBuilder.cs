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

    /// <summary>Bathroom rails: glazed tiles, white and aqua.</summary>
    private static readonly Color[] BathroomRailColors =
    [
        new(0.97f, 0.98f, 1f),
        new(0.45f, 0.78f, 0.88f),
        new(0.97f, 0.98f, 1f),
        new(1f, 0.75f, 0.82f),
    ];

    /// <summary>Sandbox rails: painted wooden planks.</summary>
    private static readonly Color[] SandboxRailColors =
    [
        new(0.85f, 0.62f, 0.38f),
        new(0.95f, 0.45f, 0.35f),
        new(0.85f, 0.62f, 0.38f),
        new(0.45f, 0.7f, 0.9f),
    ];

    private static Color[] _railColors = RailColors;

    /// <summary>Segments in a tunnel: no rails there, the tube's round walls take their place.</summary>
    private static bool[] _inTunnel = [];

    /// <summary>Segments over a water channel: no road surface there, the water shows.</summary>
    private static bool[] _overChannel = [];

    /// <summary>Segments (from point i to i+1) that lie on a bridge.</summary>
    private static bool[] _onBridge = [];

    /// <summary>Road height at each centreline point (above 0 on an overpass).</summary>
    private static float[] _ground = [];

    /// <summary>Points of an overpass right above the road it crosses: open underneath, a deck instead of a solid bank.</summary>
    private static bool[] _open = [];

    /// <summary>How thick an overpass deck is (its edge and underside show where it is open below).</summary>
    private const float DeckThickness = 0.6f;

    public static Node3D Build(Track track)
    {
        _railColors = track.Theme switch
        {
            TrackTheme.Kitchen => KitchenRailColors,
            TrackTheme.Bathroom => BathroomRailColors,
            TrackTheme.Sandbox => SandboxRailColors,
            _ => RailColors,
        };
        _onBridge = BridgeSegments(track);
        _inTunnel = Segments(track, d => track.Features.TunnelAt(track, d) != null);
        _overChannel = Segments(track, d => track.Features.ChannelAt(track, d) != null);
        (_ground, _open) = Heights(track);
        var root = new Node3D { Name = "Track" };
        root.AddChild(Surface(track));
        root.AddChild(Rails(track));
        root.AddChild(RailShade(track));
        if (track.Features.Overpasses.Count > 0) root.AddChild(DeckUnderside(track));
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
            Strip(st, track, Mathf.Min(inner, outer), Mathf.Max(inner, outer), RailHeight, RailHeight, RailColor, skip: i => _inTunnel[i]);
            Wall(st, track, outer, side, towardsRoad: false);
        }

        return new MeshInstance3D
        {
            Name = "Rails",
            Mesh = st.Commit(),
            MaterialOverride = Toon.Material(Colors.White, 1f, vertexColor: true),
        };
    }

    /// <summary>
    /// Soft dark bands along the foot of the rails, on the road side and (on the ground) outside: the rails sit
    /// on the road instead of floating on it, with or without the sun's shadows.
    /// </summary>
    private static MeshInstance3D RailShade(Track track)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float hw = track.HalfWidth;
        var shade = new Color(0.14f, 0.08f, 0.28f);
        foreach (float side in new[] { -1f, 1f })
        {
            FadeStrip(st, track, (hw - 1.5f) * side, hw * side, 0.06f, shade, 0f, 0.3f, ground: false);
            FadeStrip(st, track, (hw + RailThickness) * side, (hw + RailThickness + 1.8f) * side, 0.025f, shade, 0.3f, 0f, ground: true);
        }

        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true,
            DisableReceiveShadows = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
        };
        return new MeshInstance3D
        {
            Name = "RailShade",
            Mesh = st.Commit(),
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>A flat band from one lateral to another whose colour fades from <paramref name="alphaA"/> to <paramref name="alphaB"/> across it.</summary>
    private static void FadeStrip(SurfaceTool st, Track track, float latA, float latB, float height, Color color, float alphaA, float alphaB, bool ground)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        int n = pts.Length;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            // No rails over bridges and channels; outside the rails only on the floor (not beside a raised road).
            if (_onBridge[i] || _overChannel[i] || _inTunnel[i]) continue;
            if (ground && (_ground[i] > 0.05f || _ground[j] > 0.05f)) continue;
            SVector2 ni = VertexNormal(pts, i);
            SVector2 nj = VertexNormal(pts, j);
            Vector3 a0 = (pts[i] + ni * latA).ToGodot(height + _ground[i]);
            Vector3 b0 = (pts[i] + ni * latB).ToGodot(height + _ground[i]);
            Vector3 a1 = (pts[j] + nj * latA).ToGodot(height + _ground[j]);
            Vector3 b1 = (pts[j] + nj * latB).ToGodot(height + _ground[j]);
            Color ca = color with { A = alphaA };
            Color cb = color with { A = alphaB };
            st.SetNormal(Vector3.Up);
            st.SetColor(ca); st.AddVertex(a0);
            st.SetColor(cb); st.AddVertex(b0);
            st.SetColor(cb); st.AddVertex(b1);
            st.SetColor(ca); st.AddVertex(a0);
            st.SetColor(cb); st.AddVertex(b1);
            st.SetColor(ca); st.AddVertex(a1);
        }
    }

    private static Color CurbColor(int segment) => (segment / 2) % 2 == 0 ? CurbRed : CurbWhite;

    private static Color RailColor(int segment) => _railColors[(segment / 5) % _railColors.Length];

    /// <summary>For each segment (point i to i+1): whether <paramref name="test"/> holds at its middle.</summary>
    private static bool[] Segments(Track track, Func<float, bool> test)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        var result = new bool[pts.Length];
        float distance = 0f;
        for (int i = 0; i < pts.Length; i++)
        {
            float length = SVector2.Distance(pts[i], pts[(i + 1) % pts.Length]);
            result[i] = test(distance + length / 2f);
            distance += length;
        }

        return result;
    }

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
            if (skip?.Invoke(i) == true || _onBridge[i] || (_overChannel[i] && hA < 0.5f)) continue;
            int j = (i + 1) % n;
            SVector2 ni = VertexNormal(pts, i);
            SVector2 nj = VertexNormal(pts, j);

            Vector3 a0 = (pts[i] + ni * latA).ToGodot(hA + _ground[i]);
            Vector3 b0 = (pts[i] + ni * latB).ToGodot(hB + _ground[i]);
            Vector3 a1 = (pts[j] + nj * latA).ToGodot(hA + _ground[j]);
            Vector3 b1 = (pts[j] + nj * latB).ToGodot(hB + _ground[j]);
            Quad(st, a0, b0, b1, a1, Vector3.Up, color(i));
        }
    }

    private static void Wall(SurfaceTool st, Track track, float lateral, float side, bool towardsRoad)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        int n = pts.Length;
        for (int i = 0; i < n; i++)
        {
            if (_onBridge[i] || _inTunnel[i]) continue;
            int j = (i + 1) % n;
            SVector2 ni = VertexNormal(pts, i);
            SVector2 nj = VertexNormal(pts, j);
            SVector2 faceDir = ni * (towardsRoad ? -side : side);

            // On an overpass the walls reach down to the floor (a solid bank), except right above the road it crosses.
            Vector3 bottom0 = (pts[i] + ni * lateral).ToGodot(_open[i] ? _ground[i] - DeckThickness : 0f);
            Vector3 bottom1 = (pts[j] + nj * lateral).ToGodot(_open[j] ? _ground[j] - DeckThickness : 0f);
            Vector3 top0 = bottom0 with { Y = _ground[i] + RailHeight };
            Vector3 top1 = bottom1 with { Y = _ground[j] + RailHeight };
            Quad(st, bottom0, top0, top1, bottom1, faceDir.ToGodot(), RailColor(i));
        }
    }

    /// <summary>Road height at every centreline point, and which points are open underneath (right above the other road).</summary>
    private static (float[] Ground, bool[] Open) Heights(Track track)
    {
        ReadOnlySpan<SVector2> pts = track.Points;
        var ground = new float[pts.Length];
        var open = new bool[pts.Length];
        float distance = 0f;
        float clear = track.HalfWidth + RailThickness + 1.5f;
        for (int i = 0; i < pts.Length; i++)
        {
            ground[i] = track.Features.RoadHeightAt(track, distance);
            if (ground[i] > 0.5f)
            {
                foreach (Overpass o in track.Features.Overpasses)
                {
                    TrackQuery below = track.Query(pts[i], track.SegmentAt(o.LowerCenter));
                    if (MathF.Abs(below.Lateral) < clear && MathF.Abs(TrackFeatures.Delta(track, o.LowerCenter, below.Distance)) < 40f) open[i] = true;
                }
            }

            distance += SVector2.Distance(pts[i], pts[(i + 1) % pts.Length]);
        }

        return (ground, open);
    }

    /// <summary>The underside of an overpass deck where it is open below, so it reads as a bridge over the other road.</summary>
    private static MeshInstance3D DeckUnderside(Track track)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        ReadOnlySpan<SVector2> pts = track.Points;
        int n = pts.Length;
        float edge = track.HalfWidth + RailThickness;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            if (!_open[i] && !_open[j]) continue;
            SVector2 ni = VertexNormal(pts, i);
            SVector2 nj = VertexNormal(pts, j);
            float hi = _ground[i] - DeckThickness;
            float hj = _ground[j] - DeckThickness;
            Quad(st, (pts[i] - ni * edge).ToGodot(hi), (pts[i] + ni * edge).ToGodot(hi), (pts[j] + nj * edge).ToGodot(hj), (pts[j] - nj * edge).ToGodot(hj), Vector3.Down, new Color(0.35f, 0.33f, 0.4f));
        }

        // Where the bank meets the open part: a face across the deck end, down to the floor.
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            if (_open[i] == _open[j]) continue;
            int k = _open[i] ? j : i;
            SVector2 nk = VertexNormal(pts, k);
            SVector2 tk = new(nk.Y, -nk.X);
            Vector3 l0 = (pts[k] - nk * edge).ToGodot(0f);
            Vector3 r0 = (pts[k] + nk * edge).ToGodot(0f);
            Vector3 l1 = l0 with { Y = _ground[k] - DeckThickness };
            Vector3 r1 = r0 with { Y = _ground[k] - DeckThickness };
            Quad(st, l0, r0, r1, l1, (_open[i] ? -tk : tk).ToGodot(), RailColor(k));
        }

        return new MeshInstance3D
        {
            Name = "OverpassDeck",
            Mesh = st.Commit(),
            MaterialOverride = Toon.Material(Colors.White, 1f, vertexColor: true),
        };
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
