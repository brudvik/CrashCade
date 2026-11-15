using System.Numerics;

namespace CrashCade.Sim;

/// <summary>What the track's features and hazards do to a car this world simulates.</summary>
public static class TrackHazards
{
    /// <summary>Above this height a car clears the marbles; above <see cref="BallClearance"/> it flies over the ball.</summary>
    public const float BallClearance = 3f;

    /// <summary>Driving onto a pad kicks the car into a boost (once per pass).</summary>
    public static void BoostPads(ref CarState s, CarParams p, Track track)
    {
        bool onPad = false;
        if (s.Height < 0.3f)
        {
            foreach (BoostPad pad in track.Features.BoostPads)
            {
                if (s.Lateral < pad.MinLateral || s.Lateral > pad.MaxLateral) continue;
                if (TrackFeatures.DistanceInto(track, pad.Distance, s.TrackDistance) > pad.Length) continue;
                onPad = true;
                break;
            }
        }

        if (onPad && !s.OnPad)
        {
            s.BoostTime = MathF.Max(s.BoostTime, p.PadBoostTime);
            s.LastBoostTier = 2;
            s.Events |= CarEvents.BoostStarted | CarEvents.PadBoost;
        }

        s.OnPad = onPad;
    }

    /// <summary>Butter makes the car slide; syrup holds it back to a crawl, a grater a little less.</summary>
    public static void Surfaces(ref CarState s, CarParams p, Track track, float dt)
    {
        SurfaceKind? kind = s.Height < 0.3f ? track.Features.SurfaceAt(track, s.TrackDistance, s.Lateral) : null;
        bool butter = kind == SurfaceKind.Butter;
        if (butter)
        {
            s.SkidTime = MathF.Max(s.SkidTime, 0.35f);
            if (!s.OnButter) s.Events |= CarEvents.Butter;
        }

        s.OnButter = butter;
        (float share, float drag) = kind switch
        {
            SurfaceKind.Syrup => (p.SyrupMaxSpeed, p.SyrupDrag),
            SurfaceKind.Grater => (p.GraterMaxSpeed, p.GraterDrag),
            _ => (0f, 0f),
        };
        if (drag <= 0f) return;

        s.Events |= kind == SurfaceKind.Syrup ? CarEvents.Syrup : CarEvents.Grater;
        float max = p.MaxSpeed * share;
        float speed = s.Velocity.Length();
        if (speed > max) s.Velocity *= MathF.Max(max / speed, 1f - drag * dt);
    }

    /// <summary>On a bridge but off its deck (and not flying): the car drops into the food.</summary>
    public static bool OffBridge(in CarState s, CarParams p, Track track)
    {
        if (s.Airborne || s.Falling) return false;
        if (track.Features.BridgeAt(track, s.TrackDistance) is not { } bridge) return false;
        float slack = p.Radius * 0.35f;
        return s.Lateral < bridge.MinLateral - slack || s.Lateral > bridge.MaxLateral + slack;
    }

    /// <summary>Crossing a ramp forwards at speed launches the car; the faster, the further.</summary>
    public static void Ramps(ref CarState s, float previousDistance, CarParams p, Track track)
    {
        if (s.Airborne) return;
        float speed = s.ForwardSpeed;
        if (speed < 8f) return;

        foreach (Ramp ramp in track.Features.Ramps)
        {
            float before = TrackFeatures.Delta(track, ramp.Distance, previousDistance);
            float after = TrackFeatures.Delta(track, ramp.Distance, s.TrackDistance);
            if (before >= 0f || after < 0f || after - before > 5f) continue;
            if (s.Lateral < ramp.MinLateral || s.Lateral > ramp.MaxLateral) continue;

            s.VerticalSpeed = MathF.Max(4f, speed * p.JumpSpeedFactor);
            s.Height = 0.01f;
            s.Events |= CarEvents.Jumped;
            return;
        }
    }

    /// <summary>
    /// The train is passing: nobody gets onto the crossing, and a car caught on it is shoved off to the
    /// nearest side. Driving into it hard is a slam like a wall.
    /// </summary>
    public static void ClosedCrossing(ref CarState s, CarParams p, Track track)
    {
        if (track.Features.Crossing is not { } crossing) return;

        float reach = StopDistance(crossing, p);
        float delta = TrackFeatures.Delta(track, crossing.Distance, s.TrackDistance);
        if (MathF.Abs(delta) >= reach) return;

        float side = delta < 0f ? -1f : 1f;
        (_, Vector2 tangent) = track.SampleAt(s.TrackDistance);
        s.Position += tangent * (side * reach - delta);

        float into = -Vector2.Dot(s.Velocity, tangent) * side;
        if (into <= 0f) return;

        s.Velocity += tangent * side * into * (1f + p.WallBounce);
        s.ImpactSpeed = MathF.Max(s.ImpactSpeed, into);
        s.Events |= CarEvents.WallHit | CarEvents.HazardHit;
        if (into >= p.WallSlamSpeed)
        {
            s.Velocity *= p.WallSlamKeep;
            s.DizzyTime = MathF.Max(s.DizzyTime, p.DizzyTime);
            s.LastHit = HitKind.WallSlam;
            s.Events |= CarEvents.WallSlam;
        }
    }

