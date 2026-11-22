using System.Numerics;

namespace CrashCade.Sim;

public enum TrainPhase : byte
{
    /// <summary>No train: the crossing is open.</summary>
    Idle,

    /// <summary>Bells and flashing lights, the barriers come down. Still open.</summary>
    Warning,

    /// <summary>The train is passing: the crossing is closed.</summary>
    Closed,
}

/// <summary>The train at one moment. <see cref="Progress"/> runs 0 → 1 over the phase.</summary>
public readonly record struct TrainState(TrainPhase Phase, float Progress, int Direction);

public enum ShowerPhase : byte
{
    Off,

    /// <summary>Dripping: it is about to come on.</summary>
    Dripping,

    /// <summary>Running: the road under it is wet and slippery.</summary>
    On,
}

/// <summary>The bathroom shower at one moment. <see cref="Progress"/> runs 0 → 1 over the phase.</summary>
public readonly record struct ShowerState(ShowerPhase Phase, float Progress);

public enum DiggerPhase : byte
{
    Away,

    /// <summary>Driving in from the side of the road, beeping.</summary>
    Arriving,

    /// <summary>Tipping its bucket: the heap grows.</summary>
    Dumping,

    /// <summary>The heap lies on the road (deep sand) and the digger waits beside it.</summary>
    Heap,

    /// <summary>Smoothing the heap away and driving off.</summary>
    Leaving,
}

/// <summary>
/// The sandbox digger at one moment: phase, progress 0 → 1 through it, and which half of the road the heap covers
/// (<see cref="Side"/> +1 right, -1 left).
/// </summary>
public readonly record struct DiggerState(DiggerPhase Phase, float Progress, int Side)
{
    /// <summary>The heap slows cars: while dumping (once half done), while it lies there, and until half smoothed away.</summary>
    public bool HeapOnRoad => Phase == DiggerPhase.Heap || (Phase == DiggerPhase.Dumping && Progress > 0.5f) || (Phase == DiggerPhase.Leaving && Progress < 0.5f);
}

/// <summary>The big ball rolling across the road, if one is out.</summary>
/// <param name="Start">When this ball set off: tells one ball from the next.</param>
public readonly record struct BallState(Vector2 Position, Vector2 Velocity, float Radius, float RollAngle, float Start = 0f);

/// <summary>
/// The random events of a race (the toy train and the rolling ball), worked out from the race time and a
/// seed only. Every player's game gets the same seed from the host, so they all see the same events at the
/// same race time without sending anything during the race.
/// </summary>
public sealed class Hazards
{
    public const float TrainWarningTime = 3f;
    public const float TrainClosedTime = 4.5f;
    public const float BallRadius = 2f;

    /// <summary>How far beyond the road edge the ball starts and ends.</summary>
    private const float BallMargin = 7f;

    private readonly Track _track;
    private readonly List<(float Start, int Direction)> _trains = [];
    private readonly List<(float Start, float Distance, int Side, float Speed)> _balls = [];

    public Hazards(Track track, int seed)
    {
        _track = track;
        Seed = seed;
        var rng = new SplitMix(seed);

        if (track.Features.Crossing.HasValue)
        {
            float t = 18f + rng.NextFloat() * 10f;
            for (int i = 0; i < 60; i++)
            {
                _trains.Add((t, rng.NextFloat() < 0.5f ? -1 : 1));
                t += TrainWarningTime + TrainClosedTime + 24f + rng.NextFloat() * 16f;
            }
        }

        List<TrackRange> ranges = track.Features.BallRanges;
        if (ranges.Count > 0)
        {
            float t = 10f + rng.NextFloat() * 8f;
            for (int i = 0; i < 120; i++)
            {
                TrackRange range = ranges[(int)(rng.NextFloat() * ranges.Count) % ranges.Count];
                float distance = range.Start + rng.NextFloat() * (range.End - range.Start);
                _balls.Add((t, distance, rng.NextFloat() < 0.5f ? -1 : 1, 10f + rng.NextFloat() * 3f));
                t += 13f + rng.NextFloat() * 10f;
            }
        }

        if (track.Features.Diggers.Count > 0) PlanDigger(seed);

        // Its own random stream, so the train and ball schedules of older tracks stay as they were.
        if (track.Features.Showers.Count > 0)
        {
            var showerRng = new SplitMix(seed ^ 0x5EED5);
            float t = 6f + showerRng.NextFloat() * 6f;
            for (int i = 0; i < 150; i++)
            {
                _showers.Add(t);
                t += ShowerDripTime + ShowerOnTime + 4f + showerRng.NextFloat() * 6f;
            }
        }
    }

