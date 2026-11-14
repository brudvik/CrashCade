using System.Numerics;

namespace CrashCade.Sim;

public sealed class RaceCar
{
    public RaceCar(int id, CarParams parameters, Track track, Vector2 position, float heading)
    {
        Id = id;
        Params = parameters;
        State = new CarState { Position = position, Heading = heading };
        TrackQuery q = track.Query(position);
        TrackHint = q.Segment;
        State.TrackDistance = q.Distance;
        PreviousState = State;
        Laps = new LapTracker(track.Length, q.Distance);
    }

    public int Id { get; }
    public CarParams Params { get; }
    public LapTracker Laps { get; }

    public CarState State;
    /// <summary>State before the latest tick, for smooth rendering between ticks.</summary>
    public CarState PreviousState;
    public CarInput Input;
    public int TrackHint;

    public bool LapTimerRunning { get; private set; }
    public float CurrentLapTime { get; private set; }
    public float? LastLapTime { get; private set; }
    public float? BestLapTime { get; private set; }

    internal void UpdateLaps(float dt)
    {
        if (LapTimerRunning) CurrentLapTime += dt;

        switch (Laps.Update(State.TrackDistance))
        {
            case LapEvent.StartLineCrossed:
                LapTimerRunning = true;
                CurrentLapTime = 0f;
                break;
            case LapEvent.LapCompleted:
                LastLapTime = CurrentLapTime;
                BestLapTime = BestLapTime is { } best ? MathF.Min(best, CurrentLapTime) : CurrentLapTime;
                CurrentLapTime = 0f;
                LapTimerRunning = true;
                State.Events |= CarEvents.LapCompleted;
                break;
        }
    }
}

/// <summary>
/// The whole race simulation, advanced in fixed ticks. Rendering, input and networking live outside;
/// they only set <see cref="RaceCar.Input"/> and read <see cref="RaceCar.State"/>.
/// </summary>
public sealed class World(Track track)
{
    public const int TickRate = 60;
    public const float TickDelta = 1f / TickRate;

    private readonly List<RaceCar> _cars = [];

    public Track Track { get; } = track;
    public IReadOnlyList<RaceCar> Cars => _cars;
    public long Tick { get; private set; }

    public RaceCar AddCar(CarParams parameters)
    {
        (Vector2 position, float heading) = Track.GridSlot(_cars.Count);
        var car = new RaceCar(_cars.Count, parameters, Track, position, heading);
        _cars.Add(car);
        return car;
    }

    public void ResetCar(RaceCar car)
    {
        CarPhysics.ResetToTrack(ref car.State, Track, ref car.TrackHint);
        car.PreviousState = car.State;
    }

    public void Step()
    {
        foreach (RaceCar car in _cars)
        {
            car.PreviousState = car.State;
            car.State.Events = CarEvents.None;
            car.State.ImpactSpeed = 0f;
            CarPhysics.Step(ref car.State, car.Input, car.Params, TickDelta);
            TrackCollision.Resolve(ref car.State, car.Params, Track, ref car.TrackHint);
        }

        for (int i = 0; i < _cars.Count; i++)
        {
            for (int j = i + 1; j < _cars.Count; j++)
            {
                CarCollision.Resolve(ref _cars[i].State, _cars[i].Params, ref _cars[j].State, _cars[j].Params);
            }
        }

        foreach (RaceCar car in _cars)
        {
            car.UpdateLaps(TickDelta);
        }

        Tick++;
    }
}
