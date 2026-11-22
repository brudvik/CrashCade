using System.Numerics;

namespace CrashCade.Sim;

public enum ItemKind : byte
{
    None = 0,

    /// <summary>"Klinkekuler": a patch of marbles dropped behind the car; whoever drives into it spins.</summary>
    Marbles = 1,

    /// <summary>"Fjærsprett": a spring under the car, a jump over cars, marbles and blocks.</summary>
    Spring = 2,

    /// <summary>"Turbo": a long boost. Mostly for those at the back.</summary>
    Turbo = 3,

    /// <summary>"Joker": this race's points count double. Rare, and blocked for a couple of races after use.</summary>
    Joker = 4,

    /// <summary>"Såpeboble": a bubble round the car that takes the next spin (a hit, marbles, butter or a ball) for you.</summary>
    Bubble = 5,

    /// <summary>"Smørklatt": a lump of butter dropped behind the car; whoever drives into it slides and wobbles.</summary>
    Butter = 6,

    /// <summary>"Gummiball": a rubber ball that rolls ahead along the road and spins the first car it hits.</summary>
    Bouncer = 7,

    /// <summary>"Falsk gave": a gift box that isn't, dropped behind the car; whoever drives into it spins.</summary>
    FakeBox = 8,

    /// <summary>"Magnet": for a few seconds the car is pulled towards the car ahead, a little faster than it could drive.</summary>
    Magnet = 9,

    /// <summary>"Blekksprut": ink over the leader's screen (the second car's, if you lead).</summary>
    Ink = 10,

    /// <summary>"Krympestråle": the leader (or the second car, if you lead) shrinks for a while: slower, and easy to shove.</summary>
    Shrink = 11,

    /// <summary>"Sandbøtte" (the sandbox only, in place of the fake gift): tips a sand castle out behind you.</summary>
    SandBucket = 12,
}

/// <summary>What lies on the road after someone dropped it. Sent as a byte, so only append.</summary>
public enum DropKind : byte
{
    Marbles = 0,
    Butter = 1,

    /// <summary>The yolk of a cracked egg (the kitchen's rolling egg): slippery like butter.</summary>
    Yolk = 2,

    /// <summary>A fake gift box: spins whoever touches it, and is gone once anyone has.</summary>
    FakeBox = 3,

    /// <summary>A sand castle from a sand bucket: crumbles on the first car to hit it, which slows and skids.</summary>
    Castle = 4,
}

/// <summary>Marbles or butter lying on the road. <see cref="Id"/> is unique per race: the owner's car id and a counter.</summary>
/// <param name="Level">Height of the road it lies on (above 0 on an overpass), so it only touches cars on that road.</param>
public readonly record struct MarblePatch(int Id, int OwnerId, Vector2 Position, float Radius, float ExpiresAt, float SafeForOwnerUntil, DropKind Kind = DropKind.Marbles, float Level = 0f);

/// <summary>
/// A rubber ball rolling ahead along the road. It moves in track coordinates (distance along the centreline and
/// a fixed lateral offset), so it follows the bends and every game rolls it the same way from where it was thrown.
/// <see cref="Id"/> is unique per race like a <see cref="MarblePatch"/>.
/// </summary>
public readonly record struct RollingBall(int Id, int OwnerId, float Distance, float Lateral, float Speed, float ThrownAt, float ExpiresAt)
{
    public const float Radius = 0.9f;
}

public static class ItemRoll
{
    /// <summary>
    /// Picks an item for a car at <paramref name="place"/> (1 = leading) of <paramref name="cars"/>. The leader
    /// mostly gets marbles to defend with; the further back, the more likely a turbo to catch up.
    /// </summary>
    public static ItemKind Pick(int place, int cars, float random) => Pick(place, cars, random, 1f, jokerAllowed: false);

    /// <summary>
    /// As above, but first a small chance of the joker (3 %, up to 6 % at the back) when the car may have one.
    /// <paramref name="jokerRandom"/> is a second random number in [0, 1).
    /// </summary>
    public static ItemKind Pick(int place, int cars, float random, float jokerRandom, bool jokerAllowed)
    {
        float behind = cars > 1 ? Math.Clamp((place - 1) / (float)(cars - 1), 0f, 1f) : 0f;
        if (jokerAllowed && jokerRandom < 0.03f + 0.03f * behind) return ItemKind.Joker;
        // Defence for those in front, ways to catch up for those behind.
        float marbles = 0.7f - 0.5f * behind;
        float butter = 0.4f - 0.25f * behind;
        float spring = 0.45f - 0.15f * behind;
        float bubble = 0.35f - 0.1f * behind;
        float bouncer = 0.1f + 0.5f * behind;
        float turbo = 0.05f + 1.55f * behind;
        float fake = 0.3f - 0.25f * behind;
        // Weapons against the front only make sense from behind.
        float magnet = 0.25f * behind;
        float ink = 0.05f + 0.15f * behind;
        float shrink = 0.2f * behind;
        float roll = random * (marbles + butter + spring + bubble + bouncer + turbo + fake + magnet + ink + shrink);
        if ((roll -= marbles) < 0f) return ItemKind.Marbles;
        if ((roll -= butter) < 0f) return ItemKind.Butter;
        if ((roll -= fake) < 0f) return ItemKind.FakeBox;
        if ((roll -= spring) < 0f) return ItemKind.Spring;
        if ((roll -= bubble) < 0f) return ItemKind.Bubble;
        if ((roll -= ink) < 0f) return ItemKind.Ink;
        if ((roll -= magnet) < 0f) return ItemKind.Magnet;
        if ((roll -= shrink) < 0f) return ItemKind.Shrink;
        return roll < bouncer ? ItemKind.Bouncer : ItemKind.Turbo;
    }
}
