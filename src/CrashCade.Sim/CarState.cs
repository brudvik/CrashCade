using System.Numerics;

namespace CrashCade.Sim;

/// <summary>What one player asks their car to do this tick. This is all that needs to travel over the network.</summary>
/// <param name="Boost">Fires one stored boost (on press, like <paramref name="UseItem"/>).</param>
/// <param name="Horn">Toots the horn (on press). Only for fun: other players hear it.</param>
public readonly record struct CarInput(float Throttle, float Brake, float Steer, bool Drift, bool UseItem, bool Boost = false, bool Horn = false);

[Flags]
public enum CarEvents : long
{
    None = 0,
    DriftStarted = 1 << 0,
    BoostStarted = 1 << 1,
    WallHit = 1 << 2,
    CarHit = 1 << 3,
    LapCompleted = 1 << 4,
    Spun = 1 << 5,
    Rammed = 1 << 6,
    HeadOnCrash = 1 << 7,
    WallSlam = 1 << 8,
    Jumped = 1 << 9,
    Landed = 1 << 10,
    PadBoost = 1 << 11,
    SlipstreamBoost = 1 << 12,
    ItemPickup = 1 << 13,
    ItemUsed = 1 << 14,

    /// <summary>Hit by the ball or shoved by the closed train crossing.</summary>
    HazardHit = 1 << 15,

    /// <summary>Drove into marbles.</summary>
    MarbleHit = 1 << 16,

    /// <summary>Went off the edge of a bridge and splashed into the food.</summary>
    FellIn = 1 << 17,

    /// <summary>Put back on the track (after falling in): don't draw a streak from where it was.</summary>
    Respawned = 1 << 18,

    /// <summary>Drove onto butter.</summary>
    Butter = 1 << 19,

    /// <summary>A boost went into the store (from a drift or a slipstream). <see cref="CarState.LastBoostTier"/> says which.</summary>
    BoostEarned = 1 << 21,

    /// <summary>A boost was earned but the store was full.</summary>
    BoostWasted = 1 << 22,

    /// <summary>The driver fired a stored boost.</summary>
    BoostFired = 1 << 23,

    /// <summary>Drove through a gift box with the gift store full.</summary>
    ItemStoreFull = 1 << 24,

    /// <summary>Driving in syrup (every tick it is).</summary>
    Syrup = 1 << 20,

    /// <summary>The soap bubble took a spin and burst.</summary>
    BubblePopped = 1 << 25,

    /// <summary>Hit by someone's rubber ball.</summary>
    BouncerHit = 1 << 26,

    /// <summary>Driving over a cheese grater (every tick it is).</summary>
    Grater = 1 << 27,

    /// <summary>Drove into a fake gift box.</summary>
    FakeBoxHit = 1 << 28,

    /// <summary>Cracked the kitchen's rolling egg.</summary>
    EggCracked = 1 << 29,

    /// <summary>Tooted the horn.</summary>
    Honked = 1L << 30,

    /// <summary>Someone's ink splashed over this car's windscreen.</summary>
    Inked = 1L << 31,

    /// <summary>Hit by a shrink ray.</summary>
    Shrunk = 1L << 32,

    /// <summary>Driving under the running shower (every tick it is).</summary>
    Showered = 1L << 34,

    /// <summary>Drove over the middle of a drain and was spun round by the swirl.</summary>
    DrainSwirled = 1L << 35,

    /// <summary>Smashed through a sand castle (on the track or from a sand bucket).</summary>
    CastleSmashed = 1L << 36,

    /// <summary>Splashed through the water channel instead of jumping it.</summary>
    ChannelSplash = 1L << 37,

    /// <summary>Ploughing through the digger's heap of sand (every tick it is).</summary>
    DeepSand = 1L << 38,

    /// <summary>Hit the throttle right on "GO": a rocket start (<see cref="StartLine"/>).</summary>
    RocketStart = 1L << 39,
}

/// <summary>What kind of knock a car took, from its own point of view.</summary>
public enum HitKind : byte
{
    None = 0,

    /// <summary>Nudged from the side: a short skid.</summary>
    Bump = 1,

    /// <summary>Pushed from behind: a little wobble.</summary>
    RearPush = 2,

    /// <summary>Hit hard and square in the side: spins.</summary>
    Spin = 3,

    /// <summary>Hit at an angle on a rear corner: spins round (the PIT manoeuvre).</summary>
    Pit = 4,

    /// <summary>Front to front: both lose most of their speed.</summary>
    HeadOn = 5,

    /// <summary>Drove straight into a wall.</summary>
    WallSlam = 6,

    /// <summary>Not a knock: someone's ink gift splashed the windscreen. Travels like a knock.</summary>
    Ink = 7,

    /// <summary>Not a knock: someone's shrink ray made the car small and light. Travels like a knock.</summary>
    Shrink = 8,
}

