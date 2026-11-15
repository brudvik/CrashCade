using CrashCade.Sim;

namespace CrashCade.Game;

/// <summary>What tracks and track choices are called on screen, in the player's language.</summary>
public static class TrackNames
{
    /// <summary>"Lekerommet" / "Kjøkkenet".</summary>
    public static string Theme(TrackTheme theme) => Loc.T(theme == TrackTheme.Kitchen ? "Kjøkkenet" : "Lekerommet");

    /// <summary>A classic by its name, a generated track by theme and code: "Kjøkkenet · K1-7KQ2MX".</summary>
    public static string Of(TrackCode code) => code.IsClassic ? Theme(code.Theme) : Loc.F("{0} · {1}", Theme(code.Theme), code);

    /// <summary>The big name before the start.</summary>
    public static string Shout(TrackCode code) => Loc.T(code.Theme == TrackTheme.Kitchen ? "KJØKKENET" : "LEKEROMMET");

    /// <summary>"Tilfeldig lekerom" / "Tilfeldig kjøkken".</summary>
    public static string Random(TrackTheme theme) => Loc.T(theme == TrackTheme.Kitchen ? "Tilfeldig kjøkken" : "Tilfeldig lekerom");

    /// <summary>The host's choice for the lobby: the track, or "Tilfeldig lekerom (neste: L1-7KQ2MX)".</summary>
    public static string Of(TrackSelection selection) => selection.Source == TrackSource.Random
        ? Loc.F("{0} (neste: {1})", Random(selection.Theme), selection.Next)
        : Of(selection.Next);
}
