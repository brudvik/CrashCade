using System.Numerics;

namespace CrashCade.Sim;

/// <summary>How a bot drives: which line it holds, how hard it pushes and how much it weaves.</summary>
public readonly record struct BotProfile(float LateralOffset, float Throttle, float LookAhead, float LineWobble)
{
    public static BotProfile Default => new(0f, 1f, 10f, 0f);
}

/// <summary>
/// A very simple driver that chases a point ahead on the track. Used for tests, demo mode, bots in the
/// race and for cars that have finished. It never drifts, so a good human driver beats it.
/// </summary>
public static class AutoPilot
{
    public static CarInput Drive(in CarState s, Track track, int trackHint) => Drive(s, track, trackHint, BotProfile.Default);

    public static CarInput Drive(in CarState s, Track track, int trackHint, BotProfile bot)
    {
        TrackQuery q = track.Query(s.Position, trackHint);
        float speed = s.Velocity.Length();
        float aheadDistance = q.Distance + bot.LookAhead + speed * 0.5f;
        (Vector2 target, Vector2 tangent) = track.SampleAt(aheadDistance);

        float maxOffset = MathF.Max(0f, track.HalfWidth - 2.5f);
        float lateral = Math.Clamp(bot.LateralOffset + bot.LineWobble * MathF.Sin(aheadDistance * 0.03f), -maxOffset, maxOffset);
        target += new Vector2(-tangent.Y, tangent.X) * lateral;

        Vector2 toTarget = target - s.Position;
        float angleError = CarPhysics.WrapAngle(MathF.Atan2(toTarget.Y, toTarget.X) - s.Heading);
        float steer = Math.Clamp(angleError * 2.5f, -1f, 1f);
        float throttle = (MathF.Abs(angleError) > 0.6f && speed > 18f ? 0.3f : 1f) * bot.Throttle;

        return new CarInput(throttle, 0f, steer, false, false);
    }
}
