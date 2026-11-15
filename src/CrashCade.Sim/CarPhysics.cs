using System.Numerics;

namespace CrashCade.Sim;

/// <summary>
/// Arcade car model. Deliberately not a rigid-body simulation: the car keeps a world-space velocity,
/// the heading turns on its own, and lateral grip bleeds off sideways velocity. Low grip = drift.
/// </summary>
public static class CarPhysics
{
    /// <param name="speedFactor">Catch-up multiplier on top speed and acceleration (1 = none).</param>
    public static void Step(ref CarState s, in CarInput input, CarParams p, float dt, float speedFactor = 1f)
    {
        float steer = Math.Clamp(input.Steer, -1f, 1f);
        float throttle = Math.Clamp(input.Throttle, 0f, 1f);
        float brake = Math.Clamp(input.Brake, 0f, 1f);
        bool driftButton = input.Drift;

        // In the air: the wheels can't push, brake or start a drift, and steering is weak.
        bool airborne = s.Airborne;
        if (airborne)
        {
            s.VerticalSpeed -= p.Gravity * dt;
            s.Height += s.VerticalSpeed * dt;
            if (s.Height <= 0f)
            {
                s.Height = 0f;
                s.VerticalSpeed = 0f;
                s.Events |= CarEvents.Landed;
                airborne = false;
            }
            else
            {
                steer *= p.AirSteer;
                throttle = 0f;
                brake = 0f;
                if (!s.Drifting) driftButton = false;
            }
        }

        // Knock timers. A spin takes the controls away for a moment, then protects the car briefly.
        s.ProtectedTime = MathF.Max(0f, s.ProtectedTime - dt);
        s.DizzyTime = MathF.Max(0f, s.DizzyTime - dt);
        s.SkidTime = MathF.Max(0f, s.SkidTime - dt);
        bool spinning = s.SpinTime > 0f;
        if (spinning)
        {
            s.SpinTime -= dt;
            if (s.SpinTime <= 0f)
            {
                s.SpinTime = 0f;
                s.ProtectedTime = p.ProtectionTime;
            }

            steer = 0f;
            throttle *= 0.4f;
            brake = 0f;
            driftButton = false;
        }

        Vector2 forward = s.Forward;
        Vector2 right = s.Right;
        float vF = Vector2.Dot(s.Velocity, forward);
        float vR = Vector2.Dot(s.Velocity, right);

        UpdateDrift(ref s, p, steer, brake, driftButton, vF, dt);

        // Longitudinal speed.
        float maxSpeed = p.MaxSpeed * speedFactor + (s.BoostTime > 0f ? p.BoostExtraSpeed : 0f);
        float acceleration = p.Acceleration * speedFactor;
        if (s.Drifting)
        {
            vF += throttle * acceleration * dt;
            vF -= p.DriftDeceleration * dt;
        }
        else if (vF >= 0f)
        {
            if (throttle > 0f && vF < maxSpeed)
            {
                vF += throttle * acceleration * AccelerationCurve(vF / maxSpeed) * dt;
            }

            if (brake > 0f)
            {
                if (vF > 0.5f) vF = MathF.Max(0f, vF - brake * p.BrakeDeceleration * dt);
                else if (throttle <= 0f) vF -= brake * p.ReverseAcceleration * dt;
            }
        }
        else
        {
            if (brake > 0f && vF > -p.MaxReverseSpeed) vF = MathF.Max(-p.MaxReverseSpeed, vF - brake * p.ReverseAcceleration * dt);
            if (throttle > 0f) vF = MathF.Min(0f, vF + throttle * p.BrakeDeceleration * dt);
        }

        if (s.BoostTime > 0f)
        {
            // A boost pushes up to the boosted top speed, not beyond: stacked boosts and catch-up stay sane.
            if (vF < maxSpeed) vF = MathF.Min(maxSpeed, vF + p.BoostAcceleration * dt);
            s.BoostTime = MathF.Max(0f, s.BoostTime - dt);
        }
        else if (throttle <= 0f && brake <= 0f && !airborne)
        {
            vF -= vF * MathF.Min(1f, p.RollingDrag * dt);
        }

        if (vF > maxSpeed) vF -= (vF - maxSpeed) * MathF.Min(1f, p.OverspeedDamping * dt);

        // Steering: none when standing still, full from FullTurnSpeed, a little less at top speed.
        float speed = MathF.Abs(vF);
        float lowSpeedFactor = Math.Clamp(speed / p.FullTurnSpeed, 0f, 1f);
        float highSpeedFactor = 1f - p.HighSpeedTurnFalloff * Math.Clamp(speed / p.MaxSpeed, 0f, 1f);
        float effectiveSteer = s.Drifting
            ? s.DriftDirection * p.DriftSteerBias + steer * (1f - p.DriftSteerBias)
            : steer;
        float turnMultiplier = s.Drifting ? p.DriftTurnMultiplier : 1f;

        s.YawRate = effectiveSteer * p.TurnRate * lowSpeedFactor * highSpeedFactor * turnMultiplier * MathF.Sign(vF) + s.SpinRate;
        s.Heading = WrapAngle(s.Heading + s.YawRate * dt);

        // A spin keeps turning for its whole duration; a wobble from a bump dies out quickly.
        s.SpinRate *= MathF.Exp(-(spinning ? 1.2f : 6f) * dt);

        // Grip: bleed off sideways velocity. Recomposed on the old axes, so the slide emerges next tick.
        float grip = airborne ? p.Grip * 0.1f
            : spinning ? p.SpinGrip
            : s.Drifting ? p.DriftGrip
            : s.SkidTime > 0f ? MathF.Min(p.Grip, p.DriftGrip * 1.2f)
            : p.Grip;
        vR *= MathF.Exp(-grip * dt);
        s.Velocity = forward * vF + right * vR;
        s.Position += s.Velocity * dt;
    }

