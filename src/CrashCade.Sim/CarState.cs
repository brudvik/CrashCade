using System.Numerics;

namespace CrashCade.Sim;

/// <summary>What one player asks their car to do this tick. This is all that needs to travel over the network.</summary>
public readonly record struct CarInput(float Throttle, float Brake, float Steer, bool Drift, bool UseItem);

[Flags]
public enum CarEvents
{
    None = 0,
    DriftStarted = 1 << 0,
    BoostStarted = 1 << 1,
    WallHit = 1 << 2,
    CarHit = 1 << 3,
    LapCompleted = 1 << 4,
}

/// <summary>
/// Full simulation state of a car. World space is a 2D plane: X to the right, Y "down" the screen.
/// Heading 0 faces +X and grows clockwise on screen, so positive steer turns right.
/// </summary>
public struct CarState
{
    public Vector2 Position;
    public Vector2 Velocity;
    public float Heading;
    public float YawRate;

    public bool Drifting;
    public int DriftDirection;
    public float DriftTime;
    public float BoostTime;
    public int LastBoostTier;

    /// <summary>Distance along the track centreline, updated by <see cref="TrackCollision"/>.</summary>
    public float TrackDistance;

    /// <summary>Things that happened during the last tick (for effects and sound). Cleared every tick.</summary>
    public CarEvents Events;
    public float ImpactSpeed;

    public readonly Vector2 Forward => new(MathF.Cos(Heading), MathF.Sin(Heading));
    public readonly Vector2 Right => new(-MathF.Sin(Heading), MathF.Cos(Heading));
    public readonly float ForwardSpeed => Vector2.Dot(Velocity, Forward);
    public readonly float SideSlip => Vector2.Dot(Velocity, Right);

    public readonly int DriftTier(CarParams p) =>
        !Drifting ? 0 : DriftTime >= p.DriftTier2Time ? 2 : DriftTime >= p.DriftTier1Time ? 1 : 0;

    /// <summary>Blends two states for rendering: motion is interpolated, discrete flags come from <paramref name="b"/>.</summary>
    public static CarState Lerp(in CarState a, in CarState b, float t)
    {
        CarState result = b;
        result.Position = Vector2.Lerp(a.Position, b.Position, t);
        result.Velocity = Vector2.Lerp(a.Velocity, b.Velocity, t);
        result.Heading = a.Heading + CarPhysics.WrapAngle(b.Heading - a.Heading) * t;
        result.YawRate = a.YawRate + (b.YawRate - a.YawRate) * t;
        return result;
    }
}
