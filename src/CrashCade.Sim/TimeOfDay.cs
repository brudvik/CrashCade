namespace CrashCade.Sim;

/// <summary>The host's choice of when races are run. A byte in the lobby: only append.</summary>
public enum TimeOfDay : byte
{
    Day = 0,
    Night = 1,

    /// <summary>Mostly day, about one race in four at night and one in five in the evening, from the race seed.</summary>
    Random = 2,

    /// <summary>Low, warm evening sun and long shadows.</summary>
    Evening = 3,
}

/// <summary>The light a race is actually run in (the host's choice resolved for one race). A byte in RaceStart.</summary>
public enum Daylight : byte
{
    Day = 0,
    Night = 1,
    Evening = 2,
}

public static class TimeOfDayRules
{
    public const float RandomNightShare = 0.25f;
    public const float RandomEveningShare = 0.2f;

    /// <summary>The light for the race with this seed.</summary>
    public static Daylight Resolve(TimeOfDay choice, int seed)
    {
        switch (choice)
        {
            case TimeOfDay.Night:
                return Daylight.Night;
            case TimeOfDay.Evening:
                return Daylight.Evening;
            case TimeOfDay.Random:
                double roll = new System.Random(seed ^ 0x6E19A7).NextDouble();
                return roll < RandomNightShare ? Daylight.Night : roll < RandomNightShare + RandomEveningShare ? Daylight.Evening : Daylight.Day;
            default:
                return Daylight.Day;
        }
    }

    /// <summary>Whether the race with this seed is run at night.</summary>
    public static bool IsNight(TimeOfDay choice, int seed) => Resolve(choice, seed) == Daylight.Night;

    public static TimeOfDay From(byte value) => value <= (byte)TimeOfDay.Evening ? (TimeOfDay)value : TimeOfDay.Day;

    public static Daylight LightFrom(byte value) => value <= (byte)Daylight.Evening ? (Daylight)value : Daylight.Day;
}
