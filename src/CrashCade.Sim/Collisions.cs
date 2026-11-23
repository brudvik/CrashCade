using System.Numerics;

namespace CrashCade.Sim;

public static class TrackCollision
{
    /// <summary>How far up a tunnel's round wall a car at this spot is: 0 on the flat, 1 (right) or -1 (left) at the top of the curve.</summary>
    public static float TunnelWallRide(Track track, float distance, float lateral, float radius)
    {
        if (track.Features.TunnelAt(track, distance) == null) return 0f;
        (float min, float max, _, _) = track.Features.WallsAt(track, distance);
        float upRight = lateral - (max - radius - Tunnel.CurveWidth);
        float upLeft = (min + radius + Tunnel.CurveWidth) - lateral;
        if (upRight > 0f) return MathF.Min(1f, upRight / Tunnel.CurveWidth);
        return upLeft > 0f ? -MathF.Min(1f, upLeft / Tunnel.CurveWidth) : 0f;
    }

    /// <summary>
    /// Updates the car's track distance and keeps it between the walls (and the blocks of any narrowing).
    /// Grazing a wall costs little; driving straight into one stops the car and leaves it seeing stars.
    /// </summary>
    public static void Resolve(ref CarState s, CarParams p, Track track, ref int trackHint)
    {
        TrackQuery q = track.Query(s.Position, trackHint);
        trackHint = q.Segment;
        s.TrackDistance = q.Distance;
        s.Lateral = q.Lateral;

        (float min, float max, float minSlope, float maxSlope) = track.Features.WallsAt(track, q.Distance);
        Vector2 right = new(-q.Tangent.Y, q.Tangent.X);
        bool tunnel = track.Features.TunnelAt(track, q.Distance) != null;
        s.WallRide = 0f;
        if (tunnel)
        {
            // A round tube: near each wall the floor curves up, and the car slides back towards the middle.
            float upRight = q.Lateral - (max - p.Radius - Tunnel.CurveWidth);
            float upLeft = (min + p.Radius + Tunnel.CurveWidth) - q.Lateral;
            if (upRight > 0f)
            {
                s.Velocity -= right * (p.TunnelWallPush * upRight / Tunnel.CurveWidth * World.TickDelta);
                s.WallRide = MathF.Min(1f, upRight / Tunnel.CurveWidth);
            }
            else if (upLeft > 0f)
            {
                s.Velocity += right * (p.TunnelWallPush * upLeft / Tunnel.CurveWidth * World.TickDelta);
                s.WallRide = -MathF.Min(1f, upLeft / Tunnel.CurveWidth);
            }
        }

        Vector2 outward;
        if (q.Lateral > max - p.Radius)
        {
            s.Position -= right * (q.Lateral - (max - p.Radius));
            // A sloping block face leans back towards oncoming cars.
            outward = Vector2.Normalize(right - q.Tangent * maxSlope);
        }
        else if (q.Lateral < min + p.Radius)
        {
            s.Position += right * (min + p.Radius - q.Lateral);
            outward = Vector2.Normalize(-right + q.Tangent * minSlope);
        }
        else
        {
            return;
        }

        float intoWall = Vector2.Dot(s.Velocity, outward);
        if (intoWall <= 0f) return;

        Vector2 along = s.Velocity - outward * intoWall;
        float speed = s.Velocity.Length();
        s.Events |= CarEvents.WallHit;
        s.ImpactSpeed = MathF.Max(s.ImpactSpeed, intoWall);

        // A tunnel's round wall never stops a car dead: it slides along it.
        bool slam = !tunnel && intoWall >= p.WallSlamSpeed && intoWall / MathF.Max(speed, 0.01f) > 0.6f;
        if (tunnel)
        {
            s.Velocity = along * 0.97f - outward * (intoWall * 0.2f);
            return;
        }
        if (slam)
        {
            s.Velocity = along * p.WallSlamKeep - outward * (intoWall * p.WallBounce * 0.5f);
            s.DizzyTime = MathF.Max(s.DizzyTime, p.DizzyTime);
            s.SkidTime = MathF.Max(s.SkidTime, 0.3f);
            s.LastHit = HitKind.WallSlam;
            s.Events |= CarEvents.WallSlam;
            return;
        }

        // Head-on-ish hits lose more speed than grazing ones.
        float friction = p.WallFriction * MathF.Min(1f, intoWall / 10f);
        s.Velocity = along * (1f - friction) - outward * (intoWall * p.WallBounce);
    }
}

