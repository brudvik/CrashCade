namespace CrashCade.Sim;

/// <summary>How much help those behind get: "Av", "Litt", "Normal" or "Mye". The host picks it for everyone. Sent as a byte, so only append.</summary>
public enum CatchUpLevel : byte
{
    Low,
    Normal,
    High,

    /// <summary>No tailwind, no headwind, no guaranteed turbo: a clean race.</summary>
    Off,
}

/// <summary>
/// The catch-up presets, tried out in simulated races between a good driver and one 10 % slower:
/// Low leaves the slower one ~4 s behind, Normal ~1 s (and lets them win about a third of the time),
/// High keeps everyone within a second or so.
/// </summary>
public static class CatchUpPresets
{
    /// <summary>The levels in the order the menu lists them, from none to a lot.</summary>
    public static readonly CatchUpLevel[] MenuOrder = [CatchUpLevel.Off, CatchUpLevel.Low, CatchUpLevel.Normal, CatchUpLevel.High];

    /// <summary>Reads a stored level, falling back to Normal for anything unknown.</summary>
    public static CatchUpLevel From(int value) => Enum.IsDefined((CatchUpLevel)value) ? (CatchUpLevel)value : CatchUpLevel.Normal;

    public static void Apply(CarParams p, CatchUpLevel level)
    {
        switch (level)
        {
            case CatchUpLevel.Low:
                p.CatchUpMaxBonus = 0.12f;
                p.CatchUpFullGap = 90f;
                p.CatchUpMinBonus = 0f;
                p.LeaderHeadwindMax = 0f;
                p.LeaderHeadwindLead = 80f;
                p.TurboGuaranteeShare = 1f;
                break;
            case CatchUpLevel.Off:
                p.CatchUpMaxBonus = 0f;
                p.CatchUpFullGap = 90f;
                p.CatchUpMinBonus = 0f;
                p.LeaderHeadwindMax = 0f;
                p.LeaderHeadwindLead = 80f;
                p.TurboGuaranteeShare = 1f;
                break;
            case CatchUpLevel.High:
                p.CatchUpMaxBonus = 0.32f;
                p.CatchUpFullGap = 60f;
                p.CatchUpMinBonus = 0.09f;
                p.LeaderHeadwindMax = 0.14f;
                p.LeaderHeadwindLead = 70f;
                p.TurboGuaranteeShare = 0.6f;
                break;
            default:
                var defaults = new CarParams();
                p.CatchUpMaxBonus = defaults.CatchUpMaxBonus;
                p.CatchUpFullGap = defaults.CatchUpFullGap;
                p.CatchUpMinBonus = defaults.CatchUpMinBonus;
                p.LeaderHeadwindMax = defaults.LeaderHeadwindMax;
                p.LeaderHeadwindLead = defaults.LeaderHeadwindLead;
                p.TurboGuaranteeShare = defaults.TurboGuaranteeShare;
                break;
        }
    }
}
