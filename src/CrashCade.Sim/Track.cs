using System.Numerics;

namespace CrashCade.Sim;

/// <summary>Closest point on the centreline to a position. <see cref="Lateral"/> is signed: positive is right of the driving direction.</summary>
public readonly record struct TrackQuery(
    int Segment,
    float Distance,
    float Lateral,
    Vector2 ClosestPoint,
    Vector2 Tangent,
    Vector2 Outward);

/// <summary>
/// A closed circuit described by a sampled centreline and a constant width. The one structure gives
/// walls, lap progress, race position, respawn points and the visual mesh.
/// Driving direction is increasing point index; distance 0 is the start/finish line.
/// </summary>
public sealed class Track
{
    private readonly Vector2[] _points;
    private readonly float[] _cumulative;

    public Track(Vector2[] points, float halfWidth)
    {
        if (points.Length < 3) throw new ArgumentException("A track needs at least three points.", nameof(points));

        _points = points;
        HalfWidth = halfWidth;
        _cumulative = new float[points.Length + 1];
        for (int i = 0; i < points.Length; i++)
        {
            _cumulative[i + 1] = _cumulative[i] + Vector2.Distance(points[i], points[(i + 1) % points.Length]);
        }

        Length = _cumulative[^1];
    }

    public float HalfWidth { get; }

    /// <summary>Which track this is: a classic layout or a generated one. Shown to players so they can drive it again.</summary>
    public TrackCode Code { get; set; }

    /// <summary>The world the track is set in (decides the scenery around it).</summary>
    public TrackTheme Theme => Code.Theme;

    /// <summary>
    /// The points the centreline was smoothed through (<see cref="FromControlPoints"/>); null for a track built
    /// from raw points. With <see cref="HalfWidth"/> and <see cref="Features"/> they are all it takes to rebuild the
    /// track exactly, so this is what the host sends.
    /// </summary>
    public Vector2[]? ControlPoints { get; private init; }
    public float Length { get; }

    /// <summary>Boost pads, narrowings, ramps, item boxes and so on placed on this track.</summary>
    public TrackFeatures Features { get; set; } = TrackFeatures.None;
    public ReadOnlySpan<Vector2> Points => _points;

    /// <summary>Builds a smooth closed track through the control points (Catmull-Rom), sampled about every <paramref name="spacing"/> metres.</summary>
    public static Track FromControlPoints(IReadOnlyList<Vector2> controlPoints, float width, float spacing = 1f)
    {
        var points = new List<Vector2>();
        int n = controlPoints.Count;
        var firstSample = new int[n];
        for (int i = 0; i < n; i++)
        {
            firstSample[i] = points.Count;
            Vector2 p0 = controlPoints[(i - 1 + n) % n];
            Vector2 p1 = controlPoints[i];
            Vector2 p2 = controlPoints[(i + 1) % n];
            Vector2 p3 = controlPoints[(i + 2) % n];
            int steps = Math.Max(2, (int)MathF.Ceiling(Vector2.Distance(p1, p2) / spacing));
            for (int step = 0; step < steps; step++)
            {
                points.Add(CatmullRom(p0, p1, p2, p3, (float)step / steps));
            }
        }

        return new Track(points.ToArray(), width / 2f) { ControlPoints = controlPoints.ToArray(), _controlSamples = firstSample };
    }