/// <summary>
/// Car-on-car collisions with consequences that depend on who hit whom, and where:
/// <list type="bullet">
/// <item>The <b>attacker</b> is the car moving most into the other. A glancing nudge costs it almost nothing;
/// ploughing straight in costs a lot of speed.</item>
/// <item>The <b>victim</b> reacts to where it was hit: a nudge on the side makes it skid, a hard square hit in
/// the side spins it, an angled hit on a rear corner spins it round (PIT), a push from behind just wobbles it.</item>
/// <item><b>Front to front</b>: both lose most of their speed and see stars.</item>
/// <item>A <b>boosting</b> car counts as heavier: it shoves harder and loses less.</item>
/// <item>A car that just spun is <b>protected</b> for a moment, so nobody gets bullied in a chain of spins.</item>
/// </list>
/// Each car's reaction only depends on the two states, so on a network every player can work out their
/// own car's reaction from what they see.
/// </summary>
public static class CarCollision
{
    /// <summary>Separates and bounces two overlapping cars and applies the hit rules. Returns what each car took as a victim.</summary>
    public static (HitKind OnA, HitKind OnB) Resolve(ref CarState a, CarParams pa, ref CarState b, CarParams pb)
    {
        Vector2 delta = b.Position - a.Position;
        float minDist = pa.Radius + pb.Radius;
        float distSq = delta.LengthSquared();
        if (distSq >= minDist * minDist) return (HitKind.None, HitKind.None);

        float dist = MathF.Sqrt(distSq);
        Vector2 n = dist > 1e-4f ? delta / dist : Vector2.UnitX; // from a towards b
        float ma = Mass(a, pa);
        float mb = Mass(b, pb);
        float shareA = (1f / ma) / (1f / ma + 1f / mb);

        float overlap = minDist - dist;
        a.Position -= n * (overlap * shareA);
        b.Position += n * (overlap * (1f - shareA));

        Vector2 va0 = a.Velocity;
        Vector2 vb0 = b.Velocity;
        float closing = Vector2.Dot(vb0 - va0, n);
        if (closing >= 0f) return (HitKind.None, HitKind.None);

        float impact = -closing;
        float bounce = (pa.CarBounce + pb.CarBounce) * 0.5f;
        float j = -(1f + bounce) * closing / (1f / ma + 1f / mb);
        a.Velocity -= n * (j / ma);
        b.Velocity += n * (j / mb);

        a.Events |= CarEvents.CarHit;
        b.Events |= CarEvents.CarHit;
        a.ImpactSpeed = MathF.Max(a.ImpactSpeed, impact);
        b.ImpactSpeed = MathF.Max(b.ImpactSpeed, impact);

        float approachA = Vector2.Dot(va0, n);
        float approachB = Vector2.Dot(vb0, -n);

        bool headOn = Vector2.Dot(a.Forward, n) > 0.7f && Vector2.Dot(b.Forward, -n) > 0.7f
            && approachA > 4f && approachB > 4f;
        if (headOn)
        {
            HeadOn(ref a, pa);
            HeadOn(ref b, pb);
            return (HitKind.HeadOn, HitKind.HeadOn);
        }

        if (approachA >= approachB)
        {
            AttackerLoss(ref a, pa, va0, n);
            return (HitKind.None, Victim(ref b, pb, vb0, va0, toAttacker: -n, impact, ma / mb));
        }

        AttackerLoss(ref b, pb, vb0, -n);
        return (Victim(ref a, pa, va0, vb0, toAttacker: n, impact, mb / ma), HitKind.None);
    }

    private static float Mass(in CarState s, CarParams p) =>
        (p.Mass + (s.BoostTime > 0f ? p.BoostMassBonus : 0f)) * (s.ShrinkTime > 0f ? p.ShrinkMass : 1f);