    public const float DiggerArriveTime = 2.2f;
    public const float DiggerDumpTime = 1.4f;
    public const float DiggerHeapTime = 6f;
    public const float DiggerLeaveTime = 1.8f;
    private readonly List<(float Start, int Side)> _diggers = [];

    private void PlanDigger(int seed)
    {
        var rng = new SplitMix(seed ^ 0xD1661);
        float t = 12f + rng.NextFloat() * 8f;
        for (int i = 0; i < 100; i++)
        {
            _diggers.Add((t, rng.NextFloat() < 0.5f ? -1 : 1));
            t += DiggerArriveTime + DiggerDumpTime + DiggerHeapTime + DiggerLeaveTime + 8f + rng.NextFloat() * 10f;
        }
    }

    public DiggerState Digger(float time)
    {
        foreach ((float start, int side) in _diggers)
        {
            if (time < start) break;
            float into = time - start;
            if (into < DiggerArriveTime) return new DiggerState(DiggerPhase.Arriving, into / DiggerArriveTime, side);
            into -= DiggerArriveTime;
            if (into < DiggerDumpTime) return new DiggerState(DiggerPhase.Dumping, into / DiggerDumpTime, side);
            into -= DiggerDumpTime;
            if (into < DiggerHeapTime) return new DiggerState(DiggerPhase.Heap, into / DiggerHeapTime, side);
            into -= DiggerHeapTime;
            if (into < DiggerLeaveTime) return new DiggerState(DiggerPhase.Leaving, into / DiggerLeaveTime, side);
        }

        return new DiggerState(DiggerPhase.Away, 0f, 1);
    }

    public const float ShowerDripTime = 1.6f;
    public const float ShowerOnTime = 5.5f;
    private readonly List<float> _showers = [];

    public ShowerState Shower(float time)
    {
        foreach (float start in _showers)
        {
            if (time < start) break;
            float into = time - start;
            if (into < ShowerDripTime) return new ShowerState(ShowerPhase.Dripping, into / ShowerDripTime);
            if (into < ShowerDripTime + ShowerOnTime) return new ShowerState(ShowerPhase.On, (into - ShowerDripTime) / ShowerOnTime);
        }

        return default;
    }

    public int Seed { get; }

    public TrainState Train(float time)
    {
        foreach ((float start, int direction) in _trains)
        {
            if (time < start) break;
            float into = time - start;
            if (into < TrainWarningTime) return new TrainState(TrainPhase.Warning, into / TrainWarningTime, direction);
            if (into < TrainWarningTime + TrainClosedTime)
            {
                return new TrainState(TrainPhase.Closed, (into - TrainWarningTime) / TrainClosedTime, direction);
            }
        }

        return new TrainState(TrainPhase.Idle, 0f, 1);
    }

    /// <summary>The ball rolling at <paramref name="time"/>, or null if none is out.</summary>
    public BallState? Ball(float time)
    {
        float travel = 2f * (_track.HalfWidth + BallMargin);
        foreach ((float start, float distance, int side, float speed) in _balls)
        {
            if (time < start) break;
            float into = time - start;
            if (into * speed > travel) continue;

            (Vector2 p, Vector2 t) = _track.SampleAt(distance);
            Vector2 across = new Vector2(-t.Y, t.X) * side;
            float lateral = -travel / 2f + into * speed;
            return new BallState(p + across * lateral, across * speed, BallRadius, into * speed / BallRadius, start);
        }

        return null;
    }

    /// <summary>The ball (if any) about to come: where and when, for a warning marker.</summary>
    public (Vector2 Position, float In)? NextBall(float time, float warning)
    {
        foreach ((float start, float distance, int side, float _) in _balls)
        {
            if (start < time) continue;
            if (start - time > warning) return null;
            (Vector2 p, Vector2 t) = _track.SampleAt(distance);
            return (p + new Vector2(-t.Y, t.X) * side * -(_track.HalfWidth + 1f), start - time);
        }

        return null;
    }

    /// <summary>Small deterministic random generator: the same on every machine and .NET version.</summary>
    private struct SplitMix(int seed)
    {
        private ulong _state = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 1;

        public float NextFloat()
        {
            ulong z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 40) / (float)(1UL << 24);
        }
    }
}
