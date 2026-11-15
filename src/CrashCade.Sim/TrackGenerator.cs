using System.Numerics;

namespace CrashCade.Sim;

/// <summary>
/// A small deterministic random generator (SplitMix64) for the track generator. Not <see cref="Random"/>: its
/// sequence is ours, so a track code gives the same track in every build.
/// </summary>
public struct TrackRandom(ulong seed)
{
    private ulong _state = seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL;

    public ulong NextULong()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>[0, 1).</summary>
    public float Float() => (NextULong() >> 40) / (float)(1UL << 24);

    public float Range(float min, float max) => min + (max - min) * Float();

    /// <summary>[0, n).</summary>
    public int Int(int n) => (int)(NextULong() % (ulong)n);

    public bool Chance(float p) => Float() < p;

    public int Sign() => Chance(0.5f) ? 1 : -1;

    public T Pick<T>(IReadOnlyList<T> items) => items[Int(items.Count)];
}

/// <summary>
/// Makes a random track for a theme from a seed. The same seed always gives the same track (as long as
/// <see cref="Version"/> is unchanged), so a <see cref="TrackCode"/> is enough to drive it again.
/// <para>
/// Shape: points at uneven angles around a centre with smoothly varying distance, a few pulled in to make
/// hairpins and S-bends, stretched a little sideways, smoothed (Catmull-Rom) and scaled to a lap of 620–740 m.
/// Such a loop never crosses itself. Shapes that fail <see cref="TrackValidator"/> are thrown away and the
/// next attempt (still from the same seed) is tried. The start goes in the middle of the longest straight.
/// </para>
/// <para>
/// Features follow rules taken from the hand-made tracks: gift boxes after the start and around half way,
/// boost pads out of corners onto straights on the inside line, a ramp on one lane (often with a boost pad
/// lined up before it), a narrowing on a straight, the ball on straights; the playroom gets the train crossing,
/// the kitchen a bridge (with a boost pad lined up before it), butter on the inside of corners and syrup on the outside.
/// </para>
/// </summary>
public static class TrackGenerator
{
    /// <summary>
    /// Bump whenever a change would make an existing seed give a different track: saved codes carry the version,
    /// and a code from another version can't be built here (it still races online: the host sends the track).
    /// </summary>
    public const byte Version = 1;

    public const float Width = 16f;
    public const float MinLength = 620f;
    public const float MaxLength = 740f;
    private const int MaxAttempts = 400;

    /// <summary>The track for a seed. Falls back to the theme's classic track if no attempt works (the tests make sure that never happens).</summary>
    public static Track Generate(TrackTheme theme, uint seed)
    {
        seed &= TrackCode.SeedMask;
        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            Track? track = TryGenerate(theme, seed, attempt);
            if (track != null) return track;
        }

