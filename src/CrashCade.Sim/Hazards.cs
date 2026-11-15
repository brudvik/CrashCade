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