    private static void AttackerLoss(ref CarState s, CarParams p, Vector2 velocityBefore, Vector2 towardsVictim)
    {
        float speed = velocityBefore.Length();
        if (speed < 1f) return;

        float directness = Math.Clamp(Vector2.Dot(velocityBefore / speed, towardsVictim), 0f, 1f);
        float loss = p.GlanceSpeedLoss + (p.DirectSpeedLoss - p.GlanceSpeedLoss) * directness * directness;
        if (s.BoostTime > 0f) loss /= 1f + p.BoostMassBonus;
        s.Velocity *= 1f - loss;
        s.Events |= CarEvents.Rammed;
    }

    private static void HeadOn(ref CarState s, CarParams p)
    {
        s.Velocity *= 1f - p.HeadOnSpeedLoss;
        s.DizzyTime = MathF.Max(s.DizzyTime, p.DizzyTime * 0.8f);
        s.SkidTime = MathF.Max(s.SkidTime, 0.3f);
        s.LastHit = HitKind.HeadOn;
        s.Events |= CarEvents.HeadOnCrash;
    }

    /// <summary>The victim's reaction, from where on its body it was hit and how the attacker was moving.</summary>
    private static HitKind Victim(ref CarState v, CarParams p, Vector2 victimVelocity, Vector2 attackerVelocity, Vector2 toAttacker, float impact, float massRatio)
    {
        float along = Vector2.Dot(toAttacker, v.Forward);   // +1 hit on the nose, -1 on the tail
        float across = Vector2.Dot(toAttacker, v.Right);    // which side
        Vector2 relative = attackerVelocity - victimVelocity;
        float sideways = Vector2.Dot(relative, v.Right);    // how hard the attacker pushes it sideways
        float strength = impact * Math.Clamp(massRatio, 0.5f, 2f);
        bool protectedNow = v.ProtectedTime > 0f;

        // A push on the nose or tail sideways turns the car: nose pushed right (or tail pushed left) turns it right.
        float turn = along * sideways;

        if (along < -0.8f)
        {
            v.SkidTime = MathF.Max(v.SkidTime, 0.15f);
            v.LastHit = HitKind.RearPush;
            return HitKind.RearPush;
        }

        if (!protectedNow && along < -0.3f && MathF.Abs(across) > 0.3f && MathF.Abs(sideways) * Math.Clamp(massRatio, 0.5f, 2f) >= p.PitMinSpeed)
        {
            StartSpin(ref v, p, MathF.Sign(turn == 0f ? -across : turn), p.SpinDuration, p.SpinRate);
            v.LastHit = HitKind.Pit;
            return HitKind.Pit;
        }

        float attackerSpeed = attackerVelocity.Length();
        float directness = attackerSpeed > 1f ? Vector2.Dot(attackerVelocity / attackerSpeed, -toAttacker) : 0f;
        if (!protectedNow && MathF.Abs(along) < 0.5f && strength >= p.SpinImpactSpeed && directness > 0.7f)
        {
            StartSpin(ref v, p, MathF.Sign(turn == 0f ? across : turn), p.SpinDuration * 0.7f, p.SpinRate * 0.8f);
            v.LastHit = HitKind.Spin;
            return HitKind.Spin;
        }

        float skid = MathF.Min(p.BumpSkidTime, strength * p.BumpSkidPerSpeed) * (protectedNow ? 0.5f : 1f);
        v.SkidTime = MathF.Max(v.SkidTime, skid);
        v.SpinRate += Math.Clamp(turn * p.BumpYawKick, -3f, 3f);
        v.LastHit = HitKind.Bump;
        return HitKind.Bump;
    }

    private static void StartSpin(ref CarState v, CarParams p, float direction, float duration, float rate)
    {
        if (direction == 0f) direction = 1f;
        v.SpinTime = duration;
        v.SpinRate = direction * rate;
        v.DizzyTime = MathF.Max(v.DizzyTime, duration + 0.4f);
        v.Drifting = false;
        v.DriftDirection = 0;
        v.DriftTime = 0f;
        v.Events |= CarEvents.Spun;
    }
}
