namespace CrashCade.Sim;

public enum RacePhase
{
    Countdown,
    Racing,
    Finished,
}

public sealed class RaceSettings
{
    public int Laps = 3;
    /// <summary>Includes a short intro before the 3-2-1.</summary>
    public float CountdownSeconds = 5f;

    /// <summary>After the winner crosses the line, the others get this long to finish before the race ends.</summary>
    public float FinishGraceSeconds = 15f;
}

public sealed record RaceStanding(int Position, RaceCar Car, float? FinishTime, int LapsCompleted);

/// <summary>A fun title handed out after the race.</summary>
public sealed record RaceAward(string Title, string Detail, RaceCar Car);

public static class RaceAwards
{
    /// <summary>"Dultekongen", "Uheldigste sjåfør" and "Kamikaze", for whoever earned them (if anyone did).</summary>
    public static IReadOnlyList<RaceAward> Compute(IEnumerable<RaceCar> cars)
    {
        List<RaceCar> list = cars.ToList();
        var awards = new List<RaceAward>();
        Add(list, c => c.SpinsCaused, "Dultekongen", n => n == 1 ? "spant 1 bil" : $"spant {n} biler", awards);
        Add(list, c => c.TimesSpun, "Uheldigste sjåfør", n => n == 1 ? "spant rundt 1 gang" : $"spant rundt {n} ganger", awards);
        Add(list, c => c.HeadOns, "Kamikaze", n => n == 1 ? "1 front mot front" : $"{n} front mot front", awards);
        return awards;
    }

    private static void Add(List<RaceCar> cars, Func<RaceCar, int> count, string title, Func<int, string> detail, List<RaceAward> awards)
    {
        RaceCar? best = cars.OrderByDescending(count).ThenBy(c => c.Id).FirstOrDefault();
        if (best != null && count(best) > 0) awards.Add(new RaceAward(title, detail(count(best)), best));
    }
}

/// <summary>What the HUD needs to know about a race, whether it runs locally or on a remote host.</summary>
public interface IRaceView
{
    RacePhase Phase { get; }
    float PhaseTime { get; }
    float RaceTime { get; }
    float CountdownRemaining { get; }
    float? GraceRemaining { get; }
    int Laps { get; }
    IReadOnlyList<RaceStanding> Standings();
}

public static class RaceViewExtensions
{
    public static int PositionOf(this IRaceView view, RaceCar car)
    {
        IReadOnlyList<RaceStanding> standings = view.Standings();
        for (int i = 0; i < standings.Count; i++)
        {
            if (standings[i].Car == car) return i + 1;
        }

        return standings.Count;
    }
}

/// <summary>
/// A Classic Race on top of <see cref="World"/>: countdown, a fixed number of laps, finish order, a grace
/// period for the stragglers, results and rematch. On a network this runs on the host.
/// The caller sets <see cref="RaceCar.Input"/> for every car before <see cref="Step"/>; the race overrides
/// it during the countdown (frozen) and after a car has finished (autopilot cruise).
/// </summary>
public sealed class Race : IRaceView
{
    private readonly List<RaceCar> _finishOrder = [];

    public Race(Track track, RaceSettings? settings = null)
    {
        World = new World(track);
        Settings = settings ?? new RaceSettings();
    }

    public World World { get; }
    public RaceSettings Settings { get; }
    public IReadOnlyList<RaceCar> Cars => World.Cars;
    public int Laps => Settings.Laps;

    public RacePhase Phase { get; private set; } = RacePhase.Countdown;

    /// <summary>Seconds spent in the current phase.</summary>
    public float PhaseTime { get; private set; }

    /// <summary>Seconds since the start signal.</summary>
    public float RaceTime { get; private set; }

    public float CountdownRemaining => Phase == RacePhase.Countdown ? MathF.Max(0f, Settings.CountdownSeconds - PhaseTime) : 0f;

    /// <summary>Seconds left before the race is called, once someone has finished; otherwise null.</summary>
    public float? GraceRemaining =>
        Phase == RacePhase.Racing && _finishOrder.Count > 0
            ? MathF.Max(0f, _finishOrder[0].FinishTime!.Value + Settings.FinishGraceSeconds - RaceTime)
            : null;

    public RaceCar AddCar(string name, CarParams parameters, bool isBot = false, BotProfile? bot = null)
    {
        RaceCar car = World.AddCar(parameters);
        car.Name = name;
        car.IsBot = isBot;
        if (bot is { } profile) car.Bot = profile;
        return car;
    }

    public void Step()
    {
        foreach (RaceCar car in World.Cars)
        {
            if (Phase == RacePhase.Countdown) car.Input = default;
            else if (car.Finished) car.Input = AutoPilot.Drive(car.State, World.Track, car.TrackHint, car.Bot with { Throttle = 0.75f });
        }

        World.Step();
        foreach (HitRecord hit in World.Hits) RecordHit(hit);
        PhaseTime += World.TickDelta;

        switch (Phase)
        {
            case RacePhase.Countdown when PhaseTime >= Settings.CountdownSeconds:
                EnterPhase(RacePhase.Racing);
                break;

            case RacePhase.Racing:
                RaceTime += World.TickDelta;
                foreach (RaceCar car in World.Cars)
                {
                    if (!car.Finished && car.Laps.LapsCompleted >= Settings.Laps)
                    {
                        car.FinishTime = RaceTime;
                        _finishOrder.Add(car);
                    }
                }

                if (_finishOrder.Count == World.Cars.Count || GraceRemaining is <= 0f)
                {
                    EnterPhase(RacePhase.Finished);
                }

                break;
        }
    }

    /// <summary>Finishers in the order they crossed the line, then everyone else by how far they got.</summary>
    public IReadOnlyList<RaceStanding> Standings()
    {
        IEnumerable<RaceCar> stillRacing = World.Cars
            .Where(c => !c.Finished)
            .OrderByDescending(c => c.Laps.RaceDistance);

        return _finishOrder
            .Concat(stillRacing)
            .Select((car, i) => new RaceStanding(i + 1, car, car.FinishTime, Math.Min(car.Laps.LapsCompleted, Settings.Laps)))
            .ToList();
    }

    /// <summary>Counts a knock for the stats and awards. On a network, players report knocks to their own car.</summary>
    public void RecordHit(HitRecord hit)
    {
        if (Phase != RacePhase.Racing) return;
        if (hit.VictimId < 0 || hit.VictimId >= Cars.Count || hit.AttackerId < 0 || hit.AttackerId >= Cars.Count) return;

        RaceCar victim = Cars[hit.VictimId];
        RaceCar attacker = Cars[hit.AttackerId];
        switch (hit.Kind)
        {
            case HitKind.Spin:
            case HitKind.Pit:
                victim.TimesSpun++;
                attacker.SpinsCaused++;
                break;
            case HitKind.HeadOn:
                victim.HeadOns++;
                break;
        }
    }

    /// <summary>Rematch: everyone back on the grid and a fresh countdown.</summary>
    public void Restart()
    {
        World.ResetToGrid();
        _finishOrder.Clear();
        RaceTime = 0f;
        EnterPhase(RacePhase.Countdown);
    }

    private void EnterPhase(RacePhase phase)
    {
        Phase = phase;
        PhaseTime = 0f;
    }
}
