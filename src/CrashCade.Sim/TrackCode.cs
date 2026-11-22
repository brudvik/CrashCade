using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace CrashCade.Sim;

/// <summary>The world a track is set in: decides the scenery and which features the generator uses. Sent as a byte, so only append.</summary>
public enum TrackTheme : byte
{
    /// <summary>"Lekerommet": a road mat on the playroom floor, with a toy train crossing.</summary>
    Playroom,

    /// <summary>"Kjøkkenet": the kitchen floor, with a bridge over spaghetti, butter and syrup.</summary>
    Kitchen,

    /// <summary>"Badet": the bathroom floor, with a bridge over the bath water, soap on the road and rubber ducks.</summary>
    Bathroom,

    /// <summary>"Sandkassa": the sandbox, a figure-8 with an overpass and a tunnel, sand castles, a digger and a water channel.</summary>
    Sandbox,
}

/// <summary>
/// Names one track: a hand-made classic (<see cref="Version"/> 0, <see cref="Seed"/> = the <see cref="TrackId"/>) or
/// one made by <see cref="TrackGenerator"/> (<see cref="Version"/> = the generator version that made it from
/// <see cref="Seed"/>). Written as e.g. <c>L1-7KQ2MX</c>: theme letter (L playroom, K kitchen, B bathroom, S sandbox), version, six base-32 characters (30 bits).
/// Players can note a code down and drive the same track again.
/// </summary>
public readonly record struct TrackCode(TrackTheme Theme, byte Version, uint Seed)
{
    /// <summary>Seeds use 30 bits: six characters of <see cref="Alphabet"/>.</summary>
    public const uint SeedMask = (1u << 30) - 1;

    /// <summary>Crockford's base 32: no I, L, O or U, so codes are easy to read out and type.</summary>
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public bool IsClassic => Version == 0;

    /// <summary>The code of a hand-made track.</summary>
    public static TrackCode Classic(TrackId id) => new(TrackLayouts.ThemeOf(id), 0, (uint)id);

    /// <summary>A generated track from the current generator.</summary>
    public static TrackCode Generated(TrackTheme theme, uint seed) => new(theme, TrackGenerator.Version, seed & SeedMask);

    /// <summary>A new random generated track.</summary>
    public static TrackCode Random(TrackTheme theme, Random? rng = null) =>
        Generated(theme, (uint)(rng ?? System.Random.Shared).Next() & SeedMask);

    public static char ThemeLetter(TrackTheme theme) => theme switch
    {
        TrackTheme.Kitchen => 'K',
        TrackTheme.Bathroom => 'B',
        TrackTheme.Sandbox => 'S',
        _ => 'L',
    };

    public override string ToString()
    {
        var sb = new StringBuilder(9);
        sb.Append(ThemeLetter(Theme)).Append(Version).Append('-');
        for (int i = 5; i >= 0; i--) sb.Append(Alphabet[(int)((Seed >> (i * 5)) & 31)]);
        return sb.ToString();
    }

    /// <summary>
    /// Reads a code as players type it: any case, spaces and dashes optional, and the letters people confuse
    /// with digits (O, I, L) read as the digits. The theme letter and version must be first.
    /// </summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out TrackCode? code)
    {
        code = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = new(text.Trim().ToUpperInvariant().Where(c => c is not ('-' or ' ' or '·')).ToArray());
        if (s.Length != 8) return false;

        TrackTheme theme;
        switch (s[0])
        {
            case 'L':
            case 'P':
                theme = TrackTheme.Playroom;
                break;
            case 'K':
                theme = TrackTheme.Kitchen;
                break;
            case 'B':
                theme = TrackTheme.Bathroom;
                break;
            case 'S':
                theme = TrackTheme.Sandbox;
                break;
            default:
                return false;
        }

        if (!char.IsAsciiDigit(s[1])) return false;
        byte version = (byte)(s[1] - '0');

        uint seed = 0;
        for (int i = 2; i < 8; i++)
        {
            char c = s[i] switch
            {
                'O' => '0',
                'I' or 'L' => '1',
                _ => s[i],
            };
            int value = Alphabet.IndexOf(c);
            if (value < 0) return false;
            seed = (seed << 5) | (uint)value;
        }

        code = new TrackCode(theme, version, seed);
        return true;
    }
}

/// <summary>Builds a track from its code: the classic layouts by id, everything else with the generator.</summary>
public static class TrackCatalog
{
    /// <summary>Whether this game can build the track (a code from a newer generator version cannot be).</summary>
    public static bool CanBuild(TrackCode code) =>
        code.IsClassic ? code.Seed < (uint)TrackLayouts.All.Length : code.Version <= TrackGenerator.Version && code.Version >= TrackGenerator.MinVersion(code.Theme);

    /// <summary>The track for a code. Unknown codes give the first classic track.</summary>
    public static Track Create(TrackCode code)
    {
        if (!CanBuild(code)) return TrackLayouts.Create(TrackId.Toybox);
        return code.IsClassic ? TrackLayouts.Create((TrackId)code.Seed) : TrackGenerator.Generate(code.Theme, code.Seed, code.Version);
    }
}

/// <summary>How the host picks tracks.</summary>
public enum TrackSource : byte
{
    /// <summary>Always the same track (a classic or a code).</summary>
    Fixed,

    /// <summary>A new generated track of the theme for every race.</summary>
    Random,
}

/// <summary>
/// The host's choice of track. <see cref="Next"/> is the track the next race will be driven on: for
/// <see cref="TrackSource.Random"/> it is rolled again after each race (<see cref="Advance"/>), so the lobby can
/// already show (and players can save) the coming track.
/// </summary>
public readonly record struct TrackSelection(TrackSource Source, TrackCode Next)
{
    public static TrackSelection Fixed(TrackCode code) => new(TrackSource.Fixed, code);

    public static TrackSelection RandomOf(TrackTheme theme, Random? rng = null) => new(TrackSource.Random, TrackCode.Random(theme, rng));

    public TrackTheme Theme => Next.Theme;

    /// <summary>
    /// Reads a choice from the command line: a classic by name (<c>toybox</c>, <c>kitchen</c>), a theme with a new
    /// track every race (<c>random-playroom</c>, <c>random-kitchen</c>, <c>random-bathroom</c>) or a track code (<c>L1-7KQ2MX</c>).
    /// </summary>
    public static TrackSelection? Parse(string text)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "random-playroom" or "random": return RandomOf(TrackTheme.Playroom);
            case "random-kitchen": return RandomOf(TrackTheme.Kitchen);
            case "random-bathroom": return RandomOf(TrackTheme.Bathroom);
            case "random-sandbox": return RandomOf(TrackTheme.Sandbox);
        }

        if (!char.IsAsciiDigit(text.Trim().FirstOrDefault()) && Enum.TryParse(text.Trim(), ignoreCase: true, out TrackId id) && Enum.IsDefined(id))
        {
            return Fixed(TrackCode.Classic(id));
        }

        return TrackCode.TryParse(text, out TrackCode? code) && TrackCatalog.CanBuild(code.Value) ? Fixed(code.Value) : null;
    }

    /// <summary>The selection after a race on <see cref="Next"/> has started.</summary>
    public TrackSelection Advance(Random? rng = null) => Source == TrackSource.Random ? this with { Next = TrackCode.Random(Theme, rng) } : this;
}
