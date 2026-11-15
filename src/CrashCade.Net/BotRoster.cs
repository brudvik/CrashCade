using CrashCade.Sim;

namespace CrashCade.Net;

/// <summary>
/// The bots: how each one drives, and a Norwegian fallback name. The game shows bots under names in the
/// player's language (or names they chose in the settings); online, the host only sends a bot's name when
/// the host renamed it, so everyone else can show the default in their own language.
/// </summary>
public static class BotRoster
{
    public static readonly BotProfile[] Profiles =
    [
        new(-3f, 1.00f, 10f, 2.0f),
        new(3f, 0.96f, 12f, 1.5f),
        new(0f, 0.92f, 9f, 3.0f),
        new(-2f, 0.94f, 11f, 2.5f),
        new(2f, 0.90f, 10f, 1.0f),
        new(-4f, 0.98f, 12f, 2.0f),
        new(4f, 0.93f, 9f, 3.0f),
    ];

    public static readonly string[] DefaultNames =
    [
        "Turbo-Tove", "Dekk-Didrik", "Krasj-Kari", "Sladde-Sander", "Bremse-Berit", "Gass-Geir", "Rally-Rita",
    ];

    public static int Count => Profiles.Length;

    /// <summary>Name for bot <paramref name="index"/>: <paramref name="names"/> if it has one, else the fallback.</summary>
    public static string NameOf(int index, Func<int, string?>? names = null)
    {
        string? name = names?.Invoke(index);
        return string.IsNullOrWhiteSpace(name) ? DefaultNames[index % DefaultNames.Length] : name.Trim();
    }
}
