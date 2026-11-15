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
}

/// <summary>Marbles lying on the road. <see cref="Id"/> is unique per race: the owner's car id and a counter.</summary>
public readonly record struct MarblePatch(int Id, int OwnerId, Vector2 Position, float Radius, float ExpiresAt, float SafeForOwnerUntil);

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
        float marbles = 1.0f - 0.65f * behind;
        float spring = 0.6f;
        float turbo = 0.05f + 1.25f * behind;
        float roll = random * (marbles + spring + turbo);
        if (roll < marbles) return ItemKind.Marbles;
        return roll < marbles + spring ? ItemKind.Spring : ItemKind.Turbo;
    }
}
