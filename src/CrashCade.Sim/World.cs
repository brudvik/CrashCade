using System.Numerics;

namespace CrashCade.Sim;

public sealed class RaceCar
{
    public RaceCar(int id, CarParams parameters, Track track, Vector2 position, float heading)
    {
        Id = id;
        Params = parameters;
        Laps = null!; // set by ResetTo
        ResetTo(track, position, heading);
    }

    public int Id { get; }
    public CarParams Params { get; }
    public LapTracker Laps { get; private set; }

    public string Name { get; set; } = "";
    public bool IsBot { get; set; }
    public BotProfile Bot { get; set; } = BotProfile.Default;

    /// <summary>Race time when this car took the chequered flag, or null while still racing.</summary>
    public float? FinishTime { get; set; }
    public bool Finished => FinishTime.HasValue;

    /// <summary>
    /// True when this world runs the car's physics. False when the car is driven from elsewhere, e.g. a
    /// remote player whose state arrives over the network; the world then only tracks its laps and
    /// lets simulated cars bump into it without moving it.
    /// </summary>
    public bool Simulated { get; set; } = true;

    public CarState State;
    /// <summary>State before the latest tick, for smooth rendering between ticks.</summary>
    public CarState PreviousState;
    public CarInput Input;
    public int TrackHint;

    public bool LapTimerRunning { get; private set; }
    public float CurrentLapTime { get; private set; }
    public float? LastLapTime { get; private set; }
    public float? BestLapTime { get; private set; }

    /// <summary>Spins this car caused (spin or PIT on someone else).</summary>
    public int SpinsCaused { get; set; }

    /// <summary>Times this car was spun.</summary>
    public int TimesSpun { get; set; }

    /// <summary>Front-to-front crashes this car was in.</summary>
    public int HeadOns { get; set; }

    /// <summary>Puts the car at a standstill at the given spot and clears all lap and race progress.</summary>
    public void ResetTo(Track track, Vector2 position, float heading)
    {
        State = new CarState { Position = position, Heading = heading };
        TrackQuery q = track.Query(position);
        TrackHint = q.Segment;
        State.TrackDistance = q.Distance;
        PreviousState = State;
        Input = default;
        Laps = new LapTracker(track.Length, q.Distance);
        LapTimerRunning = false;
        CurrentLapTime = 0f;
        LastLapTime = null;
        BestLapTime = null;
        FinishTime = null;
        SpinsCaused = 0;
        TimesSpun = 0;
        HeadOns = 0;
    }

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
    private readonly List<HitRecord> _hits = [];
    private readonly List<HitEffect> _outgoing = [];

    public Track Track { get; } = track;

    /// <summary>Knocks during the last tick between two cars this world simulates.</summary>
    public IReadOnlyList<HitRecord> Hits => _hits;

    /// <summary>
    /// Knocks during the last tick where a car this world simulates hit a car simulated elsewhere. The victim's
    /// own game must apply them, so they have to be sent there.
    /// </summary>
    public IReadOnlyList<HitEffect> OutgoingHits => _outgoing;
    public IReadOnlyList<RaceCar> Cars => _cars;
    public long Tick { get; private set; }

    /// <summary>
    /// Our car against a car simulated elsewhere (whose state we only see). The attacker decides the hit:
    /// if we hit them, we keep our own reaction and queue theirs to be sent; if they hit us, we only get
    /// pushed apart here and wait for their game to send us the knock. Head-ons are detected by both.
    /// </summary>
    private void ResolveWithRemote(RaceCar local, RaceCar remote)
    {
        CarState keepLocal = local.State;
        CarState keepRemote = remote.State;
        (HitKind onLocal, HitKind onRemote) = CarCollision.Resolve(ref local.State, local.Params, ref remote.State, remote.Params);
        CarState hitRemote = remote.State;
        remote.State = keepRemote;

        if (onLocal != HitKind.None && onLocal != HitKind.HeadOn)
        {
            System.Numerics.Vector2 separated = local.State.Position;
            local.State = keepLocal;
            local.State.Position = separated;
        }

        if (onRemote != HitKind.None)
        {
            _outgoing.Add(new HitEffect(
                local.Id,
                remote.Id,
                onRemote,
                hitRemote.Velocity - keepRemote.Velocity,
                hitRemote.SkidTime,
                hitRemote.SpinTime > keepRemote.SpinTime ? hitRemote.SpinTime : 0f,
                hitRemote.SpinRate - keepRemote.SpinRate,
                hitRemote.DizzyTime));
        }
    }

    public RaceCar AddCar(CarParams parameters)
    {
        (Vector2 position, float heading) = Track.GridSlot(_cars.Count);
        var car = new RaceCar(_cars.Count, parameters, Track, position, heading);
        _cars.Add(car);
        return car;
    }

    /// <summary>Puts every car back on its grid slot with no progress.</summary>
    public void ResetToGrid()
    {
        foreach (RaceCar car in _cars)
        {
            (Vector2 position, float heading) = Track.GridSlot(car.Id);
            car.ResetTo(Track, position, heading);
        }
    }

    public void ResetCar(RaceCar car)
    {
        CarPhysics.ResetToTrack(ref car.State, Track, ref car.TrackHint);
        car.PreviousState = car.State;
    }

    public void Step()
    {
        _hits.Clear();
        _outgoing.Clear();
        foreach (RaceCar car in _cars)
        {
            car.PreviousState = car.State;
            car.State.Events = CarEvents.None;
            car.State.ImpactSpeed = 0f;

            if (car.Simulated)
            {
                CarPhysics.Step(ref car.State, car.Input, car.Params, TickDelta);
                TrackCollision.Resolve(ref car.State, car.Params, Track, ref car.TrackHint);
            }
            else
            {
                TrackQuery q = Track.Query(car.State.Position, car.TrackHint);
                car.TrackHint = q.Segment;
                car.State.TrackDistance = q.Distance;
            }
        }

        for (int i = 0; i < _cars.Count; i++)
        {
            for (int j = i + 1; j < _cars.Count; j++)
            {
                RaceCar a = _cars[i];
                RaceCar b = _cars[j];
                if (!a.Simulated && !b.Simulated) continue;

                if (a.Simulated && b.Simulated)
                {
                    (HitKind onA, HitKind onB) = CarCollision.Resolve(ref a.State, a.Params, ref b.State, b.Params);
                    if (onA != HitKind.None) _hits.Add(new HitRecord(b.Id, a.Id, onA));
                    if (onB != HitKind.None) _hits.Add(new HitRecord(a.Id, b.Id, onB));
                }
                else
                {
                    ResolveWithRemote(a.Simulated ? a : b, a.Simulated ? b : a);
                }
            }
        }

        foreach (RaceCar car in _cars)
        {
            car.UpdateLaps(TickDelta);
        }


        Tick++;
    }
}