        return TrackLayouts.Create(theme == TrackTheme.Kitchen ? TrackId.Kitchen : TrackId.Toybox);
    }

    /// <summary>One attempt; null if it didn't give a good track. Public for the tests and the track gallery.</summary>
    public static Track? TryGenerate(TrackTheme theme, uint seed, int attempt, Action<string>? rejected = null)
    {
        Track? Reject(string why)
        {
            rejected?.Invoke(why);
            return null;
        }

        var rng = new TrackRandom(((ulong)seed << 16) ^ (ulong)attempt ^ ((ulong)theme << 48));
        Vector2[] points = Shape(ref rng);

        // Scale to the lap length we want (Catmull-Rom scales with its points), ease kinks, scale again.
        float length = rng.Range(MinLength, MaxLength);
        Track track = Relax(Scaled(points, length));
        track = Track.FromControlPoints(Scaled(track.ControlPoints!, length), Width);
        var analysis = TrackAnalysis.Of(track);
        if (TrackValidator.ShapeProblems(track, analysis) is [var shape, ..]) return Reject("shape: " + shape.Split(' ')[0] + " " + shape.Split(' ')[1]);

        // The start in the middle of the longest straight, as a new control point at the front.
        if (analysis.Straights.Count == 0 || analysis.Straights[0].Length < 70f) return Reject("no start straight");
        points = StartAt(track, track.ControlPoints!, analysis.Straights[0].Middle);
        track = Relax(points);
        analysis = TrackAnalysis.Of(track);
        if (track.Length < MinLength - 20f || track.Length > MaxLength + 20f) return Reject("length after start");
        if (TrackValidator.ShapeProblems(track, analysis).Count > 0) return Reject("shape after start");

        TrackFeatures? features = new FeaturePlacer(track, analysis, theme, rng).Place();
        if (features == null) return Reject(theme == TrackTheme.Kitchen ? "no bridge" : "no crossing");

        track.Features = features;
        track.Code = TrackCode.Generated(theme, seed);
        return TrackValidator.Problems(track) is [var problem, ..] ? Reject("features: " + problem) : track;
    }

    /// <summary>A closed clockwise loop of control points around the origin, roughly 100 m across.</summary>
    private static Vector2[] Shape(ref TrackRandom rng)
    {
        int n = 10 + rng.Int(7);
        float step = MathF.Tau / n;
        float turn = rng.Range(0f, MathF.Tau);

        // How much the loop wobbles differs from track to track: some are calm, some restless.
        float wobble = rng.Range(0.15f, 0.4f);
        var radius = new float[n];
        for (int i = 0; i < n; i++) radius[i] = 1f + rng.Range(-wobble, wobble);

        // Smooth the radii a little, so the loop wobbles instead of zig-zagging.
        var smooth = new float[n];
        for (int i = 0; i < n; i++) smooth[i] = 0.2f * radius[(i - 1 + n) % n] + 0.6f * radius[i] + 0.2f * radius[(i + 1) % n];

        // Pull points in: a deep dent makes a hairpin pocket, two close together an S-bend.
        int dents = 1 + rng.Int(3);
        for (int k = 0; k < dents; k++) smooth[rng.Int(n)] *= rng.Range(0.3f, 0.6f);

        float stretch = rng.Range(1.0f, 1.45f);
        var points = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            // Increasing angle with Y down the screen is clockwise, the driving direction of every track.
            float angle = turn + i * step + rng.Range(-0.3f, 0.3f) * step;
            float r = 100f * smooth[i];
            points[i] = new Vector2(MathF.Cos(angle) * r * stretch, MathF.Sin(angle) * r);
        }

        return points;
    }

    /// <summary>The control points scaled about the origin so the smoothed lap is <paramref name="length"/> long (quantized).</summary>
    private static Vector2[] Scaled(Vector2[] points, float length)
    {
        float scale = length / Track.FromControlPoints(points, Width).Length;
        var scaled = new Vector2[points.Length];
        for (int i = 0; i < points.Length; i++) scaled[i] = Quantize(points[i] * scale);
        return scaled;
    }

    /// <summary>
    /// Eases corners that are too tight for the road mesh: the control point nearest each too-sharp bend moves a
    /// bit towards the middle of its neighbours, until every bend is wide enough (or we give up and the
    /// validator throws the shape away). Keeps the character of the shape, loses only the kinks.
    /// </summary>
    private static Track Relax(Vector2[] points)
    {
        const float wanted = TrackValidator.MinCurveRadius + 3f;
        points = (Vector2[])points.Clone();
        Track track = Track.FromControlPoints(points, Width);
        int n = points.Length;
        for (int round = 0; round < 40; round++)
        {
            var analysis = TrackAnalysis.Of(track);
            if (analysis.MinRadius > wanted) break;

            var distances = new float[n];
            for (int i = 0; i < n; i++) distances[i] = track.Query(points[i]).Distance;
            var ease = new bool[n];
            for (int k = 0; k < track.Points.Length; k++)
            {
                if (analysis.RadiusAtPoint(k) > wanted) continue;
                float d = analysis.DistanceOfPoint(k);
                int nearest = 0;
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    float gap = MathF.Abs(TrackFeatures.Delta(track, distances[i], d));
                    if (gap < best)
                    {
                        best = gap;
                        nearest = i;
                    }
                }

                ease[nearest] = true;
            }

            var eased = (Vector2[])points.Clone();
            for (int i = 0; i < n; i++)
            {
                if (!ease[i]) continue;
                Vector2 middle = (points[(i - 1 + n) % n] + points[(i + 1) % n]) / 2f;
                eased[i] = Quantize(Vector2.Lerp(points[i], middle, 0.3f));
            }

            Array.Copy(eased, points, n);
            track = Track.FromControlPoints(points, Width);
        }

        return track;
    }

    /// <summary>Inserts the centreline point at <paramref name="distance"/> as a control point and makes it the first.</summary>
    private static Vector2[] StartAt(Track track, Vector2[] points, float distance)
    {
        distance = track.Wrap(distance);
        (Vector2 start, _) = track.SampleAt(distance);
        int n = points.Length;

        // Control points lie on the curve, in driving order from distance 0.
        int after = n;
        for (int i = 1; i < n; i++)
        {
            if (track.Query(points[i]).Distance > distance)
            {
                after = i;
                break;
            }
        }

        var list = new List<Vector2>(points);
        list.Insert(after, Quantize(start));
        var rotated = new Vector2[n + 1];
        for (int i = 0; i <= n; i++) rotated[i] = list[(after + i) % (n + 1)];
        return rotated;
    }

    /// <summary>Half-metre steps: the shape stays the same on every machine even if sine and cosine differ in the last bit.</summary>
    private static Vector2 Quantize(Vector2 p) => new(MathF.Round(p.X * 2f) / 2f, MathF.Round(p.Y * 2f) / 2f);

    /// <summary>Places a theme's features on a track, keeping them apart. Null if a must-have (bridge, crossing) found no room.</summary>
    private sealed class FeaturePlacer(Track track, TrackAnalysis analysis, TrackTheme theme, TrackRandom rng)
    {
        private const float Margin = 6f;
        private const float MinBridgeStart = 190f;
        private static readonly float[] BoxLanes = [-5.4f, -1.8f, 1.8f, 5.4f];

        private readonly List<(float Start, float Length)> _taken = [];
        private readonly List<(float Start, float Length)> _noBall = [];
        private TrackRandom _rng = rng;
        private readonly float _hw = track.HalfWidth;

        private readonly List<BoostPad> _pads = [];
        private readonly List<Ramp> _ramps = [];
        private readonly List<Narrowing> _narrowings = [];
        private readonly List<ItemBoxRow> _rows = [];
        private readonly List<Bridge> _bridges = [];
        private readonly List<SurfacePatch> _surfaces = [];
        private readonly List<TrackRange> _balls = [];
        private RailCrossing? _crossing;

        public TrackFeatures? Place()
        {
            // The grid, the gantry and the spectators: nothing on the road from 35 m before the line to 22 m after.
            Take(-35f, 57f);
            _noBall.Add((-35f, 57f));

            AddRow(28f);

            if (theme == TrackTheme.Kitchen)
            {
                if (!PlaceBridge()) return null;
            }
            else if (!PlaceCrossing())
            {
                return null;
            }

            PlaceSecondRow();
            PlaceRamp();
            PlaceNarrowing();
            PlaceExitPads(2 - _pads.Count + (theme == TrackTheme.Kitchen ? 1 : 0));
            if (theme == TrackTheme.Kitchen) PlaceSurfaces();
            PlaceBallRanges();

            return new TrackFeatures
            {
                ItemBoxRows = _rows,
                BoostPads = _pads,
                Ramps = _ramps,
                Narrowings = _narrowings,
                Bridges = _bridges,
                Surfaces = _surfaces,
                Crossing = _crossing,
                BallRanges = _balls.OrderBy(b => b.Start).ToList(),
            };
        }

        private bool Free(float start, float length, float margin = Margin) =>
            _taken.All(t => !TrackValidator.Overlap(track, start, length, t.Start, t.Length, margin));

        private void Take(float start, float length) => _taken.Add((track.Wrap(start), length));

        /// <summary>
        /// The free runs of road (outside what is already taken) that bend no more than <paramref name="maxCurvature"/>
        /// (1 / radius) and are at least <paramref name="minLength"/> long, longest first. Starts at the finish line,
        /// which is always taken, so no run is cut in two.
        /// </summary>
        private List<TrackStretch> FreeRuns(float minLength, float maxCurvature = 1f / TrackAnalysis.StraightRadius)
        {
            var result = new List<TrackStretch>();
            float runStart = -1f;
            for (float d = 0f; d <= track.Length; d += 1f)
            {
                bool free = d < track.Length - 1f && MathF.Abs(analysis.CurvatureAt(d)) <= maxCurvature && Free(d, 1f, 0f);
                if (free && runStart < 0f) runStart = d;
                if (!free && runStart >= 0f)
                {
                    if (d - runStart >= minLength) result.Add(new TrackStretch(runStart, d - runStart));
                    runStart = -1f;
                }
            }

            result.Sort((a, b) => b.Length.CompareTo(a.Length));
            return result;
        }

        private void AddRow(float distance)
        {
            _rows.Add(new ItemBoxRow(track.Wrap(distance), BoxLanes));
            Take(distance - 1f, 2f);
        }

        private void AddPad(float distance, float min, float max)
        {
            _pads.Add(new BoostPad(track.Wrap(distance), 7f, min, max));
            Take(distance, 7f);
        }

        /// <summary>
        /// Kitchen: the ruler over the spaghetti on a long, nearly straight run, with a boost pad lined up before it.
        /// Not in the first <see cref="MinBridgeStart"/> metres: the pack is still bunched up there and would shove each other in.
        /// </summary>
        private bool PlaceBridge()
        {
            foreach (TrackStretch s in FreeRuns(64f, 1f / 60f))
            {
                float first = MathF.Max(s.Start, MinBridgeStart - 26f);
                float room = s.End - first;
                if (room < 62f) continue;
                float length = MathF.Round(MathF.Min(46f, room - 26f));
                float start = first + MathF.Min(26f, room - length);
                if (start + length > track.Length - 60f) continue;
                _bridges.Add(new Bridge(start, start + length, 0f, 6.5f));
                Take(start, length);
                _noBall.Add((track.Wrap(start - 10f), length + 20f));

                // Brave drivers cross at full speed.
                float pad = start - 24f;
                if (Free(pad, 7f, 2f)) AddPad(pad, -2.5f, 2.5f);
                return true;
            }

            return false;
        }

        /// <summary>Playroom: the train crossing on a straight where the rails stay clear of the rest of the track.</summary>
        private bool PlaceCrossing()
        {
            var candidates = new List<float>();
            foreach (TrackStretch s in FreeRuns(20f))
            {
                for (float d = MathF.Round(s.Start) + 8f; d <= s.End - 8f; d += 4f)
                {
                    if (Free(d - 3f, 6f) && TrackValidator.RailsClear(track, d, 2f)) candidates.Add(d);
                }
            }

            if (candidates.Count == 0) return false;
            float at = _rng.Pick(candidates);
            _crossing = new RailCrossing(track.Wrap(at), 2.2f);
            Take(at - 10f, 20f);
            _noBall.Add((track.Wrap(at - 15f), 30f));
            return true;
        }

        /// <summary>The second row of gift boxes about half way round, where the road runs fairly straight.</summary>
        private void PlaceSecondRow()
        {
            var candidates = new List<float>();
            for (float d = track.Length * 0.4f; d <= track.Length * 0.72f; d += 2f)
            {
                if (MathF.Abs(analysis.CurvatureAt(d)) < 1f / 50f && Free(d - 1f, 2f, 8f)) candidates.Add(d);
            }

            if (candidates.Count == 0)
            {
                for (float d = track.Length * 0.3f; d <= track.Length * 0.8f; d += 2f)
                {
                    if (Free(d - 1f, 2f, 8f)) candidates.Add(d);
                }
            }

            if (candidates.Count > 0) AddRow(MathF.Round(_rng.Pick(candidates)));
        }

        /// <summary>
        /// A ramp on one lane of a straight. Often a boost pad lined up on the same lane before it; in the kitchen
        /// (a cutting board) butter right after it, which a car that jumps sails over.
        /// </summary>
        private void PlaceRamp()
        {
            List<TrackStretch> straights = FreeRuns(36f, 1f / 55f);
            if (straights.Count == 0) return;
            TrackStretch s = straights[_rng.Int(Math.Min(2, straights.Count))];
            int side = _rng.Sign();
            bool combo = s.Length >= 60f && _rng.Chance(0.7f);
            float at = s.Start + (combo ? 30f : MathF.Min(14f, s.Length - 22f));
            (float min, float max) = side > 0 ? (-1f, 7f) : (-7f, 1f);
            _ramps.Add(new Ramp(track.Wrap(at), 3f, min, max));
            Take(at, 3f);

            if (combo)
            {
                float pad = at - 27f;
                if (Free(pad, 7f, 2f)) AddPad(pad, side > 0 ? 1.5f : -6.5f, side > 0 ? 6.5f : -1.5f);
            }

            if (theme == TrackTheme.Kitchen && Free(at + 5f, 12f, 1f))
            {
                _surfaces.Add(new SurfacePatch(SurfaceKind.Butter, track.Wrap(at + 5f), 12f, side > 0 ? 0f : -8f, side > 0 ? 8f : 0f));
                Take(at + 5f, 12f);
            }
            else
            {
                // Room to land.
                Take(at + 3f, 14f);
            }
        }

        /// <summary>Toy blocks (sugar cubes, tins) pinching a straight down to one car's width, just off centre.</summary>
        private void PlaceNarrowing()
        {
            List<TrackStretch> straights = FreeRuns(36f, 1f / 55f);
            if (straights.Count == 0) return;
            TrackStretch s = _rng.Pick(straights);
            float gapLength = MathF.Round(_rng.Range(14f, 16f));
            const float taper = 8f;
            float start = s.Start + taper + MathF.Round(_rng.Range(0f, s.Length - 2f * taper - gapLength - 2f));
            _narrowings.Add(new Narrowing(track.Wrap(start), track.Wrap(start) + gapLength, _rng.Sign(), 4.8f, taper));
            Take(start - taper, gapLength + 2f * taper);
            _noBall.Add((track.Wrap(start - taper), gapLength + 2f * taper));
        }

        /// <summary>Boost pads just out of corners, on the inside line, best where a straight follows.</summary>
        private void PlaceExitPads(int count)
        {
            var candidates = new List<(float At, int Inside, float Straight)>();
            foreach (TrackCorner c in analysis.Corners)
            {
                float at = c.End + 2f;
                if (!Free(at, 7f, 8f)) continue;
                float straight = analysis.StraightAt(at + 8f)?.Length ?? 0f;
                candidates.Add((at, c.Direction, straight + _rng.Range(0f, 20f)));
            }

            foreach ((float at, int inside, _) in candidates.OrderByDescending(c => c.Straight))
            {
                if (count <= 0) break;
                if (!Free(at, 7f, 8f)) continue;
                AddPad(MathF.Round(at), inside > 0 ? 1.5f : -6.5f, inside > 0 ? 6.5f : -1.5f);
                count--;
            }
        }

        /// <summary>Kitchen: butter on the inside of corners (the short way is slippery), syrup on the outside.</summary>
        private void PlaceSurfaces()
        {
            int butter = 1 + _rng.Int(2);
            int syrup = 2;
            foreach (TrackCorner c in analysis.Corners.OrderBy(_ => _rng.Float()).ToList())
            {
                if (butter > 0)
                {
                    float length = MathF.Round(_rng.Range(14f, 18f));
                    float at = c.Apex - length / 2f;
                    if (Free(at, length, 4f))
                    {
                        _surfaces.Add(new SurfacePatch(SurfaceKind.Butter, track.Wrap(at), length, c.Direction > 0 ? 0.5f : -8f, c.Direction > 0 ? 8f : -0.5f));
                        Take(at, length);
                        butter--;
                        continue;
                    }
                }

                if (syrup > 0)
                {
                    const float length = 14f;
                    float at = c.End - length;
                    if (Free(at, length, 4f))
                    {
                        _surfaces.Add(new SurfacePatch(SurfaceKind.Syrup, track.Wrap(at), length, c.Direction > 0 ? -8f : 1.5f, c.Direction > 0 ? -1.5f : 8f));
                        Take(at, length);
                        syrup--;
                    }
                }
            }
        }

        /// <summary>
        /// Four or five stretches where the ball may roll across, where the road runs fairly straight, away from the
        /// bridge, the crossing, the blocks and the start, and well apart.
        /// </summary>
        private void PlaceBallRanges()
        {
            int want = 4 + _rng.Int(2);
            var starts = new List<float>();
            for (float d = 0f; d < track.Length; d += 3f) starts.Add(d);

            // Straights first, then gentle bends, each in random order.
            foreach (float d in starts.OrderBy(d => (analysis.StraightAt(d) != null ? 0f : 1f) + _rng.Float() * 0.9f).ToList())
            {
                if (_balls.Count >= want) break;
                float length = MathF.Round(_rng.Range(22f, 40f));
                bool gentle = true;
                for (float k = 0f; k <= length && gentle; k += 3f) gentle = MathF.Abs(analysis.CurvatureAt(d + k)) < 1f / 45f;
                if (!gentle) continue;
                if (_noBall.Any(t => TrackValidator.Overlap(track, d, length, t.Start, t.Length, 4f))) continue;
                if (_balls.Any(b => TrackValidator.Overlap(track, d, length, b.Start, b.End - b.Start, 30f))) continue;
                _balls.Add(new TrackRange(d, d + length));
            }
        }
    }
}
