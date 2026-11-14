using System.Numerics;

namespace CrashCade.Sim;

public static class TrackCollision
{
    /// <summary>Updates the car's track distance and keeps it between the walls, bouncing it off when it hits one.</summary>
    public static void Resolve(ref CarState s, CarParams p, Track track, ref int trackHint)
    {
        TrackQuery q = track.Query(s.Position, trackHint);
        trackHint = q.Segment;
        s.TrackDistance = q.Distance;

        float limit = track.HalfWidth - p.Radius;
        float dist = MathF.Abs(q.Lateral);
        if (dist <= limit) return;

        s.Position -= q.Outward * (dist - limit);

        float intoWall = Vector2.Dot(s.Velocity, q.Outward);
        if (intoWall <= 0f) return;

        // Head-on hits lose more speed than grazing ones.
        Vector2 along = s.Velocity - q.Outward * intoWall;
        float friction = p.WallFriction * MathF.Min(1f, intoWall / 10f);
        s.Velocity = along * (1f - friction) - q.Outward * (intoWall * p.WallBounce);
        s.Events |= CarEvents.WallHit;
        s.ImpactSpeed = MathF.Max(s.ImpactSpeed, intoWall);
    }
}

public static class CarCollision
{
    /// <summary>Cars are circles of equal mass. Separates overlapping cars and bounces them apart.</summary>
    public static void Resolve(ref CarState a, CarParams pa, ref CarState b, CarParams pb)
    {
        Vector2 delta = b.Position - a.Position;
        float minDist = pa.Radius + pb.Radius;
        float distSq = delta.LengthSquared();
        if (distSq >= minDist * minDist) return;

        float dist = MathF.Sqrt(distSq);
        Vector2 normal = dist > 1e-4f ? delta / dist : Vector2.UnitX;
        Vector2 push = normal * ((minDist - dist) * 0.5f);
        a.Position -= push;
        b.Position += push;

        float closing = Vector2.Dot(b.Velocity - a.Velocity, normal);
        if (closing >= 0f) return;

        float bounce = (pa.CarBounce + pb.CarBounce) * 0.5f;
        Vector2 impulse = normal * (-(1f + bounce) * closing * 0.5f);
        a.Velocity -= impulse;
        b.Velocity += impulse;

        a.Events |= CarEvents.CarHit;
        b.Events |= CarEvents.CarHit;
        a.ImpactSpeed = MathF.Max(a.ImpactSpeed, -closing);
        b.ImpactSpeed = MathF.Max(b.ImpactSpeed, -closing);
    }
}
