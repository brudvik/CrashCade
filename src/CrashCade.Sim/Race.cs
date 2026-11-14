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
    public float CountdownSeconds = 3f;

    /// <summary>After the winner crosses the line, the others get this long to finish before the race ends.</summary>
    public float FinishGraceSeconds = 15f;
}

public sealed record RaceStanding(int Position, RaceCar Car, float? FinishTime, int LapsCompleted);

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
