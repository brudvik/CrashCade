namespace CrashCade.Sim;

/// <summary>Things that earn style points on top of the finishing position.</summary>
public enum ScoreKind : byte
{
    /// <summary>Made another car spin (a knock or your marbles).</summary>
    Spin,

    /// <summary>Picked up a gift.</summary>
    Pickup,

    /// <summary>Jumped (ramp or spring).</summary>
    Jump,

    /// <summary>A tier-two drift boost.</summary>
    Boost,

    /// <summary>A slipstream boost.</summary>
    Slipstream,

    /// <summary>Flew over another car.</summary>
    Flyover,

    /// <summary>A lap without touching a wall.</summary>
    CleanLap,

    /// <summary>Passed a car on the last lap.</summary>
    Comeback,

    /// <summary>Played the joker: this race's points count double. Not a style point.</summary>
    Joker = 100,
}

/// <summary>A car earned something. Worked out where the car is simulated; the race (on the host) scores it.</summary>
public readonly record struct ScoreEvent(int ScorerId, ScoreKind Kind);

/// <summary>
/// The point rules. Finishing position counts most (a win is 10); style points are small, capped per kind
/// so nobody can farm one trick, and count less the further behind the leader they are earned, so hanging
/// back to collect them doesn't pay. A car that doesn't finish keeps half its style points.
/// </summary>
public static class ScoreRules
{
    public const int KindCount = 8;
    public const int FinishBonus = 1;
    public const float MinDistanceFactor = 0.5f;
    public const int JokerCooldownRaces = 2;

    /// <summary>Points for 1st, 2nd, 3rd … place (finishers also get <see cref="FinishBonus"/>).</summary>
    public static readonly int[] PlacePoints = [10, 7, 5, 3, 2, 1, 1, 1];

    public static int PointsFor(ScoreKind kind) => kind is ScoreKind.Spin or ScoreKind.Flyover or ScoreKind.CleanLap ? 2 : 1;

    /// <summary>How many times each kind counts per race.</summary>
    public static int MaxCount(ScoreKind kind) => kind switch
    {
        ScoreKind.Slipstream or ScoreKind.Flyover or ScoreKind.CleanLap => 2,
        _ => 3,
    };

    /// <summary>1 near the leader, down to <see cref="MinDistanceFactor"/> when 150 m or more behind.</summary>
    public static float DistanceFactor(float gapToLeader) =>
        1f - (1f - MinDistanceFactor) * Math.Clamp((gapToLeader - 30f) / 120f, 0f, 1f);

    public static int PointsForPlace(int place) => place >= 1 && place <= PlacePoints.Length ? PlacePoints[place - 1] : 1;
}

/// <summary>One car's points in one race.</summary>
public sealed class ScoreSheet
{
    public int[] Counts { get; } = new int[ScoreRules.KindCount];
    public float[] Points { get; } = new float[ScoreRules.KindCount];

    /// <summary>Position points, set when the race ends (0 for a car that didn't finish).</summary>
    public int Placement { get; set; }

    /// <summary>The race is over and this car didn't make it to the line: style points are halved.</summary>
    public bool DidNotFinish { get; set; }

    public bool Joker { get; set; }

    public float Style => Points.Sum() * (DidNotFinish ? 0.5f : 1f);
    public float Total => (Placement + Style) * (Joker ? 2f : 1f);
    public int Rounded => (int)MathF.Round(Total);

    /// <summary>Counts an event if its kind isn't capped yet. Returns whether it counted.</summary>
    public bool Add(ScoreKind kind, float factor)
    {
        int k = (int)kind;
        if (k >= ScoreRules.KindCount || Counts[k] >= ScoreRules.MaxCount(kind)) return false;
        Counts[k]++;
        Points[k] += ScoreRules.PointsFor(kind) * factor;
        return true;
    }

    public void Reset()
    {
        Array.Clear(Counts);
        Array.Clear(Points);
        Placement = 0;
        DidNotFinish = false;
        Joker = false;
    }
}

/// <summary>
/// A series of races with the points added up. Players are identified by a key that survives from race to
/// race (car id offline, player id online). Playing the joker blocks a new one for the next
/// <see cref="ScoreRules.JokerCooldownRaces"/> races.
/// </summary>
public sealed class Championship(int length)
{
    private readonly Dictionary<int, float> _totals = [];
    private readonly Dictionary<int, int> _jokerCooldown = [];

    public int Length { get; private set; } = Math.Max(1, length);
    public int RacesDone { get; private set; }
    public bool Over => RacesDone >= Length;

    /// <summary>The race being driven (1-based), or the last one once the series is over.</summary>
    public int CurrentRace => Math.Min(RacesDone + 1, Length);

    public float TotalOf(int key) => _totals.GetValueOrDefault(key);

    public bool JokerAllowed(int key) => _jokerCooldown.GetValueOrDefault(key) <= 0;

    public int JokerCooldown(int key) => _jokerCooldown.GetValueOrDefault(key);

    public void Record(IEnumerable<(int Key, ScoreSheet Sheet)> results)
    {
        RacesDone++;
        foreach ((int key, ScoreSheet sheet) in results)
        {
            _totals[key] = TotalOf(key) + sheet.Total;
            _jokerCooldown[key] = sheet.Joker ? ScoreRules.JokerCooldownRaces : Math.Max(0, JokerCooldown(key) - 1);
        }
    }

    /// <summary>Starts a new series (joker cooldowns carry over).</summary>
    public void Restart(int length)
    {
        Length = Math.Max(1, length);
        RacesDone = 0;
        _totals.Clear();
    }
}
