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
/// and for bots whether they drop marbles, how long they hold an item and how hard they try to steer around
/// other cars (0 = drives straight through, 1 = politely around). Human players use <see cref="Human"/>.
/// </summary>
public readonly record struct BotSkill(float SpeedScale, float CatchUpScale, bool DropsMarbles, float ItemDelay, float AvoidCars = 0f)
{
    public static BotSkill Human => new(1f, 1f, true, 0f);

    public static BotSkill For(BotDifficulty difficulty) => difficulty switch
    {
        BotDifficulty.Easy => new(0.82f, 0f, false, 2.5f, AvoidCars: 1f),
        BotDifficulty.Hard => new(1.04f, 1f, true, 0.8f),
        _ => new(0.92f, 0.5f, true, 1.6f, AvoidCars: 0.75f),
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

        // Stay inside the walls, and line up early for a narrowing or a bridge.
        float minLateral = -track.HalfWidth;
        float maxLateral = track.HalfWidth;
        for (float ahead = 0f; ahead <= 22f; ahead += 5.5f)
        {
            (float min, float max) = track.Features.SafeSpanAt(track, aheadDistance + ahead);
            minLateral = MathF.Max(minLateral, min);
            maxLateral = MathF.Min(maxLateral, max);
        }

        float margin = MathF.Min(2.5f, (maxLateral - minLateral) / 2f);
        float wanted = bot.LateralOffset + bot.LineWobble * MathF.Sin(aheadDistance * 0.03f);
        float lateral = Math.Clamp(wanted, minLateral + margin, maxLateral - margin);

        // Steer round a drain coming up: pass it on whichever side is nearer the line we want.
        foreach (Drain drain in track.Features.Drains)
        {
            float ahead = TrackFeatures.Delta(track, q.Distance, drain.Distance);
            if (ahead < -drain.Radius || ahead > 30f) continue;
            float clear = drain.Radius + 1.2f;
            if (MathF.Abs(lateral - drain.Lateral) >= clear) continue;
            float left = drain.Lateral - clear;
            float right = drain.Lateral + clear;
            bool leftFits = left >= minLateral + 1.5f;
            bool rightFits = right <= maxLateral - 1.5f;
            lateral = leftFits && (!rightFits || MathF.Abs(wanted - left) < MathF.Abs(wanted - right)) ? left : rightFits ? right : lateral;
        }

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
        if (Unstick(car, world.Track, input) is { } backOut) return backOut;

        // No dodging near a bridge: a swerve there ends in the food.
        bool nearBridge = world.Track.Features.BridgeAt(world.Track, car.State.TrackDistance + 15f) != null
            || world.Track.Features.BridgeAt(world.Track, car.State.TrackDistance) != null;
        if (!cruise && !nearBridge && car.Skill.AvoidCars > 0f) input = AvoidCars(car, world, input);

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

        // Stored boosts go on a straight bit, one press at a time.
        if (!cruise && car.State.BoostCharges > 0 && MathF.Abs(input.Steer) < 0.2f && car.State.BoostTime <= 0f && world.Tick % 2 == 1)
        {
            input = input with { Boost = true };
        }

        // Ink on the windscreen: the bot can't see where it's going and wanders.
        if (car.State.InkTime > 0f)
        {
            float wander = MathF.Sin((float)world.Tick * 0.09f + car.Id * 1.7f) * 0.2f;
            input = input with { Steer = Math.Clamp(input.Steer + wander, -1f, 1f), Throttle = input.Throttle * 0.9f };
        }

        // Now and then a toot at the car just ahead.
        if (!cruise && world.Tick % 300 == (car.Id * 47) % 300 && AnyCarWithin(car, world, 3f, 12f, 3f))
        {
            input = input with { Horn = true };
        }

        if (!cruise && car.State.Item != ItemKind.None)
        {
            // Bots fire on a car-specific delay, toggling the button so each press counts.
            float delay = car.Skill.ItemDelay + (car.Id % 3) * 0.8f;
            bool fire = car.State.ItemHeldTime > delay && world.Tick % 2 == 0 && WantsToUse(car, world, delay);
            input = input with { UseItem = fire };
        }

        return input;
    }

    /// <summary>
    /// After a spin a bot can end up nose against a wall, facing far from the way on, where driving forwards
    /// only pushes it into the wall. Stuck like that for half a second, it backs out for a second, steering the
    /// other way so the nose swings round.
    /// </summary>
    private static CarInput? Unstick(RaceCar car, Track track, CarInput forward)
    {
        if (car.BotReverseTime > 0f)
        {
            car.BotReverseTime -= World.TickDelta;
            return new CarInput(0f, 1f, -MathF.Sign(forward.Steer), false, false);
        }

        CarState s = car.State;
        (float wallMin, float wallMax, _, _) = track.Features.WallsAt(track, s.TrackDistance);
        // In a tunnel the round wall starts further in, and pushes back: stuck against it counts too.
        float reach = track.Features.TunnelAt(track, s.TrackDistance) != null ? Tunnel.CurveWidth + car.Params.Radius + 0.5f : 2.5f;
        bool atWall = s.Lateral < wallMin + reach || s.Lateral > wallMax - reach;
        (_, Vector2 tangent) = track.SampleAt(s.TrackDistance);
        // Facing far from the way on, or nosing into the wall it is against (at a standstill a car can't turn).
        float side = s.Lateral > 0f ? 1f : -1f;
        var towardsWall = new Vector2(-tangent.Y, tangent.X) * side;
        bool facingAway = Vector2.Dot(s.Forward, tangent) < 0.5f || Vector2.Dot(s.Forward, towardsWall) > 0.25f;
        bool stuck = atWall && facingAway && s.Velocity.Length() < 2f && !s.Airborne && !s.Falling;
        car.BotStuckTime = stuck ? car.BotStuckTime + World.TickDelta : 0f;
        if (car.BotStuckTime < 0.5f) return null;

        car.BotStuckTime = 0f;
        car.BotReverseTime = 1.1f;
        return new CarInput(0f, 1f, -MathF.Sign(forward.Steer), false, false);
    }

    /// <summary>
    /// Whether the gift in front of the store is worth using now. Something dropped goes in front of a car close
    /// behind (easy bots only drop it with nobody near, so it doesn't block the gifts behind it); the rubber ball
    /// waits for a car ahead in line. A gift held too long is used anyway.
    /// </summary>
    /// <summary>How far before a bridge bots keep their marbles, butter and fake gifts.</summary>
    private const float BridgeMargin = 25f;

    /// <summary>On a bridge, or within <see cref="BridgeMargin"/> before one.</summary>
    private static bool NearBridge(Track track, float distance)
    {
        for (float ahead = 0f; ahead <= BridgeMargin; ahead += 5f)
        {
            if (track.Features.BridgeAt(track, track.Wrap(distance + ahead)) != null) return true;
        }

        return false;
    }

    private static bool WantsToUse(RaceCar car, World world, float delay)
    {
        float held = car.State.ItemHeldTime;
        switch (car.State.Item)
        {
            case ItemKind.Marbles:
            case ItemKind.Butter:
            case ItemKind.FakeBox:
            case ItemKind.SandBucket:
                // Not on a bridge or just before one: a car spun there falls in, and that's no fun to watch bots do.
                if (NearBridge(world.Track, car.State.TrackDistance)) return false;
                if (!car.Skill.DropsMarbles) return !AnyCarWithin(car, world, -60f, 0f, float.MaxValue);
                return AnyCarWithin(car, world, -25f, -3f, float.MaxValue) || held > delay + 8f;
            case ItemKind.Bouncer:
                return AnyCarWithin(car, world, 6f, 55f, 2.5f) || held > delay + 8f;
            case ItemKind.Magnet:
                return AnyCarWithin(car, world, 10f, car.Params.MagnetRange * 0.8f, float.MaxValue) || held > delay + 8f;
            case ItemKind.Ink:
            case ItemKind.Shrink:
                return world.FrontTarget(car) != null;
            default:
                return true;
        }
    }

    /// <summary>Another car between <paramref name="from"/> and <paramref name="to"/> metres ahead (negative = behind), within a lateral offset.</summary>
    private static bool AnyCarWithin(RaceCar car, World world, float from, float to, float lateral)
    {
        foreach (RaceCar other in world.Cars)
        {
            if (other == car || other.Finished) continue;
            float ahead = TrackFeatures.Delta(world.Track, car.State.TrackDistance, other.State.TrackDistance);
            if (ahead < from || ahead > to) continue;
            if (MathF.Abs(other.State.Lateral - car.State.Lateral) <= lateral) return true;
        }

        return false;
    }

    /// <summary>
    /// Steers away from a car just ahead and eases off when about to run into it, so easier bots
    /// overtake around players instead of through them.
    /// </summary>
    private static CarInput AvoidCars(RaceCar car, World world, CarInput input)
    {
        ref readonly CarState s = ref car.State;
        var forward = new Vector2(MathF.Cos(s.Heading), MathF.Sin(s.Heading));
        var right = new Vector2(-forward.Y, forward.X);
        float speed = MathF.Max(0f, s.ForwardSpeed);
        float range = 4f + speed * 0.5f;
        float steer = 0f;
        float throttle = 1f;
        foreach (RaceCar other in world.Cars)
        {
            if (other == car || other.State.Height > 0.5f || other.State.Falling || MathF.Abs(other.State.Ground - s.Ground) > 1.5f) continue;
            Vector2 d = other.State.Position - s.Position;
            float along = Vector2.Dot(d, forward);
            float side = Vector2.Dot(d, right);
            float width = car.Params.Radius + other.Params.Radius + 0.8f;
            if (along <= 0f || along > range || MathF.Abs(side) > width) continue;

            float closeness = 1f - along / range;
            float away = side >= 0f ? -1f : 1f;
            steer += away * closeness * (1f - MathF.Abs(side) / width) * 0.9f;
            float closing = speed - Vector2.Dot(other.State.Velocity, forward);
            if (closing > 2f && along < 3f + closing * 0.4f) throttle = MathF.Min(throttle, 0.35f);
        }

        float a = car.Skill.AvoidCars;
        return input with
        {
            Steer = Math.Clamp(input.Steer + steer * a, -1f, 1f),
            Throttle = input.Throttle * (1f - (1f - throttle) * a),
        };
    }
}
