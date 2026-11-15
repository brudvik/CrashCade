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

    /// <summary>The local simulation: track features, train, ball, gift boxes and marbles. Null before a race exists.</summary>
    World? World { get; }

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
}

/// <summary>A local race against bots. No network involved.</summary>
public sealed class OfflineSession : IRaceSession
{
    private readonly Race _race;

    /// <param name="seed">Train and ball schedule; random if null.</param>
    /// <param name="botNames">Name for each bot by index (null or empty: the fallback name).</param>
    public OfflineSession(string playerName, CarParams parameters, int laps = 3, int? seed = null, Func<int, string?>? botNames = null)
    {
        _race = new Race(TrackLayouts.Toybox(), new RaceSettings { Laps = laps }, seed ?? Random.Shared.Next());
        LocalParams = parameters;
        LocalCar = _race.AddCar(playerName, parameters);
        for (int i = 0; i < 3; i++) _race.AddCar(BotRoster.NameOf(i, botNames), parameters, isBot: true, BotRoster.Profiles[i]);
    }

    public Track Track => _race.World.Track;
    public World World => _race.World;
    public IRaceView View => _race;
    public IReadOnlyList<RaceCar> Cars => _race.Cars;
    public RaceCar LocalCar { get; }
    public CarParams LocalParams { get; }
    public int RaceGeneration => 1;

    public int ColorIndexOf(RaceCar car) => car.Id;

    public CarState GetRenderState(RaceCar car, float alpha) => CarState.Lerp(car.PreviousState, car.State, alpha);

    public void Tick(CarInput localInput, bool resetCar)
    {
        if (resetCar && _race.Phase == RacePhase.Racing && !LocalCar.Finished) _race.World.ResetCar(LocalCar);

        foreach (RaceCar car in _race.Cars)
        {
            car.Input = car.IsBot
                ? AutoPilot.Drive(car, _race.World)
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
