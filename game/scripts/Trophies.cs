using CrashCade.Sim;

namespace CrashCade.Game;

/// <summary>What the player has done over all their races. Saved in <see cref="ClientSettings.Stats"/>.</summary>
public sealed class PlayerStats
{
    public int Races { get; set; }
    public int Wins { get; set; }
    public int Podiums { get; set; }
    public int Championships { get; set; }
    public int Falls { get; set; }
    public int Jumps { get; set; }
    public int ButterSlides { get; set; }
    public int SpinsCaused { get; set; }
    public int RottenEggs { get; set; }
    public int CrackedEggs { get; set; }

    /// <summary>Trophies already announced (by <see cref="Trophy.Id"/>), so each is celebrated once.</summary>
    public List<string> Earned { get; set; } = [];

    /// <summary>The trophy title shown with the name: the latest one earned, or null.</summary>
    public string? Title { get; set; }
}

/// <summary>A trophy: a title for doing something often enough, sometimes with a hat that only it unlocks.</summary>
/// <param name="Title">Norwegian key for <see cref="Loc"/>.</param>
/// <param name="Description">What to do, with {0} for the goal (Norwegian key).</param>
public sealed record Trophy(string Id, string Title, string Description, int Goal, Func<PlayerStats, int> Count, HatKind Hat = HatKind.None)
{
    public bool IsEarned(PlayerStats stats) => Count(stats) >= Goal;
}

/// <summary>The trophies and the hats they unlock. Something to drive for after the first races.</summary>
public static class Trophies
{
    public static readonly Trophy[] All =
    [
        new("win", "Seierherre", "Vinn et løp", 1, s => s.Wins, HatKind.Laurel),
        new("champion", "Mester", "Vinn et mesterskap", 1, s => s.Championships, HatKind.Trophy),
        new("spaghetti", "Spagettidykker", "Fall ned i spagettien {0} ganger", 10, s => s.Falls, HatKind.Colander),
        new("rotten", "Eggehode", "Få det råtne egget {0} ganger", 3, s => s.RottenEggs, HatKind.Eggshell),
        new("podium", "Pallfast", "Kom på pallen {0} ganger", 10, s => s.Podiums),
        new("jumps", "Kaskadør", "Hopp {0} ganger", 50, s => s.Jumps),
        new("bumps", "Dultekonge", "Spinn {0} biler", 25, s => s.SpinsCaused),
        new("butter", "Smørfot", "Skli på smør {0} ganger", 25, s => s.ButterSlides),
        new("eggs", "Omelett", "Knus {0} egg på kjøkkenet", 5, s => s.CrackedEggs),
        new("veteran", "Veteran", "Kjør {0} løp", 25, s => s.Races),
    ];

    /// <summary>The trophy that unlocks a hat, or null if the hat is free.</summary>
    public static Trophy? UnlockFor(HatKind hat) => All.FirstOrDefault(t => t.Hat == hat && hat != HatKind.None);

    public static bool IsHatUnlocked(HatKind hat, PlayerStats stats) => UnlockFor(hat)?.IsEarned(stats) ?? true;

    /// <summary>Trophies earned since they were last announced. Marks them announced and makes the newest the title.</summary>
    public static List<Trophy> TakeNew(PlayerStats stats)
    {
        var fresh = All.Where(t => t.IsEarned(stats) && !stats.Earned.Contains(t.Id)).ToList();
        foreach (Trophy trophy in fresh) stats.Earned.Add(trophy.Id);
        if (fresh.Count > 0) stats.Title = fresh[^1].Title;
        return fresh;
    }

    /// <summary>"Fall ned i spagettien 10 ganger" in the player's language.</summary>
    public static string Describe(Trophy trophy) => Loc.F(trophy.Description, trophy.Goal);
}