    /// <summary>How far from the middle of the crossing a car's centre is held while the train passes (cars are longer than their collision radius).</summary>
    public static float StopDistance(RailCrossing crossing, CarParams p) => crossing.HalfDepth + p.Radius + 0.6f;

    /// <summary>The big ball is heavy: it bowls cars over, spinning them if it hits hard.</summary>
    /// <returns>Whether the car touched the ball.</returns>
    public static bool HitByBall(ref CarState s, CarParams p, BallState ball)
    {
        if (s.Height > BallClearance) return false;

        Vector2 d = s.Position - ball.Position;
        float reach = ball.Radius + p.Radius;
        float distSq = d.LengthSquared();
        if (distSq >= reach * reach) return false;

        float dist = MathF.Sqrt(distSq);
        Vector2 n = dist > 1e-4f ? d / dist : Vector2.Normalize(ball.Velocity);
        s.Position += n * (reach - dist);

        float approach = -Vector2.Dot(s.Velocity - ball.Velocity, n);
        if (approach <= 0f) return true;

        s.Velocity += n * approach * 1.8f;
        s.ImpactSpeed = MathF.Max(s.ImpactSpeed, approach);
        s.Events |= CarEvents.HazardHit;

        if (approach > 7f && s.ProtectedTime <= 0f && s.SpinTime <= 0f && !s.PopBubble())
        {
            float cross = s.Forward.X * n.Y - s.Forward.Y * n.X;
            Spin(ref s, p, cross >= 0f ? -1f : 1f);
        }
        else
        {
            s.SkidTime = MathF.Max(s.SkidTime, 0.5f);
        }

        return true;
    }

    /// <summary>Drove into a fake gift box: it bursts and the car spins, unless a bubble takes it.</summary>
    public static void HitFakeBox(ref CarState s, CarParams p)
    {
        s.Events |= CarEvents.FakeBoxHit;
        if (s.PopBubble()) return;
        if (s.ProtectedTime > 0f || s.SpinTime > 0f)
        {
            s.SkidTime = MathF.Max(s.SkidTime, 0.6f);
            return;
        }

        s.Velocity *= 0.6f;
        Spin(ref s, p, s.SideSlip >= 0f ? 1f : -1f);
    }

    /// <summary>Marbles under the wheels: a spin, or just a slide if the car is still protected from the last one.</summary>
    public static void SlipOnMarbles(ref CarState s, CarParams p)
    {
        s.Events |= CarEvents.MarbleHit;
        if (s.PopBubble()) return;
        if (s.ProtectedTime > 0f || s.SpinTime > 0f)
        {
            s.SkidTime = MathF.Max(s.SkidTime, 0.6f);
            return;
        }

        s.Velocity *= 0.75f;
        Spin(ref s, p, s.SideSlip >= 0f ? 1f : -1f);
    }

    /// <summary>Drove into a dropped lump of butter: a long slide and a wobble, but no spin.</summary>
    public static void SlipOnButter(ref CarState s, CarParams p)
    {
        s.Events |= CarEvents.Butter;
        if (s.PopBubble()) return;
        s.SkidTime = MathF.Max(s.SkidTime, p.ButterSlideTime);
        s.SpinRate += (s.SideSlip >= 0f ? 1f : -1f) * 2.5f;
        s.Velocity *= 0.9f;
    }

    /// <summary>Hit by a rubber ball: spins, unless a bubble takes it.</summary>
    public static void HitByBouncer(ref CarState s, CarParams p, Vector2 ballVelocity)
    {
        s.Events |= CarEvents.BouncerHit;
        if (s.PopBubble()) return;
        if (s.ProtectedTime > 0f || s.SpinTime > 0f)
        {
            s.SkidTime = MathF.Max(s.SkidTime, 0.6f);
            return;
        }

        s.Velocity = s.Velocity * 0.6f + ballVelocity * 0.08f;
        Spin(ref s, p, Vector2.Dot(ballVelocity, s.Right) >= 0f ? 1f : -1f);
    }

    private static void Spin(ref CarState s, CarParams p, float direction)
    {
        s.SpinTime = p.SpinDuration;
        s.SpinRate = p.SpinRate * direction;
        s.DizzyTime = MathF.Max(s.DizzyTime, p.DizzyTime);
        s.Drifting = false;
        s.DriftDirection = 0;
        s.DriftTime = 0f;
        s.LastHit = HitKind.Spin;
        s.Events |= CarEvents.Spun;
    }
}
