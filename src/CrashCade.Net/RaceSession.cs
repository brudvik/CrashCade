using CrashCade.Sim;

namespace CrashCade.Net;

/// <summary>
/// What the game screen drives, whether the race runs locally against bots or on a host over the network.
/// <see cref="Tick"/> runs once per simulation tick with the local player's input.
/// </summary>
public interface IRaceSession : IDisposable
{
    /// <summary>Null until a race exists (online: before the first race starts).</summary>
    Track? Track { get; }
    IRaceView? View { get; }
    IReadOnlyList<RaceCar> Cars { get; }
    RaceCar? LocalCar { get; }

    /// <summary>Changes whenever a new set of cars is created, so the screen knows to rebuild its car models.</summary>
    int RaceGeneration { get; }

    /// <summary>The car tuning the local car drives with.</summary>
    CarParams? LocalParams { get; }

    int ColorIndexOf(RaceCar car);

    /// <summary>Where to draw a car this frame. <paramref name="alpha"/> is how far we are towards the next tick.</summary>
    CarState GetRenderState(RaceCar car, float alpha);

    void Tick(CarInput localInput, bool resetCar);

    /// <summary>Asks for a rematch once the race is over.</summary>
    void RequestRematch();

    /// <summary>Text for the results screen footer.</summary>
    string RematchHint { get; }
}

/// <summary>A local race against bots. No network involved.</summary>
public sealed class OfflineSession : IRaceSession
{
    private static readonly (string Name, BotProfile Profile)[] Bots =
    [
        ("Turbo-Tove", new BotProfile(-3f, 1.00f, 10f, 2.0f)),
        ("Dekk-Didrik", new BotProfile(3f, 0.96f, 12f, 1.5f)),
        ("Krasj-Kari", new BotProfile(0f, 0.92f, 9f, 3.0f)),
    ];

    private readonly Race _race;

    public OfflineSession(string playerName, CarParams parameters, int laps = 3)
    {
        _race = new Race(TrackLayouts.Toybox(), new RaceSettings { Laps = laps });
        LocalParams = parameters;
        LocalCar = _race.AddCar(playerName, parameters);
        foreach ((string name, BotProfile profile) in Bots) _race.AddCar(name, parameters, isBot: true, profile);
    }

    public Track Track => _race.World.Track;
    public IRaceView View => _race;
    public IReadOnlyList<RaceCar> Cars => _race.Cars;
    public RaceCar LocalCar { get; }
    public CarParams LocalParams { get; }
    public int RaceGeneration => 1;
    public string RematchHint => "Enter / Start: omkamp";

    public int ColorIndexOf(RaceCar car) => car.Id;

    public CarState GetRenderState(RaceCar car, float alpha) => CarState.Lerp(car.PreviousState, car.State, alpha);

    public void Tick(CarInput localInput, bool resetCar)
    {
        if (resetCar && _race.Phase == RacePhase.Racing && !LocalCar.Finished) _race.World.ResetCar(LocalCar);

        foreach (RaceCar car in _race.Cars)
        {
            car.Input = car.IsBot
                ? AutoPilot.Drive(car.State, _race.World.Track, car.TrackHint, car.Bot)
                : localInput;
        }

        _race.Step();
    }

    public void RequestRematch()
    {
        if (_race.Phase == RacePhase.Finished) _race.Restart();
    }

    public void Dispose()
    {
    }
}
