using System.Numerics;

namespace CrashCade.Sim;

/// <summary>
/// An arrow strip on the road that kicks a car into a boost. Covers track distance
/// [<see cref="Distance"/>, <see cref="Distance"/> + <see cref="Length"/>] and lateral [<see cref="MinLateral"/>, <see cref="MaxLateral"/>].
/// </summary>
public readonly record struct BoostPad(float Distance, float Length, float MinLateral, float MaxLateral)
{
    public float CenterLateral => (MinLateral + MaxLateral) / 2f;
    public float Width => MaxLateral - MinLateral;
}

/// <summary>
/// Toy blocks that pinch the road down to a gap of <see cref="GapWidth"/> centred on <see cref="GapCenter"/>
/// between <see cref="Start"/> and <see cref="End"/>. The blocks slope in and out over <see cref="Taper"/>
/// metres: a car that lines up slips through, one that doesn't scrapes or slams into the block faces.
/// </summary>
public readonly record struct Narrowing(float Start, float End, float GapCenter, float GapWidth, float Taper);

/// <summary>A ramp (a book lying on the road) at <see cref="Distance"/>. Cars crossing it at speed fly a short way.</summary>
public readonly record struct Ramp(float Distance, float Depth, float MinLateral, float MaxLateral)
{
    public float CenterLateral => (MinLateral + MaxLateral) / 2f;
    public float Width => MaxLateral - MinLateral;
}

/// <summary>A row of gift boxes across the road. Driving through one gives an item.</summary>
public readonly record struct ItemBoxRow(float Distance, float[] Laterals);

/// <summary>Where the toy train crosses the road. While a train passes, the crossing is closed.</summary>
public readonly record struct RailCrossing(float Distance, float HalfDepth);

/// <summary>Stretches of track where the big ball may roll across.</summary>
public readonly record struct TrackRange(float Start, float End);

/// <summary>
/// Everything placed on a track beyond its walls: boost pads, narrowings, ramps, item boxes, the train
/// crossing and where the ball can roll. Fixed per layout, so every player's game has the same.
/// </summary>
public sealed class TrackFeatures
{
    public const float ItemBoxRadius = 0.9f;

    public List<BoostPad> BoostPads { get; init; } = [];
    public List<Narrowing> Narrowings { get; init; } = [];
    public List<Ramp> Ramps { get; init; } = [];
    public List<ItemBoxRow> ItemBoxRows { get; init; } = [];
    public RailCrossing? Crossing { get; init; }
    public List<TrackRange> BallRanges { get; init; } = [];

    public static TrackFeatures None { get; } = new();

    /// <summary>
    /// The drivable lateral span at a track distance: [-half width, +half width] except inside a narrowing.
    /// Also returns how fast each wall moves sideways per metre along the track (non-zero on the tapers),
    /// so collisions can use the real direction of a sloping block face.
    /// </summary>
    public (float Min, float Max, float MinSlope, float MaxSlope) WallsAt(Track track, float distance)
    {
        float min = -track.HalfWidth;
        float max = track.HalfWidth;
        float minSlope = 0f;
        float maxSlope = 0f;

        foreach (Narrowing n in Narrowings)
        {
            float d = DistanceInto(track, n.Start - n.Taper, distance);
            float span = n.End - n.Start + 2f * n.Taper;
            if (d < 0f || d > span) continue;

            // 0 → 1 over the taper in, 1 in the gap, 1 → 0 over the taper out.
            float blend;
            float blendSlope;
            if (d < n.Taper)
            {
                blend = d / n.Taper;
                blendSlope = 1f / n.Taper;
            }
            else if (d > span - n.Taper)
            {
                blend = (span - d) / n.Taper;
                blendSlope = -1f / n.Taper;
            }
            else
            {
                blend = 1f;
                blendSlope = 0f;
            }

            float gapMin = n.GapCenter - n.GapWidth / 2f;
            float gapMax = n.GapCenter + n.GapWidth / 2f;
            float nMin = min + (gapMin - min) * blend;
            float nMax = max + (gapMax - max) * blend;
            if (nMin > min)
            {
                min = nMin;
                minSlope = (gapMin + track.HalfWidth) * blendSlope;
            }

            if (nMax < max)
            {
                max = nMax;
                maxSlope = (gapMax - track.HalfWidth) * blendSlope;
            }
        }

        return (min, max, minSlope, maxSlope);
    }

    /// <summary>World position of item box <paramref name="index"/> in a row.</summary>
    public static Vector2 BoxPosition(Track track, ItemBoxRow row, int index)
    {
        (Vector2 p, Vector2 t) = track.SampleAt(row.Distance);
        return p + new Vector2(-t.Y, t.X) * row.Laterals[index];
    }

    /// <summary>How far <paramref name="distance"/> lies past <paramref name="start"/> along the track, in [0, length).</summary>
    public static float DistanceInto(Track track, float start, float distance)
    {
        float d = (distance - start) % track.Length;
        return d < 0f ? d + track.Length : d;
    }

    /// <summary>Signed shortest distance from <paramref name="from"/> to <paramref name="to"/> along the track (wraps).</summary>
    public static float Delta(Track track, float from, float to)
    {
        float d = DistanceInto(track, from, to);
        return d > track.Length / 2f ? d - track.Length : d;
    }
}
