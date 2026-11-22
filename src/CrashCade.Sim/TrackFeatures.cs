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
/// A narrow bridge with no rails over something you don't want to drive in (the spaghetti dish in the
/// kitchen). Between <see cref="Start"/> and <see cref="End"/> only the deck of <see cref="Width"/> metres,
/// centred on <see cref="Center"/>, holds a car up: off the edge it falls in and is put back on the deck.
/// </summary>
public readonly record struct Bridge(float Start, float End, float Center, float Width)
{
    public float MinLateral => Center - Width / 2f;
    public float MaxLateral => Center + Width / 2f;
}

/// <summary>
/// A plughole in the bathroom floor at <see cref="Distance"/>, <see cref="Lateral"/>. Within <see cref="Radius"/>
/// the swirl pulls a car in and round; driving over the middle (<see cref="CoreRadius"/>) spins it.
/// </summary>
public readonly record struct Drain(float Distance, float Lateral, float Radius)
{
    public const float CoreRadius = 1.3f;
}

/// <summary>A shower over the road from <see cref="Start"/> to <see cref="End"/>. It runs on a schedule (<see cref="Hazards.Shower"/>).</summary>
public readonly record struct Shower(float Start, float End);

/// <summary>
/// Where the track crosses itself: the pass at <see cref="Center"/> goes up over the pass at
/// <see cref="LowerCenter"/> on a raised road. It climbs over <see cref="Ramp"/> metres, runs level at
/// <see cref="Height"/> over the crossing, and comes down again; <see cref="HalfLength"/> is half the whole stretch.
/// </summary>
public readonly record struct Overpass(float Center, float LowerCenter, float HalfLength, float Ramp, float Height)
{
    public const float DefaultHeight = 4.5f;
    public const float DefaultRamp = 24f;

    public float Start => Center - HalfLength;
    public float Length => HalfLength * 2f;

    /// <summary>Road height at <paramref name="into"/> metres past <see cref="Start"/> (0 outside).</summary>
    public float HeightAt(float into)
    {
        if (into < 0f || into > Length) return 0f;
        float edge = MathF.Min(into, Length - into);
        if (edge >= Ramp) return Height;
        float t = edge / Ramp;
        return Height * t * t * (3f - 2f * t);
    }
}

/// <summary>
/// A tunnel through a hill from <see cref="Start"/> to <see cref="End"/>. Its walls are round: a car is pushed back
/// towards the middle instead of slamming into them.
/// </summary>
public readonly record struct Tunnel(float Start, float End)
{
    /// <summary>How far in from each wall the round part of the tube begins.</summary>
    public const float CurveWidth = 3f;
}

/// <summary>A sand castle on the road. A car through it slows and skids; it crumbles and is built again a while later.</summary>
public readonly record struct SandCastle(float Distance, float Lateral)
{
    public const float Radius = 1.5f;
}

/// <summary>
/// A water channel the children dug across the road, <see cref="Width"/> metres along it, with a ramp just before:
/// jump it, or splash through and lose speed.
/// </summary>
public readonly record struct WaterChannel(float Distance, float Width);

/// <summary>
/// Where the toy digger works: it comes now and then (<see cref="Hazards.Digger"/>) and dumps a heap of sand over one
/// half of the road, <see cref="Length"/> metres from <see cref="Distance"/>. Driving through the heap is like syrup.
/// </summary>
public readonly record struct DiggerSpot(float Distance, float Length);

public enum SurfaceKind : byte
{
    /// <summary>Butter: slippery, the car slides as after a bump.</summary>
    Butter,

    /// <summary>Syrup: sticky, the car slows right down.</summary>
    Syrup,

    /// <summary>A cheese grater lying on the road: it rattles the car and holds it back, less than syrup.</summary>
    Grater,

    /// <summary>Soap suds on the bathroom floor: slippery like butter, a little worse.</summary>
    Soap,
}