    /// <summary>Puts the car back on the centreline, facing the racing direction, standing still.</summary>
    public static void ResetToTrack(ref CarState s, Track track, ref int trackHint)
    {
        TrackQuery q = track.Query(s.Position);
        trackHint = q.Segment;
        s.Position = q.ClosestPoint;
        s.Heading = MathF.Atan2(q.Tangent.Y, q.Tangent.X);
        s.Velocity = Vector2.Zero;
        s.YawRate = 0f;
        s.Drifting = false;
        s.DriftDirection = 0;
        s.DriftTime = 0f;
        s.BoostTime = 0f;
        s.SpinTime = 0f;
        s.SpinRate = 0f;
        s.SkidTime = 0f;
        s.Height = 0f;
        s.VerticalSpeed = 0f;
        s.TrackDistance = q.Distance;
        s.Lateral = 0f;
    }

    public static float WrapAngle(float angle)
    {
        angle %= MathF.Tau;
        if (angle > MathF.PI) angle -= MathF.Tau;
        else if (angle < -MathF.PI) angle += MathF.Tau;
        return angle;
    }

    /// <summary>Strong pull from standstill, softer near top speed.</summary>
    private static float AccelerationCurve(float speedRatio) => 1f - 0.55f * Math.Clamp(speedRatio, 0f, 1f);

    /// <summary>
    /// Drift starts when drift (or brake) is held while steering at speed, and lasts while it is held.
    /// Releasing it pays out a boost based on how long the drift lasted.
    /// </summary>
    private static void UpdateDrift(ref CarState s, CarParams p, float steer, float brake, bool driftButton, float vF, float dt)
    {
        bool held = driftButton || brake > 0.5f;

        if (!s.Drifting)
        {
            if (held && MathF.Abs(steer) > 0.35f && vF > p.DriftMinSpeed)
            {
                s.Drifting = true;
                s.DriftDirection = MathF.Sign(steer);
                s.DriftTime = 0f;
                s.Events |= CarEvents.DriftStarted;
            }

            return;
        }

        if (!held)
        {
            EndDrift(ref s, p, awardBoost: true);
        }
        else if (vF < p.DriftMinSpeed * 0.6f)
        {
            EndDrift(ref s, p, awardBoost: false);
        }
        else
        {
            s.DriftTime += dt;
        }
    }

    private static void EndDrift(ref CarState s, CarParams p, bool awardBoost)
    {
        if (awardBoost)
        {
            int tier = s.DriftTier(p);
            float duration = tier switch
            {
                2 => p.BoostDurationTier2,
                1 => p.BoostDurationTier1,
                _ => 0f,
            };

            if (duration > 0f)
            {
                s.BoostTime = MathF.Max(s.BoostTime, duration);
                s.LastBoostTier = tier;
                s.Events |= CarEvents.BoostStarted;
            }
        }

        s.Drifting = false;
        s.DriftDirection = 0;
        s.DriftTime = 0f;
    }
}
