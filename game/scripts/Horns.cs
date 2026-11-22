using CrashCade.Sim;

namespace CrashCade.Game;

/// <summary>Every hat has its own horn (<see cref="Synth.CarHorn"/>) and its own word in the comic bubble.</summary>
public static class Horns
{
    public static int VariantFor(HatKind hat) => hat switch
    {
        HatKind.PropellerCap => 1,
        HatKind.ChefHat => 2,
        HatKind.CowboyHat => 3,
        HatKind.Colander => 4,
        HatKind.Eggshell => 5,
        HatKind.TopHat or HatKind.Crown or HatKind.Laurel or HatKind.Trophy => 6,
        HatKind.VikingHelmet => 7,
        HatKind.PartyHat => 8,
        _ => 0,
    };

    /// <summary>What the horn says in the comic bubble (Norwegian; <see cref="Loc.T"/> translates).</summary>
    public static string Word(int variant) => variant switch
    {
        1 => "HONK!",
        2 => "BØØØ!",
        3 => "JIHAA!",
        4 => "PLING!",
        5 => "KVAKK!",
        6 => "TA-DAA!",
        7 => "BUUUH!",
        8 => "PRRRT!",
        _ => "TUT-TUT!",
    };
}