    /// <summary>
    /// Finds the closest centreline point. Pass the previous segment as <paramref name="hint"/> to search
    /// only nearby; this keeps cars from snapping to a different part of the track that happens to be close.
    /// </summary>
    public TrackQuery Query(Vector2 position, int hint = -1, int window = 40)
    {
        int n = _points.Length;
        int best = -1;
        float bestT = 0f;
        float bestDistSq = float.MaxValue;

        if (hint >= 0 && n > window * 2 + 1)
        {
            for (int k = -window; k <= window; k++)
            {
                TestSegment((hint + k + n) % n, position, ref best, ref bestT, ref bestDistSq);
            }
        }

        float giveUp = HalfWidth * 2f;
        if (best < 0 || bestDistSq > giveUp * giveUp)
        {
            for (int i = 0; i < n; i++)
            {
                TestSegment(i, position, ref best, ref bestT, ref bestDistSq);
            }
        }

        Vector2 a = _points[best];
        Vector2 b = _points[(best + 1) % n];
        Vector2 tangent = Vector2.Normalize(b - a);
        Vector2 normal = new(-tangent.Y, tangent.X);
        Vector2 closest = a + (b - a) * bestT;
        Vector2 offset = position - closest;
        float side = Vector2.Dot(offset, normal) >= 0f ? 1f : -1f;
        float dist = offset.Length();
        Vector2 outward = dist > 1e-4f ? offset / dist : normal * side;

        return new TrackQuery(
            best,
            _cumulative[best] + Vector2.Distance(a, b) * bestT,
            dist * side,
            closest,
            tangent,
            outward);
    }

    private int[]? _controlSamples;

    /// <summary>
    /// Distance along the track of control point <paramref name="index"/>: each one is the first sample of its span.
    /// Exact even where the track crosses itself (a nearest-point lookup could land on the other pass there).
    /// </summary>
    public float ControlPointDistance(int index) =>
        _controlSamples is { } samples ? _cumulative[samples[index]] : Query(ControlPoints![index]).Distance;

    /// <summary>The centreline segment at a distance along the track (a good hint for <see cref="Query"/>).</summary>
    public int SegmentAt(float distance)
    {
        float d = Wrap(distance);
        int lo = 0;
        int hi = _points.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_cumulative[mid] <= d) lo = mid;
            else hi = mid - 1;
        }

        return lo;
    }

    /// <summary>Distance along the track of grid slot <paramref name="index"/> (see <see cref="GridSlot"/>).</summary>
    public float GridDistance(int index) => Length - 8f - index / 2 * 8f;

    /// <summary>A distance along the centreline brought into [0, <see cref="Length"/>).</summary>
    public float Wrap(float distance) => ((distance % Length) + Length) % Length;

    /// <summary>Centreline position and driving direction at a distance along the track (wraps around).</summary>
    public (Vector2 Position, Vector2 Tangent) SampleAt(float distance)
    {
        float d = distance % Length;
        if (d < 0f) d += Length;

        int lo = 0;
        int hi = _points.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_cumulative[mid] <= d) lo = mid;
            else hi = mid - 1;
        }

        Vector2 a = _points[lo];
        Vector2 b = _points[(lo + 1) % _points.Length];
        float segLength = _cumulative[lo + 1] - _cumulative[lo];
        float t = segLength > 0f ? (d - _cumulative[lo]) / segLength : 0f;
        return (Vector2.Lerp(a, b, t), Vector2.Normalize(b - a));
    }

    /// <summary>Start grid: two columns behind the start line.</summary>
    public (Vector2 Position, float Heading) GridSlot(int index)
    {
        int column = index % 2;
        (Vector2 p, Vector2 t) = SampleAt(GridDistance(index));
        Vector2 normal = new(-t.Y, t.X);
        float offset = MathF.Min(3.5f, HalfWidth * 0.5f) * (column == 0 ? -1f : 1f);
        return (p + normal * offset, MathF.Atan2(t.Y, t.X));
    }

    private void TestSegment(int i, Vector2 position, ref int best, ref float bestT, ref float bestDistSq)
    {
        Vector2 a = _points[i];
        Vector2 ab = _points[(i + 1) % _points.Length] - a;
        float lengthSq = ab.LengthSquared();
        float t = lengthSq > 0f ? Math.Clamp(Vector2.Dot(position - a, ab) / lengthSq, 0f, 1f) : 0f;
        float distSq = Vector2.DistanceSquared(position, a + ab * t);
        if (distSq < bestDistSq)
        {
            bestDistSq = distSq;
            best = i;
            bestT = t;
        }
    }

    private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
    }
}
