namespace CrashCade.Sim;

/// <summary>Hats a car can wear. Sent over the network as a byte, so only append.</summary>
public enum HatKind : byte
{
    None = 0,
    Cap = 1,
    TopHat = 2,
    ChefHat = 3,
    CowboyHat = 4,
    Crown = 5,
    PropellerCap = 6,
    VikingHelmet = 7,
    PartyHat = 8,

    /// <summary>Unlocked by winning a race.</summary>
    Laurel = 9,

    /// <summary>Unlocked by falling into the spaghetti ten times.</summary>
    Colander = 10,

    /// <summary>Unlocked by winning a championship.</summary>
    Trophy = 11,

    /// <summary>Unlocked by getting the rotten egg three times.</summary>
    Eggshell = 12,
}

/// <summary>How a car looks: a colour from the palette and a hat. Chosen by each player; the host settles clashes.</summary>
public readonly record struct CarLook(byte Color, HatKind Hat)
{
    /// <summary>Colours in the palette (the game draws colour <c>i</c> as palette entry <c>i</c>).</summary>
    public const int ColorCount = 8;

    public const int HatCount = 13;

    /// <summary>Reads a look from the network, keeping it inside the palette and the hat list.</summary>
    public static CarLook From(byte color, byte hat) =>
        new((byte)(color % ColorCount), hat < HatCount ? (HatKind)hat : HatKind.None);

    /// <summary>The hat each bot wears, by bot index.</summary>
    public static HatKind BotHat(int bot) => bot switch
    {
        0 => HatKind.Cap,
        1 => HatKind.CowboyHat,
        2 => HatKind.VikingHelmet,
        3 => HatKind.PropellerCap,
        4 => HatKind.TopHat,
        5 => HatKind.ChefHat,
        6 => HatKind.Crown,
        _ => HatKind.PartyHat,
    };
}
