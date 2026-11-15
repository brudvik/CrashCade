using System.Numerics;

namespace CrashCade.Sim;

/// <summary>A stretch of track from <see cref="Start"/> for <see cref="Length"/> metres (may run past the finish line).</summary>
public readonly record struct TrackStretch(float Start, float Length)
{
    public float End => Start + Length;
    public float Middle => Start + Length / 2f;
}

/// <summary>
/// A corner: where it starts and ends, its tightest point and which way it turns (<see cref="Direction"/> +1 = right,
/// -1 = left). The inside of a corner is on the side of <see cref="Direction"/>: lateral &gt; 0 is right of the car.
/// </summary>
public readonly record struct TrackCorner(float Start, float Length, float Apex, int Direction, float MinRadius)
{
    public float End => Start + Length;
}

/// <summary>
/// What a track's shape is like, worked out from its centreline: how sharp it bends everywhere, where the
/// straights and corners are, how big it is and where there is open floor inside it. The generator uses it to
/// place things and the scenery to place the podium and spectators, so every shape gets the same treatment.
/// </summary>
public sealed class TrackAnalysis
{
    /// <summary>Bends gentler than this radius count as straight.</summary>
    public const float StraightRadius = 70f;

    /// <summary>Shorter straight bits are just the gap between two corners.</summary>
    public const float MinStraightLength = 20f;

    private readonly float[] _along;
    private readonly float[] _radius;

    private TrackAnalysis(Track track)
    {
        Track = track;
        Vector2[] pts = track.Points.ToArray();
        int n = pts.Length;
        _along = new float[n];
        for (int i = 1; i < n; i++) _along[i] = _along[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);

        // Sharpness over ~3 m (what the road mesh cares about) and a smoothed signed curvature over ~8 m (what
        // the driver feels) to find straights and corners.
        _radius = new float[n];
        Curvature = new float[n];
        MinRadius = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            _radius[i] = Radius(pts[(i - 3 + n) % n], pts[i], pts[(i + 3) % n], out _);
            MinRadius = MathF.Min(MinRadius, _radius[i]);
            float r = Radius(pts[(i - 8 + n) % n], pts[i], pts[(i + 8) % n], out float sign);
            Curvature[i] = r < float.MaxValue ? sign / r : 0f;
        }

        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (Vector2 p in pts)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        BoundsMin = min;
        BoundsMax = max;
        FindStretches(n);
    }

    public Track Track { get; }

    /// <summary>Signed curvature (1 / radius) at each centreline point; positive is a right turn.</summary>
    public float[] Curvature { get; }

    /// <summary>The sharpest bend anywhere (radius in metres, over ~3 m).</summary>
    public float MinRadius { get; }

    public Vector2 BoundsMin { get; }
    public Vector2 BoundsMax { get; }
    public Vector2 Size => BoundsMax - BoundsMin;
    public Vector2 Center => (BoundsMin + BoundsMax) / 2f;

    /// <summary>Straights longer than <see cref="MinStraightLength"/>, longest first.</summary>
    public List<TrackStretch> Straights { get; } = [];

    /// <summary>Corners in driving order from the start line.</summary>
    public List<TrackCorner> Corners { get; } = [];

    public static TrackAnalysis Of(Track track) => new(track);

    /// <summary>The straight a distance is on, if any.</summary>
    public TrackStretch? StraightAt(float distance)
    {
        foreach (TrackStretch s in Straights)
        {
            if (TrackFeatures.DistanceInto(Track, s.Start, distance) <= s.Length) return s;
        }

        return null;
    }

    /// <summary>Signed curvature at a distance along the track.</summary>
    public float CurvatureAt(float distance) => Curvature[IndexAt(distance)];

    /// <summary>Radius (over ~3 m) at each centreline point; <see cref="float.MaxValue"/> where it is dead straight.</summary>
    public float RadiusAtPoint(int index) => _radius[index];

    /// <summary>Distance along the track of each centreline point.</summary>
    public float DistanceOfPoint(int index) => _along[index];

    /// <summary>Whether a point lies inside the loop (the infield).</summary>
    public bool IsInside(Vector2 p)
    {
        ReadOnlySpan<Vector2> pts = Track.Points;
        bool inside = false;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
        {
            if ((pts[i].Y > p.Y) != (pts[j].Y > p.Y)
                && p.X < (pts[j].X - pts[i].X) * (p.Y - pts[i].Y) / (pts[j].Y - pts[i].Y) + pts[i].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>How far a point is from the edge of the road (negative: on the road).</summary>
    public float Clearance(Vector2 p) => MathF.Abs(Track.Query(p).Lateral) - Track.HalfWidth;

    /// <summary>
    /// The point in the infield furthest from the road (searched on a grid), and how much room it has. Used
    /// for the podium. Prefers spots near the start line when there is plenty of room everywhere.
    /// </summary>
    public (Vector2 Position, float Clearance) OpenInfieldSpot(float enough = 22f)
    {
        (Vector2 start, _) = Track.SampleAt(0f);
        Vector2 best = Center;
        float bestScore = float.MinValue;
        float bestClear = float.MinValue;
        const float step = 3f;
        for (float y = BoundsMin.Y; y <= BoundsMax.Y; y += step)
        {
            for (float x = BoundsMin.X; x <= BoundsMax.X; x += step)
            {
                var p = new Vector2(x, y);
                if (!IsInside(p)) continue;
                float clear = Clearance(p);
                // Enough room is enough; then closer to the start is better.
                float score = MathF.Min(clear, enough) * 10f - Vector2.Distance(p, start) * 0.05f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                    bestClear = clear;
                }
            }
        }

        return (best, bestClear);
    }

    private int IndexAt(float distance)
    {
        float d = Track.Wrap(distance);
        int lo = 0;
        int hi = _along.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_along[mid] <= d) lo = mid;
            else hi = mid - 1;
        }

        return lo;
    }

    /// <summary>Splits the lap into straight runs and corner runs (a corner also ends where it changes direction).</summary>
    private void FindStretches(int n)
    {
        int Kind(int i) => MathF.Abs(Curvature[i]) < 1f / StraightRadius ? 0 : Curvature[i] > 0f ? 1 : -1;

        // Start at a change of kind, so no run is cut in two by the finish line.
        int first = 0;
        for (int i = 0; i < n; i++)
        {
            if (Kind(i) != Kind((i - 1 + n) % n))
            {
                first = i;
                break;
            }
        }

        var corners = new List<TrackCorner>();
        int runStart = first;
        for (int k = 1; k <= n; k++)
        {
            int i = (first + k) % n;
            int prev = (first + k - 1) % n;
            if (k < n && Kind(i) == Kind(prev)) continue;

            int kind = Kind(prev);
            float start = _along[runStart];
            float length = Track.Wrap(_along[i] - start);
            if (length <= 0f) length = Track.Length;
            if (kind == 0)
            {
                if (length >= MinStraightLength) Straights.Add(new TrackStretch(start, length));
            }
            else
            {
                int apex = runStart;
                float minRadius = float.MaxValue;
                for (int j = runStart; j != i; j = (j + 1) % n)
                {
                    float r = 1f / MathF.Max(1e-5f, MathF.Abs(Curvature[j]));
                    if (r < minRadius)
                    {
                        minRadius = r;
                        apex = j;
                    }
                }

                corners.Add(new TrackCorner(start, length, _along[apex], kind, minRadius));
            }

            runStart = i;
        }

        Straights.Sort((a, b) => b.Length.CompareTo(a.Length));
        Corners.AddRange(corners.OrderBy(c => c.Start));
    }

    private static float Radius(Vector2 a, Vector2 b, Vector2 c, out float sign)
    {
        float cross = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        sign = MathF.Sign(cross);
        if (MathF.Abs(cross) < 1e-4f) return float.MaxValue;
        return Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(c, a) / (2f * MathF.Abs(cross));
    }
}