/// <summary>One car knocked another. Recorded from the victim's side, for stats and awards.</summary>
public readonly record struct HitRecord(int AttackerId, int VictimId, HitKind Kind);

/// <summary>
/// What a knock does to the victim, worked out by the attacker. On a network the attacker's game sends this
/// to the victim's game, because only the attacker sees the victim as it was just before the hit.
/// </summary>
public readonly record struct HitEffect(
    int AttackerId,
    int VictimId,
    HitKind Kind,
    Vector2 VelocityChange,
    float SkidTime,
    float SpinTime,
    float SpinRate,
    float DizzyTime,
    float StatusTime = 0f)
{
    public HitRecord Record => new(AttackerId, VictimId, Kind);

    /// <summary>An ink splash or a shrink ray on <paramref name="victimId"/> for <paramref name="time"/> seconds.</summary>
    public static HitEffect Status(int attackerId, int victimId, HitKind kind, float time) =>
        new(attackerId, victimId, kind, Vector2.Zero, 0f, 0f, 0f, 0f, time);

    /// <summary>Applies the knock to the victim's own car. Head-ons are detected by both cars themselves.</summary>
    public void ApplyTo(ref CarState s)
    {
        if (Kind == HitKind.HeadOn) return;
        if (Kind is HitKind.Ink or HitKind.Shrink)
        {
            s.ApplyStatus(Kind, StatusTime);
            return;
        }

        s.Velocity += VelocityChange;
        s.SkidTime = MathF.Max(s.SkidTime, SkidTime);
        s.DizzyTime = MathF.Max(s.DizzyTime, DizzyTime);
        s.LastHit = Kind;

        if (SpinTime > 0f && s.ProtectedTime <= 0f && s.PopBubble())
        {
            s.SkidTime = MathF.Max(s.SkidTime, 0.3f);
        }
        else if (SpinTime > 0f && s.ProtectedTime <= 0f)
        {
            s.SpinTime = SpinTime;
            s.SpinRate = SpinRate;
            s.Drifting = false;
            s.DriftDirection = 0;
            s.DriftTime = 0f;
            s.Events |= CarEvents.Spun;
        }
        else
        {
            s.SpinRate += Math.Clamp(SpinRate, -3f, 3f);
            s.SkidTime = MathF.Max(s.SkidTime, SpinTime > 0f ? 0.4f : 0f);
        }
    }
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

    /// <summary>Most boosts a car can keep in store.</summary>
    public const int MaxBoostCharges = 3;

    /// <summary>
    /// Boosts in store. Drifts and slipstreams earn them; the driver fires them one at a time, and fired
    /// boosts stack up. Only the car's own game knows this (it isn't sent).
    /// </summary>
    public int BoostCharges;

    /// <summary>Distance along the track centreline, updated by <see cref="TrackCollision"/>.</summary>
    public float TrackDistance;

    /// <summary>Spun out: no steering, little grip, rotating at <see cref="SpinRate"/>.</summary>
    public float SpinTime;

    /// <summary>Extra rotation from knocks (rad/s). Large during a spin, a small wobble after a bump.</summary>
    public float SpinRate;

    /// <summary>Reduced grip after a bump: the car slides.</summary>
    public float SkidTime;

    /// <summary>Can't be spun again for a moment after a spin.</summary>
    public float ProtectedTime;

    /// <summary>Seeing stars (visual): after spins, head-ons and wall slams.</summary>
    public float DizzyTime;

    /// <summary>The most recent knock this car took.</summary>
    public HitKind LastHit;

    /// <summary>Height above the road (m) and vertical speed, for jumps off ramps and springs.</summary>
    public float Height;
    public float VerticalSpeed;
    public readonly bool Airborne => Height > 0f || VerticalSpeed > 0f;

    /// <summary>
    /// Height of the road under the car (above 0 on an overpass). <see cref="Height"/> is measured from here.
    /// Worked out from the track every tick by each game, so it is not sent.
    /// </summary>
    public float Ground;

    /// <summary>How high the car is above the floor: road plus jump. Two things only touch on about the same level.</summary>
    public readonly float Level => Ground + Height;

    /// <summary>In a tunnel: how far up its round wall the car has slid (-1 left wall .. 1 right wall). For show.</summary>
    public float WallRide;

    /// <summary>Time since the car went off a bridge into the food (0 = not falling). It sinks, then is put back.</summary>
    public float FallTime;

    /// <summary>Sinking into the food: out of the race for a moment. Works for remote cars too (their height is negative).</summary>
    public readonly bool Falling => FallTime > 0f || Height < -0.05f;

    /// <summary>Time left in a soap bubble (0 = none). The bubble takes the next spin and bursts.</summary>
    public float BubbleTime;

    /// <summary>Bursts the bubble if there is one. True if it took the hit.</summary>
    public bool PopBubble()
    {
        if (BubbleTime <= 0f) return false;
        BubbleTime = 0f;
        Events |= CarEvents.BubblePopped;
        return true;
    }

    /// <summary>Time left with the horn sounding (0 = quiet). Sent as a flag, so other players hear it.</summary>
    public float HornTime;

    /// <summary>Time left with the magnet pulling the car towards the car ahead.</summary>
    public float MagnetTime;

    /// <summary>Time left with ink on the windscreen (the HUD covers the screen with blots).</summary>
    public float InkTime;

    /// <summary>Time left shrunk by a shrink ray: small, a bit slower, and light enough for anyone to shove.</summary>
    public float ShrinkTime;

    /// <summary>An ink splash or shrink ray landed on this car, unless a soap bubble takes it.</summary>
    public void ApplyStatus(HitKind kind, float time)
    {
        if (time <= 0f || PopBubble()) return;
        if (kind == HitKind.Ink)
        {
            InkTime = MathF.Max(InkTime, time);
            Events |= CarEvents.Inked;
        }
        else if (kind == HitKind.Shrink)
        {
            ShrinkTime = MathF.Max(ShrinkTime, time);
            Events |= CarEvents.Shrunk;
        }
    }

    /// <summary>In the water channel last tick (it splashes once per pass).</summary>
    public bool InChannel;

    /// <summary>Over the middle of a drain last tick (it spins the car once per pass).</summary>
    public bool OnDrain;

    /// <summary>On butter last tick (it only makes the car slide once per patch).</summary>
    public bool OnButter;

    /// <summary>Signed distance from the centreline (positive = right), updated with <see cref="TrackDistance"/>.</summary>
    public float Lateral;

    /// <summary>The item the car carries, and how long it has carried it.</summary>
    public ItemKind Item;
    public float ItemHeldTime;

    /// <summary>Gifts waiting behind <see cref="Item"/> (the next one used), in the order they were picked up.</summary>
    public ItemKind Item2;
    public ItemKind Item3;

    /// <summary>Most gifts a car can carry.</summary>
    public const int MaxItems = 3;

    public readonly int ItemCount => (Item != ItemKind.None ? 1 : 0) + (Item2 != ItemKind.None ? 1 : 0) + (Item3 != ItemKind.None ? 1 : 0);

    /// <summary>Gift <paramref name="index"/> in the store: 0 is the next one used.</summary>
    public readonly ItemKind ItemAt(int index) => index switch { 0 => Item, 1 => Item2, 2 => Item3, _ => ItemKind.None };

    public readonly bool Carries(ItemKind kind) => Item == kind || Item2 == kind || Item3 == kind;

    /// <summary>Puts a gift at the back of the store. False if it is full.</summary>
    public bool AddItem(ItemKind kind)
    {
        if (Item == ItemKind.None)
        {
            Item = kind;
            ItemHeldTime = 0f;
        }
        else if (Item2 == ItemKind.None)
        {
            Item2 = kind;
        }
        else if (Item3 == ItemKind.None)
        {
            Item3 = kind;
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>The front gift was used: the others move up.</summary>
    public void ShiftItems()
    {
        Item = Item2;
        Item2 = Item3;
        Item3 = ItemKind.None;
        ItemHeldTime = 0f;
    }

    /// <summary>Time spent in another car's slipstream; a boost is paid out when it fills up.</summary>
    public float SlipCharge;

    /// <summary>Catch-up bonus right now: 0.1 = 10 % more top speed and acceleration.</summary>
    public float CatchUp;

    /// <summary>Headwind right now for a leader far ahead: 0.05 = 5 % less. Local only, for the HUD.</summary>
    public float Headwind;

    /// <summary>On a boost pad last tick (a pad only kicks once per pass).</summary>
    public bool OnPad;

    /// <summary>The item box row and box last driven through (for effects).</summary>
    public int LastBox;

    /// <summary>Things that happened during the last tick (for effects and sound). Cleared every tick.</summary>
    public CarEvents Events;
    public float ImpactSpeed;

    public readonly Vector2 Forward => new(MathF.Cos(Heading), MathF.Sin(Heading));
    public readonly Vector2 Right => new(-MathF.Sin(Heading), MathF.Cos(Heading));
    public readonly float ForwardSpeed => Vector2.Dot(Velocity, Forward);
    public readonly float SideSlip => Vector2.Dot(Velocity, Right);

    /// <summary>Puts boosts in store (up to <see cref="MaxBoostCharges"/>), with events for the HUD and sound.</summary>
    public void EarnBoost(int count, int tier)
    {
        int room = MaxBoostCharges - BoostCharges;
        LastBoostTier = tier;
        if (room <= 0)
        {
            Events |= CarEvents.BoostWasted;
            return;
        }

        BoostCharges += Math.Min(count, room);
        Events |= CarEvents.BoostEarned;
    }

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
        result.Height = a.Height + (b.Height - a.Height) * t;
        result.Ground = a.Ground + (b.Ground - a.Ground) * t;
        result.WallRide = a.WallRide + (b.WallRide - a.WallRide) * t;
        return result;
    }
}
