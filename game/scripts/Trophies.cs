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
    public int NightRaces { get; set; }

    /// <summary>Boosts earned by drifting (not slipstream).</summary>
    public int DriftBoosts { get; set; }

    /// <summary>Bit per <see cref="CarClass"/> the player has won a race with.</summary>
    public int ClassWins { get; set; }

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
        new("night", "Nattugle", "Kjør {0} nattløp", 5, s => s.NightRaces),
        new("drift", "Sklikonge", "Lad {0} boost ved å drifte", 40, s => s.DriftBoosts),
        new("classes", "Klassereise", "Vinn med alle {0} bilklassene", 4, s => System.Numerics.BitOperations.PopCount((uint)s.ClassWins)),
    ];

    public static Trophy ById(string id) => All.First(t => t.Id == id);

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

/// <summary>
/// Garage parts that a trophy opens (parts not listed are free from the start). Hats keep their own link in
/// <see cref="Trophy.Hat"/>.
/// </summary>
public static class Unlocks
{
    private static readonly Dictionary<PaintPattern, string> Patterns = new()
    {
        [PaintPattern.Checks] = "podium",
        [PaintPattern.Flames] = "night",
        [PaintPattern.Lightning] = "classes",
        [PaintPattern.Tiger] = "drift",
    };

    private static readonly Dictionary<StickerKind, string> Stickers = new()
    {
        [StickerKind.Heart] = "butter",
        [StickerKind.Bolt] = "jumps",
        [StickerKind.Flower] = "eggs",
        [StickerKind.Smiley] = "classes",
    };

    private static readonly Dictionary<WheelStyle, string> Wheels = new()
    {
        [WheelStyle.Gold] = "win",
        [WheelStyle.Whitewall] = "champion",
        [WheelStyle.Chunky] = "bumps",
        [WheelStyle.Rainbow] = "veteran",
    };

    public static Trophy? For(PaintPattern part) => Patterns.TryGetValue(part, out string? id) ? Trophies.ById(id) : null;
    public static Trophy? For(StickerKind part) => Stickers.TryGetValue(part, out string? id) ? Trophies.ById(id) : null;
    public static Trophy? For(WheelStyle part) => Wheels.TryGetValue(part, out string? id) ? Trophies.ById(id) : null;

    /// <summary>Everything a trophy opens (hat and garage parts), in the player's language, for the trophy list.</summary>
    public static List<string> OpenedBy(Trophy trophy)
    {
        var names = new List<string>();
        if (trophy.Hat != HatKind.None) names.Add(Loc.T(CarHats.NameOf(trophy.Hat)));
        names.AddRange(Patterns.Where(p => p.Value == trophy.Id).Select(p => Loc.F("{0} (lakk)", Loc.T(CarParts.PatternNames[(int)p.Key]))));
        names.AddRange(Stickers.Where(p => p.Value == trophy.Id).Select(p => Loc.F("{0} (klistremerke)", Loc.T(CarParts.StickerNames[(int)p.Key]))));
        names.AddRange(Wheels.Where(p => p.Value == trophy.Id).Select(p => Loc.F("{0} (hjul)", Loc.T(CarParts.WheelNames[(int)p.Key]))));
        return names;
    }

    /// <summary>The look with any part the player hasn't unlocked swapped for the plain one.</summary>
    public static CarLook Allowed(CarLook look, PlayerStats stats) => look with
    {
        Pattern = For(look.Pattern)?.IsEarned(stats) == false ? PaintPattern.None : look.Pattern,
        Sticker = For(look.Sticker)?.IsEarned(stats) == false ? StickerKind.None : look.Sticker,
        Wheels = For(look.Wheels)?.IsEarned(stats) == false ? WheelStyle.Standard : look.Wheels,
    };
}
