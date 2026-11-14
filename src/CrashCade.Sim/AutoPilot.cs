using System.Numerics;

namespace CrashCade.Sim;

/// <summary>
/// A very simple driver that chases a point ahead on the centreline. Used for tests, demo mode and,
/// later, as filler bots when fewer than four people are playing.
/// </summary>
public static class AutoPilot
{
    public static CarInput Drive(in CarState s, Track track, int trackHint)
    {
        TrackQuery q = track.Query(s.Position, trackHint);
        float speed = s.Velocity.Length();
        (Vector2 target, _) = track.SampleAt(q.Distance + 10f + speed * 0.5f);

        Vector2 toTarget = target - s.Position;
        float angleError = CarPhysics.WrapAngle(MathF.Atan2(toTarget.Y, toTarget.X) - s.Heading);
        float steer = Math.Clamp(angleError * 2.5f, -1f, 1f);
        float throttle = MathF.Abs(angleError) > 0.6f && speed > 18f ? 0.3f : 1f;

        return new CarInput(throttle, 0f, steer, false, false);
    }
}