/// <summary>
/// Checks that a track can be driven and drawn: curves wide enough for the road mesh, separate parts of the
/// track far enough apart, the start on a straight, and features on the road without overlapping. The
/// generator throws away shapes with problems; the tests run it on every classic track and many generated ones.
/// </summary>
public static class TrackValidator
{
    /// <summary>Below ~9 m the inner edge of the road mesh folds into a spike.</summary>
    public const float MinCurveRadius = 13f;

    /// <summary>Parts of the track more than <see cref="SeparationAlong"/> apart along it must be this far apart on the floor.</summary>
    public const float MinSeparation = 35f;
    public const float SeparationAlong = 60f;

    /// <summary>The train rails run this far out from the road centre on both sides.</summary>
    public const float RailReach = 85f;

    /// <summary>Problems with the shape alone: curves and spacing.</summary>
    public static List<string> ShapeProblems(Track track, TrackAnalysis? analysis = null)
    {
        analysis ??= TrackAnalysis.Of(track);
        var problems = new List<string>();
        Vector2[] pts = track.Points.ToArray();
        int n = pts.Length;

        for (int i = 0; i < n; i++)
        {
            if (analysis.RadiusAtPoint(i) <= MinCurveRadius)
            {
                problems.Add($"Curve radius {analysis.RadiusAtPoint(i):F1} m at {analysis.DistanceOfPoint(i):F0} m: the road mesh folds below ~9 m.");
                break;
            }
        }

        for (int i = 0; i < n; i += 3)
        {
            for (int j = i + 1; j < n; j += 3)
            {
                float along = analysis.DistanceOfPoint(j) - analysis.DistanceOfPoint(i);
                float gap = MathF.Min(along, track.Length - along);
                if (gap < SeparationAlong) continue;
                if (Vector2.DistanceSquared(pts[i], pts[j]) <= MinSeparation * MinSeparation)
                {
                    problems.Add($"Track parts at {analysis.DistanceOfPoint(i):F0} m and {analysis.DistanceOfPoint(j):F0} m are too close.");
                    return problems;
                }
            }
        }

        return problems;
    }

