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

/// <summary>A pattern painted over the car's colour (garage). A byte on the wire: only append.</summary>
public enum PaintPattern : byte
{
    None = 0,
    Stripes = 1,
    Dots = 2,
    Checks = 3,
    Flames = 4,
    Lightning = 5,
    Tiger = 6,
}

/// <summary>A sticker on both doors (garage). A byte on the wire: only append.</summary>
public enum StickerKind : byte
{
    None = 0,
    Number = 1,
    Star = 2,
    Heart = 3,
    Bolt = 4,
    Flower = 5,
    Smiley = 6,
}

/// <summary>The wheels (garage). A byte on the wire: only append.</summary>
public enum WheelStyle : byte
{
    Standard = 0,
    Spokes = 1,
    Gold = 2,
    Whitewall = 3,
    Chunky = 4,
    Rainbow = 5,
}

/// <summary>
/// How a car drives (<see cref="CarClasses"/>): the same lap times, a different feel. A byte on the wire: only append.
/// </summary>
public enum CarClass : byte
{
    /// <summary>The car as it always was.</summary>
    Allround = 0,

    /// <summary>Quick off the mark and sharp in turns, but light: knocked about in crashes.</summary>
    Light = 1,

    /// <summary>Heavy: shoves others and shrugs off knocks, but slower to pick up speed and to turn.</summary>
    Bully = 2,

    /// <summary>Loose grip, slides easily and fills drift boosts sooner.</summary>
    Drifter = 3,
}

/// <summary>
/// How a car looks, and which class it drives as: chosen by each player in the garage; the host settles colour
/// clashes. Sent as six bytes (<c>Codec.WriteLook</c>).
/// </summary>
public readonly record struct CarLook(
    byte Color,
    HatKind Hat,
    PaintPattern Pattern = PaintPattern.None,
    StickerKind Sticker = StickerKind.None,
    WheelStyle Wheels = WheelStyle.Standard,
    CarClass Class = CarClass.Allround)
{
    /// <summary>Colours in the palette (the game draws colour <c>i</c> as palette entry <c>i</c>).</summary>
    public const int ColorCount = 8;

    public const int HatCount = 13;
    public const int PatternCount = 7;
    public const int StickerCount = 7;
    public const int WheelCount = 6;
    public const int ClassCount = 4;

    /// <summary>Reads a look from the network, keeping every part inside its list (unknown values fall back to the plain one).</summary>
    public static CarLook From(byte color, byte hat, byte pattern = 0, byte sticker = 0, byte wheels = 0, byte carClass = 0) => new(
        (byte)(color % ColorCount),
        hat < HatCount ? (HatKind)hat : HatKind.None,
        pattern < PatternCount ? (PaintPattern)pattern : PaintPattern.None,
        sticker < StickerCount ? (StickerKind)sticker : StickerKind.None,
        wheels < WheelCount ? (WheelStyle)wheels : WheelStyle.Standard,
        carClass < ClassCount ? (CarClass)carClass : CarClass.Allround);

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

    /// <summary>A bot's whole look: its hat, and a class, pattern, sticker and wheels of its own so the field is mixed.</summary>
    public static CarLook ForBot(int bot, byte color) => new(
        color,
        BotHat(bot),
        (PaintPattern)(new byte[] { 1, 2, 0, 4, 3, 6, 5, 1 }[bot % 8]),
        (StickerKind)(new byte[] { 1, 2, 4, 3, 5, 1, 6, 2 }[bot % 8]),
        (WheelStyle)(new byte[] { 0, 1, 4, 3, 2, 0, 5, 1 }[bot % 8]),
        (CarClass)(new byte[] { 0, 2, 2, 1, 0, 3, 1, 3 }[bot % 8]));
}
