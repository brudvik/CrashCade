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

    /// <summary>Which race of the championship this is, how many there are, and whether the series is decided.</summary>
    SeriesInfo Series { get; }

    /// <summary>Changes whenever a new set of cars is created, so the screen knows to rebuild its car models.</summary>
    int RaceGeneration { get; }

    /// <summary>The car tuning the local car drives with.</summary>
    CarParams? LocalParams { get; }

    /// <summary>Where to draw a car this frame. <paramref name="alpha"/> is how far we are towards the next tick.</summary>
    CarState GetRenderState(RaceCar car, float alpha);

    void Tick(CarInput localInput, bool resetCar);

    /// <summary>Asks for a rematch once the race is over.</summary>
    void RequestRematch();
}

public readonly record struct SeriesInfo(int Race, int Length, bool Over);

/// <summary>A local race against bots. No network involved.</summary>
public sealed class OfflineSession : IRaceSession
{
    private readonly Championship _series;
    private readonly int _laps;
    private readonly string _playerName;
    private readonly Func<int, string?>? _botNames;
    private readonly BotDifficulty _difficulty;
    private readonly CarLook _look;
    private readonly int? _fixedSeed;
    private readonly int _bots;
    private TrackSelection _tracks;
    private Race _race;
    private bool _recorded;

    /// <param name="seed">Train and ball schedule; random if null.</param>
    /// <param name="botNames">Name for each bot by index (null or empty: the fallback name).</param>
    /// <param name="tracks">Which track to drive; with <see cref="TrackSource.Random"/> a new one every race.</param>
    /// <param name="bots">How many bots to race against: 0 (drive alone) to <see cref="MaxBots"/>.</param>
    public OfflineSession(string playerName, CarParams parameters, int laps = 3, int? seed = null, Func<int, string?>? botNames = null,
        BotDifficulty difficulty = BotDifficulty.Normal, int seriesLength = 1, TrackSelection? tracks = null, CarLook look = default, int bots = 3,
        TimeOfDay timeOfDay = TimeOfDay.Day)
    {
        TimeOfDay = timeOfDay;
        _bots = Math.Clamp(bots, 0, MaxBots);
        _series = new Championship(seriesLength);
        _laps = laps;
        _playerName = playerName;
        _botNames = botNames;
        _difficulty = difficulty;
        _look = look;
        _fixedSeed = seed;
        _tracks = tracks ?? TrackSelection.Fixed(TrackCode.Classic(TrackId.Toybox));
        LocalParams = parameters;
        _race = null!;
        LocalCar = null!;
        NewRace();
    }

    /// <summary>Day, night or random for each race.</summary>
    public TimeOfDay TimeOfDay { get; set; }

    /// <summary>A fresh race on the next track, with the same player and bots.</summary>
    private void NewRace()
    {
        int seed = _fixedSeed ?? Random.Shared.Next();
        _race = new Race(TrackCatalog.Create(_tracks.Next), new RaceSettings { Laps = _laps }, seed);
        _tracks = _tracks.Advance();
        _race.World.Light = TimeOfDayRules.Resolve(TimeOfDay, seed);
        LocalCar = _race.AddCar(_playerName, CarClasses.Apply(LocalParams, _look.Class));
        LocalCar.Look = _look;
        var freeColors = new Queue<byte>(Enumerable.Range(0, CarLook.ColorCount).Select(c => (byte)c).Where(c => c != _look.Color));
        for (int i = 0; i < _bots; i++)
        {
            CarLook botLook = CarLook.ForBot(i, freeColors.Dequeue());
            RaceCar bot = _race.AddCar(BotRoster.NameOf(i, _botNames), CarClasses.Apply(LocalParams, botLook.Class), isBot: true, BotRoster.Profiles[i], BotSkill.For(_difficulty));
            bot.Look = botLook;
        }

        RaceGeneration++;
    }

    /// <summary>The most bots offline: one of each in the roster (and a free colour for each).</summary>
    public static int MaxBots => Math.Min(BotRoster.Count, CarLook.ColorCount - 1);

    /// <summary>The track the next race will be driven on.</summary>
    public TrackCode NextTrack => _tracks.Next;

    public Track Track => _race.World.Track;
    public World World => _race.World;
    /// <summary>The race being driven, or the one just finished while its results show.</summary>
    public SeriesInfo Series => new(_recorded ? _series.RacesDone : _series.CurrentRace, _series.Length, _series.Over);
    public IRaceView View => _race;
    public IReadOnlyList<RaceCar> Cars => _race.Cars;
    public RaceCar LocalCar { get; private set; }
    public CarParams LocalParams { get; }
    public int RaceGeneration { get; private set; }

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

        if (_race.Phase == RacePhase.Finished && !_recorded)
        {
            _recorded = true;
            _series.Record(_race.Cars.Select(c => (c.Id, c.Score)));
            foreach (RaceCar car in _race.Cars) car.SeriesTotal = _series.TotalOf(car.Id);
        }
    }

    /// <summary>The next race of the championship, or a new championship once it is decided.</summary>
    public void RequestRematch()
    {
        if (_race.Phase != RacePhase.Finished) return;
        int rottenEgg = Race.RottenEggFor(_race.Standings())?.Id ?? -1;
        if (_series.Over) _series.Restart(_series.Length);
        if (_tracks.Source == TrackSource.Random) NewRace();
        else _race.Restart();
        _recorded = false;
        foreach (RaceCar car in _race.Cars)
        {
            car.RottenEgg = car.Id == rottenEgg;
            car.JokerAllowed = _series.JokerAllowed(car.Id);
            car.JokerCooldown = _series.JokerCooldown(car.Id);
            car.SeriesTotal = _series.TotalOf(car.Id);
        }
    }

    public void Dispose()
    {
    }
}