    /// <summary>Everything: shape, start, and the features.</summary>
    public static List<string> Problems(Track track, bool requireStartStraight = true)
    {
        var analysis = TrackAnalysis.Of(track);
        List<string> problems = ShapeProblems(track, analysis);
        float hw = track.HalfWidth;
        TrackFeatures f = track.Features;

        // The grid stands up to ~24 m behind the line; it must all be on the straight.
        if (requireStartStraight)
        {
            for (float d = -26f; d <= 10f; d += 2f)
            {
                if (MathF.Abs(analysis.CurvatureAt(d)) > 1f / 45f)
                {
                    problems.Add($"The start grid is not on a straight (bend at {track.Wrap(d):F0} m).");
                    break;
                }
            }
        }

        void Lateral(string what, float min, float max)
        {
            if (min < -hw - 0.01f || max > hw + 0.01f || min >= max) problems.Add($"{what} is off the road ({min:F1}..{max:F1}).");
        }

        // Solid things across the road may not overlap each other.
        var solid = new List<(string What, float Start, float Length)>();
        foreach (BoostPad p in f.BoostPads)
        {
            Lateral("Boost pad", p.MinLateral, p.MaxLateral);
            solid.Add(("boost pad", p.Distance, p.Length));
        }

        foreach (Ramp r in f.Ramps)
        {
            Lateral("Ramp", r.MinLateral, r.MaxLateral);
            solid.Add(("ramp", r.Distance, r.Depth));
        }

        foreach (Narrowing nw in f.Narrowings)
        {
            Lateral("Narrowing gap", nw.GapCenter - nw.GapWidth / 2f, nw.GapCenter + nw.GapWidth / 2f);
            solid.Add(("narrowing", nw.Start - nw.Taper, nw.End - nw.Start + 2f * nw.Taper));
        }

        foreach (Bridge b in f.Bridges)
        {
            Lateral("Bridge", b.MinLateral, b.MaxLateral);
            solid.Add(("bridge", b.Start, b.End - b.Start));
        }

        foreach (SurfacePatch s in f.Surfaces)
        {
            Lateral("Surface", s.MinLateral, s.MaxLateral);
            solid.Add(("surface", s.Distance, s.Length));
        }

        foreach (ItemBoxRow row in f.ItemBoxRows)
        {
            foreach (float l in row.Laterals) Lateral("Gift box", l - TrackFeatures.ItemBoxRadius, l + TrackFeatures.ItemBoxRadius);
            solid.Add(("gift boxes", row.Distance - 1f, 2f));
        }

        if (f.Crossing is { } crossing)
        {
            solid.Add(("crossing", crossing.Distance - crossing.HalfDepth, crossing.HalfDepth * 2f));
            if (!RailsClear(track, crossing.Distance)) problems.Add($"The train rails at {crossing.Distance:F0} m run across another part of the track.");
        }

        for (int i = 0; i < solid.Count; i++)
        {
            for (int j = i + 1; j < solid.Count; j++)
            {
                if (Overlap(track, solid[i].Start, solid[i].Length, solid[j].Start, solid[j].Length, 0f))
                {
                    problems.Add($"The {solid[i].What} at {track.Wrap(solid[i].Start):F0} m overlaps the {solid[j].What} at {track.Wrap(solid[j].Start):F0} m.");
                }
            }
        }

        return problems;
    }

    /// <summary>Whether rails straight across the road at a distance stay clear of every other part of the track.</summary>
    public static bool RailsClear(Track track, float distance, float extraMargin = 0f)
    {
        (Vector2 p, Vector2 t) = track.SampleAt(distance);
        var across = new Vector2(-t.Y, t.X);
        float margin = track.HalfWidth + 4f + extraMargin;
        for (float s = margin; s <= RailReach; s += 2f)
        {
            if (MathF.Abs(track.Query(p + across * s).Lateral) < margin) return false;
            if (MathF.Abs(track.Query(p - across * s).Lateral) < margin) return false;
        }

        return true;
    }

    /// <summary>Whether two stretches of track (start + length, wrapping) come within <paramref name="margin"/> of each other.</summary>
    public static bool Overlap(Track track, float startA, float lengthA, float startB, float lengthB, float margin)
    {
        float a = startA - margin;
        float la = lengthA + 2f * margin;
        return TrackFeatures.DistanceInto(track, a, startB) < la || TrackFeatures.DistanceInto(track, startB, a) < lengthB;
    }
}