/// <summary>A patch on the road that changes the grip. Covers the same kind of area as a <see cref="BoostPad"/>.</summary>
public readonly record struct SurfacePatch(SurfaceKind Kind, float Distance, float Length, float MinLateral, float MaxLateral)
{
    public float CenterLateral => (MinLateral + MaxLateral) / 2f;
    public float Width => MaxLateral - MinLateral;
}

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
    public List<Bridge> Bridges { get; init; } = [];
    public List<SurfacePatch> Surfaces { get; init; } = [];
    public List<Drain> Drains { get; init; } = [];
    public List<Shower> Showers { get; init; } = [];
    public List<Overpass> Overpasses { get; init; } = [];
    public List<Tunnel> Tunnels { get; init; } = [];
    public List<SandCastle> Castles { get; init; } = [];
    public List<WaterChannel> Channels { get; init; } = [];
    public List<DiggerSpot> Diggers { get; init; } = [];

    public static TrackFeatures None { get; } = new();

    /// <summary>World position of a sand castle.</summary>
    public static Vector2 CastlePosition(Track track, SandCastle castle)
    {
        (Vector2 p, Vector2 t) = track.SampleAt(castle.Distance);
        return p + new Vector2(-t.Y, t.X) * castle.Lateral;
    }

    /// <summary>The water channel a track distance is in, if any.</summary>
    public WaterChannel? ChannelAt(Track track, float distance)
    {
        foreach (WaterChannel c in Channels)
        {
            if (DistanceInto(track, c.Distance - c.Width / 2f, distance) <= c.Width) return c;
        }

        return null;
    }

    /// <summary>Height of the road surface at a distance along the track: above 0 on an overpass.</summary>
    public float RoadHeightAt(Track track, float distance)
    {
        float height = 0f;
        foreach (Overpass o in Overpasses) height = MathF.Max(height, o.HeightAt(DistanceInto(track, o.Start, distance)));
        return height;
    }

    /// <summary>The tunnel a track distance is in, if any.</summary>
    public Tunnel? TunnelAt(Track track, float distance)
    {
        foreach (Tunnel tunnel in Tunnels)
        {
            if (DistanceInto(track, tunnel.Start, distance) <= tunnel.End - tunnel.Start) return tunnel;
        }

        return null;
    }

    /// <summary>World position of a drain's middle.</summary>
    public static Vector2 DrainPosition(Track track, Drain drain)
    {
        (Vector2 p, Vector2 t) = track.SampleAt(drain.Distance);
        return p + new Vector2(-t.Y, t.X) * drain.Lateral;
    }

    /// <summary>Whether a track distance is under a shower.</summary>
    public bool UnderShower(Track track, float distance)
    {
        foreach (Shower shower in Showers)
        {
            if (DistanceInto(track, shower.Start, distance) <= shower.End - shower.Start) return true;
        }

        return false;
    }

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

    /// <summary>The bridge a track distance is on, if any.</summary>
    public Bridge? BridgeAt(Track track, float distance)
    {
        foreach (Bridge bridge in Bridges)
        {
            if (DistanceInto(track, bridge.Start, distance) <= bridge.End - bridge.Start) return bridge;
        }

        return null;
    }

    /// <summary>Where a car can safely be across the road: between the walls, and on the deck of a bridge.</summary>
    public (float Min, float Max) SafeSpanAt(Track track, float distance)
    {
        (float min, float max, _, _) = WallsAt(track, distance);
        if (BridgeAt(track, distance) is { } bridge)
        {
            min = MathF.Max(min, bridge.MinLateral);
            max = MathF.Min(max, bridge.MaxLateral);
        }

        return (min, max);
    }

    /// <summary>The surface patch at a spot on the road, if any.</summary>
    public SurfaceKind? SurfaceAt(Track track, float distance, float lateral)
    {
        foreach (SurfacePatch patch in Surfaces)
        {
            if (lateral < patch.MinLateral || lateral > patch.MaxLateral) continue;
            if (DistanceInto(track, patch.Distance, distance) > patch.Length) continue;
            return patch.Kind;
        }

        return null;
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
