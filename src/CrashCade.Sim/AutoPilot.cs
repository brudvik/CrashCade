using System.Numerics;

namespace CrashCade.Sim;

public enum BotDifficulty : byte
{
    /// <summary>"Lett": slow bots that never catch up and never drop marbles. For small children.</summary>
    Easy,

    /// <summary>"Normal": a little slower than a car can go, with some catch-up.</summary>
    Normal,

    /// <summary>"Vanskelig": full speed, full catch-up, quick with items.</summary>
    Hard,
}

/// <summary>
/// How strong a car is: a multiplier on top speed and acceleration, how much of the catch-up bonus it gets,
/// and for bots whether they drop marbles and how long they hold an item. Human players use <see cref="Human"/>.
/// </summary>
public readonly record struct BotSkill(float SpeedScale, float CatchUpScale, bool DropsMarbles, float ItemDelay)
{
    public static BotSkill Human => new(1f, 1f, true, 0f);

    public static BotSkill For(BotDifficulty difficulty) => difficulty switch
    {
        BotDifficulty.Easy => new(0.82f, 0f, false, 2.5f),
        BotDifficulty.Hard => new(1.04f, 1f, true, 0.8f),
        _ => new(0.92f, 0.5f, true, 1.5f),
    };
}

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

        // Stay inside the walls, and line up early for a narrowing.
        float minLateral = -track.HalfWidth;
        float maxLateral = track.HalfWidth;
        for (float ahead = 0f; ahead <= 22f; ahead += 5.5f)
        {
            (float min, float max, _, _) = track.Features.WallsAt(track, aheadDistance + ahead);
            minLateral = MathF.Max(minLateral, min);
            maxLateral = MathF.Min(maxLateral, max);
        }

        float margin = MathF.Min(2.5f, (maxLateral - minLateral) / 2f);
        float wanted = bot.LateralOffset + bot.LineWobble * MathF.Sin(aheadDistance * 0.03f);
        float lateral = Math.Clamp(wanted, minLateral + margin, maxLateral - margin);
        target += new Vector2(-tangent.Y, tangent.X) * lateral;

        Vector2 toTarget = target - s.Position;
        float angleError = CarPhysics.WrapAngle(MathF.Atan2(toTarget.Y, toTarget.X) - s.Heading);
        float steer = Math.Clamp(angleError * 2.5f, -1f, 1f);
        float throttle = (MathF.Abs(angleError) > 0.6f && speed > 18f ? 0.3f : 1f) * bot.Throttle;

        return new CarInput(throttle, 0f, steer, false, false);
    }

    /// <summary>
    /// A bot in a world: the line-following above, plus stopping for a passing train and using items after
    /// a moment. <paramref name="cruise"/> is for cars that have finished and just roll on.
    /// </summary>
    public static CarInput Drive(RaceCar car, World world, bool cruise = false)
    {
        BotProfile bot = cruise ? car.Bot with { Throttle = 0.75f } : car.Bot;
        CarInput input = Drive(car.State, world.Track, car.TrackHint, bot);

        Track track = world.Track;
        if (track.Features.Crossing is { } crossing && world.Train.Phase != TrainPhase.Idle)
        {
            float ahead = TrackFeatures.Delta(track, car.State.TrackDistance, crossing.Distance);
            float speed = car.State.ForwardSpeed;
            float stopAt = TrackHazards.StopDistance(crossing, car.Params) + 1.5f;
            float brakingDistance = speed * speed / (2f * car.Params.BrakeDeceleration) + speed * 0.25f;
            if (ahead > 0f && ahead < stopAt + brakingDistance + 2f)
            {
                input = input with { Throttle = 0f, Brake = speed > 1f ? 1f : 0f, Steer = input.Steer * 0.3f };
            }
        }

        if (!cruise && car.State.Item != ItemKind.None && (car.State.Item != ItemKind.Marbles || car.Skill.DropsMarbles))
        {
            // Bots fire on a car-specific delay, toggling the button so each press counts.
            float delay = car.Skill.ItemDelay + (car.Id % 3) * 0.8f;
            bool fire = car.State.ItemHeldTime > delay && world.Tick % 2 == 0;
            input = input with { UseItem = fire };
        }

        return input;
    }
}
