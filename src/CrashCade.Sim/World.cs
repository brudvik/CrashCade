using System.Numerics;

namespace CrashCade.Sim;

public sealed class RaceCar
{
    public RaceCar(int id, CarParams parameters, Track track, Vector2 position, float heading, float? distance = null)
    {
        Id = id;
        Params = parameters;
        Laps = null!; // set by ResetTo
        ResetTo(track, position, heading, distance);
    }

    public int Id { get; }
    public CarParams Params { get; }
    public LapTracker Laps { get; private set; }

    public string Name { get; set; } = "";

    /// <summary>Colour and hat, as the host settled them.</summary>
    public CarLook Look { get; set; }
    public bool IsBot { get; set; }
    public BotProfile Bot { get; set; } = BotProfile.Default;

    /// <summary>Speed and catch-up strength: the bot difficulty for bots, full for players.</summary>
    public BotSkill Skill { get; set; } = BotSkill.Human;

    /// <summary>Start-line state (<see cref="StartLine"/>): throttle down now, when it went down (seconds before GO), decided yet, boost due.</summary>
    public bool StartThrottleDown { get; set; }
    public float? StartPressAt { get; set; }
    public bool StartDecided { get; set; }
    public bool RocketDue { get; set; }

    /// <summary>The autopilot's memory for getting unstuck: how long it has been stuck facing a wall, and how long it still backs out.</summary>
    public float BotStuckTime { get; set; }
    public float BotReverseTime { get; set; }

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

    /// <summary>The use-item button was down last tick (items fire on press, not while held).</summary>
    internal bool UseItemWasDown;

    /// <summary>The boost button was down last tick.</summary>
    internal bool BoostWasDown;

    /// <summary>The horn button was down last tick.</summary>
    internal bool HornWasDown;

    /// <summary>The gift-box row this car last got a gift from, and when: one gift per row per pass.</summary>
    internal int LastGiftRow = -1;
    internal float LastGiftAt = -10f;

    /// <summary>Marble patches this car has dropped this race, for unique ids.</summary>
    internal int DropCount;

    /// <summary>Touched a wall since the lap started (for the clean-lap bonus).</summary>
    internal bool LapTouchedWall;

    /// <summary>Cars flown over during the current jump (each counts once).</summary>
    internal readonly HashSet<int> FlownOver = [];

    /// <summary>This race's points. Kept by the race on the host; a copy from the snapshots on players.</summary>
    public ScoreSheet Score { get; } = new();

    /// <summary>May get the joker from a gift box (not right after using one).</summary>
    public bool JokerAllowed { get; set; } = true;

    /// <summary>Championship points so far (including this race once it is over), for the results screen.</summary>
    public float SeriesTotal { get; set; }

    /// <summary>Races left before this car can get the joker again (0 = allowed).</summary>
    public int JokerCooldown { get; set; }

    /// <summary>Came last in the previous race: wears the rotten egg this race. Only for show.</summary>
    public bool RottenEgg { get; set; }

    /// <summary>
    /// Puts the car at a standstill at the given spot and clears all lap and race progress. <paramref name="distance"/>,
    /// if known, picks the right pass where the track crosses itself.
    /// </summary>
    public void ResetTo(Track track, Vector2 position, float heading, float? distance = null)
    {
        State = new CarState { Position = position, Heading = heading };
        TrackQuery q = track.Query(position, distance is { } d ? track.SegmentAt(d) : -1);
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
        UseItemWasDown = false;
        BoostWasDown = false;
        HornWasDown = false;
        LastGiftRow = -1;
        LastGiftAt = -10f;
        DropCount = 0;
        LapTouchedWall = false;
        FlownOver.Clear();
        Score.Reset();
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
public sealed class World
{
    public const int TickRate = 60;
    public const float TickDelta = 1f / TickRate;

    private readonly List<RaceCar> _cars = [];
    private readonly List<HitRecord> _hits = [];
    private readonly List<HitEffect> _outgoing = [];
    private readonly List<MarblePatch> _patches = [];
    private readonly List<MarblePatch> _newDrops = [];
    private readonly List<RollingBall> _balls = [];
    private readonly List<RollingBall> _newBalls = [];
    private readonly HashSet<(int Patch, int Car)> _inPatch = [];
    private readonly List<ScoreEvent> _scoreEvents = [];
    private readonly float[][] _boxReadyAt;
    private readonly Random _rng;

    public World(Track track, int seed = 0)
    {
        Track = track;
        Hazards = new Hazards(track, seed);
        _rng = new Random(seed);
        _boxReadyAt = track.Features.ItemBoxRows.Select(r => new float[r.Laterals.Length]).ToArray();
        _castleReadyAt = new float[track.Features.Castles.Count];
    }

    public Track Track { get; }

    /// <summary>The train and ball schedule. Every player's game must use the same seed.</summary>
    public Hazards Hazards { get; set; }

    /// <summary>
    /// Race time that drives the train and the ball; negative while they are off (before the start). The
    /// owner of the world sets it every tick: the race on the host, the host's race clock on a player.
    /// </summary>
    public float HazardTime { get; set; } = -1f;

    /// <summary>This world's own clock, for things that only matter locally (box respawns, marble lifetimes).</summary>
    public float Clock => Tick * TickDelta;

    /// <summary>Marbles lying on the road.</summary>
    public IReadOnlyList<MarblePatch> Patches => _patches;

    /// <summary>
    /// Marbles dropped during the last tick by cars this world simulates. On a network they must be sent to
    /// everyone else, who add them with <see cref="AddPatch"/>.
    /// </summary>
    public IReadOnlyList<MarblePatch> NewDrops => _newDrops;

    /// <summary>Rubber balls rolling along the road.</summary>
    public IReadOnlyList<RollingBall> Balls => _balls;

    /// <summary>Balls thrown during the last tick by cars this world simulates; sent to everyone else like <see cref="NewDrops"/>.</summary>
    public IReadOnlyList<RollingBall> NewBalls => _newBalls;

    /// <summary>
    /// Style points earned during the last tick by cars this world simulates (and spins caused by others'
    /// marbles, credited to the marbles' owner). On a network they go to the host, who keeps the score.
    /// </summary>
    public IReadOnlyList<ScoreEvent> ScoreEvents => _scoreEvents;

    public TrainState Train => HazardTime >= 0f ? Hazards.Train(HazardTime) : default;

    /// <summary>The bathroom shower: off, dripping or running.</summary>
    public ShowerState Shower => HazardTime >= 0f ? Hazards.Shower(HazardTime) : default;

    /// <summary>The ball (the kitchen's egg) rolling across the road, unless it is an egg that has cracked.</summary>
    public BallState? Ball => HazardTime >= 0f && Hazards.Ball(HazardTime) is { } ball && ball.Start != _crackedEgg ? ball : null;

    /// <summary>The kitchen's ball is an egg: it cracks on the first car it hits and leaves its yolk on the road.</summary>
    public bool EggBreaks => Track.Theme == TrackTheme.Kitchen;

    /// <summary>Day, evening or night (looks only: low sun, or lights on and the room dark). Decided by the host, sent in RaceStart.</summary>
    public Daylight Light { get; set; }

    /// <summary>The race is run at night.</summary>
    public bool Night
    {
        get => Light == Daylight.Night;
        set => Light = value ? Daylight.Night : Daylight.Day;
    }

    /// <summary>When the egg that cracked set off (one ball from the schedule), or NaN.</summary>
    private float _crackedEgg = float.NaN;

    /// <summary>Whether this ball from the schedule is an egg that has already cracked.</summary>
    public bool IsCracked(in BallState ball) => ball.Start == _crackedEgg;

    private readonly float[] _castleReadyAt;

    /// <summary>Whether a sand castle on the track stands (it is rubble for a while after a car went through).</summary>
    public bool CastleStanding(int index) => _castleReadyAt[index] <= Clock;

    /// <summary>The sandbox digger: away, or at work on its spot.</summary>
    public DiggerState Digger => HazardTime >= 0f ? Hazards.Digger(HazardTime) : default;

    /// <summary>Whether a gift box is there to be picked up (it is gone for a moment after someone takes it).</summary>
    public bool BoxReady(int row, int index) => _boxReadyAt[row][index] <= Clock;

    /// <summary>Adds marbles dropped in someone else's game. Ignored if already known.</summary>
    public void AddPatch(int id, int ownerId, Vector2 position, float radius, float lifetime, DropKind kind = DropKind.Marbles, float level = 0f)
    {
        if (_patches.Any(p => p.Id == id)) return;
        _patches.Add(new MarblePatch(id, ownerId, position, radius, Clock + lifetime, Clock + 1.5f, kind, level));

        // Someone cracked the egg in their game: it is gone here too.
        if (kind == DropKind.Yolk && Ball is { } egg && Vector2.Distance(egg.Position, position) < 10f) _crackedEgg = egg.Start;
    }

    /// <summary>Adds a ball thrown in someone else's game, from where it was thrown. Ignored if already known.</summary>
    public void AddBall(int id, int ownerId, float distance, float lateral, float speed, float lifetime)
    {
        if (_balls.Any(b => b.Id == id)) return;
        _balls.Add(new RollingBall(id, ownerId, Track.Wrap(distance), lateral, speed, Clock, Clock + lifetime));
    }

    /// <summary>Where a ball is on the ground, and which way it rolls.</summary>
    public (Vector2 Position, Vector2 Velocity) BallPose(in RollingBall ball)
    {
        (Vector2 p, Vector2 t) = Track.SampleAt(ball.Distance);
        return (p + new Vector2(-t.Y, t.X) * ball.Lateral, t * ball.Speed);
    }

    /// <summary>1 = furthest along the race, by race distance.</summary>
    public int PlaceOf(RaceCar car) => 1 + _cars.Count(c => c != car && c.Laps.RaceDistance > car.Laps.RaceDistance);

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
        var car = new RaceCar(_cars.Count, parameters, Track, position, heading, Track.GridDistance(_cars.Count));
        _cars.Add(car);
        return car;
    }

    /// <summary>Puts every car back on its grid slot with no progress.</summary>
    public void ResetToGrid()
    {
        foreach (RaceCar car in _cars)
        {
            (Vector2 position, float heading) = Track.GridSlot(car.Id);
            car.ResetTo(Track, position, heading, Track.GridDistance(car.Id));
        }

        _patches.Clear();
        _inPatch.Clear();
        _balls.Clear();
        _crackedEgg = float.NaN;
        foreach (float[] row in _boxReadyAt) Array.Clear(row);
        Array.Clear(_castleReadyAt);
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
        _newDrops.Clear();
        _newBalls.Clear();
        _scoreEvents.Clear();
        float leader = _cars.Count > 0 ? _cars.Max(c => c.Laps.RaceDistance) : 0f;
        // Headwind is measured against cars that can catch up themselves: leaving easy bots behind is no reason to slow down.
        float last = _cars.Where(c => !c.Finished && c.Skill.CatchUpScale > 0f).Select(c => c.Laps.RaceDistance).DefaultIfEmpty(leader).Min();
        TrainState train = Train;
        BallState? ball = Ball;
        ShowerState shower = Shower;
        DiggerState digger = Digger;

        foreach (RaceCar car in _cars)
        {
            car.PreviousState = car.State;
            car.State.Events = CarEvents.None;
            car.State.ImpactSpeed = 0f;
            if (car.RocketDue)
            {
                car.RocketDue = false;
                car.State.BoostTime = MathF.Max(car.State.BoostTime, StartLine.RocketBoostTime);
                car.State.LastBoostTier = 2;
                car.State.Events |= CarEvents.BoostStarted | CarEvents.RocketStart;
            }

            if (car.Simulated && car.State.FallTime > 0f)
            {
                Sink(car);
            }
            else if (car.Simulated)
            {
                CarParams p = car.Params;
                float gap = leader - car.Laps.RaceDistance;
                float catchUp = p.CatchUpFullGap > 0f ? Math.Clamp(gap / p.CatchUpFullGap, 0f, 1f) * p.CatchUpMaxBonus : 0f;
                if (gap > 1f) catchUp = MathF.Max(catchUp, p.CatchUpMinBonus);
                car.State.CatchUp = catchUp * car.Skill.CatchUpScale;

                // A leader far ahead of the last car meets a little headwind, so the field stays together.
                float lead = car.Laps.RaceDistance - last;
                float headwind = gap <= 0f && lead > 25f && p.LeaderHeadwindLead > 25f
                    ? Math.Clamp((lead - 25f) / (p.LeaderHeadwindLead - 25f), 0f, 1f) * p.LeaderHeadwindMax
                    : 0f;

                car.State.Headwind = headwind;
                car.State.BubbleTime = MathF.Max(0f, car.State.BubbleTime - TickDelta);
                car.State.HornTime = MathF.Max(0f, car.State.HornTime - TickDelta);
                car.State.InkTime = MathF.Max(0f, car.State.InkTime - TickDelta);
                car.State.ShrinkTime = MathF.Max(0f, car.State.ShrinkTime - TickDelta);
                car.State.MagnetTime = MathF.Max(0f, car.State.MagnetTime - TickDelta);
                RaceCar? magnetTarget = car.State.MagnetTime > 0f ? MagnetTarget(car) : null;
                float speedFactor = car.Skill.SpeedScale * (1f + car.State.CatchUp - headwind)
                    * (car.State.ShrinkTime > 0f ? p.ShrinkSpeed : 1f)
                    * (magnetTarget != null ? 1f + p.MagnetSpeedBonus : 1f);
                CarPhysics.Step(ref car.State, car.Input, p, TickDelta, speedFactor);
                if (magnetTarget != null) PullTowards(car, magnetTarget);
                TrackCollision.Resolve(ref car.State, p, Track, ref car.TrackHint);
                car.State.Ground = Track.Features.RoadHeightAt(Track, car.State.TrackDistance);
                TrackHazards.BoostPads(ref car.State, p, Track);
                TrackHazards.Ramps(ref car.State, car.PreviousState.TrackDistance, p, Track);
                TrackHazards.Surfaces(ref car.State, p, Track, TickDelta);
                TrackHazards.Drains(ref car.State, p, Track, TickDelta);
                if (shower.Phase == ShowerPhase.On) TrackHazards.Shower(ref car.State, p, Track, TickDelta);
                TrackHazards.Channels(ref car.State, p, Track);
                TrackHazards.DeepSand(ref car.State, p, Track, digger, TickDelta);
                if (train.Phase == TrainPhase.Closed) TrackHazards.ClosedCrossing(ref car.State, p, Track);
                if (ball is { } b && car.State.Ground < 0.5f && TrackHazards.HitByBall(ref car.State, p, b) && EggBreaks && b.Start != _crackedEgg) CrackEgg(car, b);
                UseItem(car);
                FireBoost(car);
                Horn(car);
                Slipstream(car);
                if (TrackHazards.OffBridge(car.State, p, Track)) StartFall(car);
            }
            else
            {
                TrackQuery q = Track.Query(car.State.Position, car.TrackHint);
                car.TrackHint = q.Segment;
                car.State.TrackDistance = q.Distance;
                car.State.Lateral = q.Lateral;
                car.State.Ground = Track.Features.RoadHeightAt(Track, q.Distance);
                // Not sent: worked out from where the car is, so a remote car leans up the tunnel wall too.
                car.State.WallRide = TrackCollision.TunnelWallRide(Track, q.Distance, q.Lateral, car.Params.Radius);
            }
        }

        ItemBoxes();
        Castles();
        MarblePatches();
        RollBalls();

        for (int i = 0; i < _cars.Count; i++)
        {
            for (int j = i + 1; j < _cars.Count; j++)
            {
                RaceCar a = _cars[i];
                RaceCar b = _cars[j];
                if (!a.Simulated && !b.Simulated) continue;
                if (a.State.Falling || b.State.Falling) continue;

                // One above the other: flying over it (a jump, which scores), or on an overpass above it (which doesn't).
                if (MathF.Abs(a.State.Level - b.State.Level) > 1f)
                {
                    RaceCar flyer = a.State.Level > b.State.Level ? a : b;
                    RaceCar below = flyer == a ? b : a;
                    float reach = a.Params.Radius + b.Params.Radius;
                    bool jumping = flyer.State.Height > 1f && MathF.Abs(a.State.Ground - b.State.Ground) < 1f;
                    if (jumping && flyer.Simulated && Vector2.DistanceSquared(a.State.Position, b.State.Position) < reach * reach && flyer.FlownOver.Add(below.Id))
                    {
                        _scoreEvents.Add(new ScoreEvent(flyer.Id, ScoreKind.Flyover));
                    }

                    continue;
                }

                if (a.Simulated && b.Simulated)
                {
                    CarState beforeA = a.State;
                    CarState beforeB = b.State;
                    (HitKind onA, HitKind onB) = CarCollision.Resolve(ref a.State, a.Params, ref b.State, b.Params);
                    if (Absorb(ref a.State, beforeA)) onA = HitKind.Bump;
                    if (Absorb(ref b.State, beforeB)) onB = HitKind.Bump;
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
            if (car.Simulated) CollectScoreEvents(car);
        }

        Tick++;
    }

    /// <summary>A soap bubble takes a spin from a knock: the car only skids, and the bubble bursts.</summary>
    private static bool Absorb(ref CarState s, in CarState before)
    {
        if (before.BubbleTime <= 0f || before.SpinTime > 0f || s.SpinTime <= 0f) return false;
        s.SpinTime = 0f;
        s.SpinRate = before.SpinRate;
        s.DizzyTime = before.DizzyTime;
        s.Drifting = before.Drifting;
        s.DriftDirection = before.DriftDirection;
        s.DriftTime = before.DriftTime;
        s.SkidTime = MathF.Max(s.SkidTime, 0.3f);
        s.Events &= ~CarEvents.Spun;
        s.PopBubble();
        return true;
    }

    /// <summary>Off the edge of a bridge: the car drops into the food and the drive is lost for a moment.</summary>
    private static void StartFall(RaceCar car)
    {
        ref CarState s = ref car.State;
        s.FallTime = TickDelta;
        s.Drifting = false;
        s.DriftDirection = 0;
        s.DriftTime = 0f;
        s.BoostTime = 0f;
        s.Events |= CarEvents.FellIn;
        car.LapTouchedWall = true;
    }

    /// <summary>Sinking into the food, then back up on the deck where it fell in.</summary>
    private void Sink(RaceCar car)
    {
        ref CarState s = ref car.State;
        CarParams p = car.Params;
        s.FallTime += TickDelta;
        s.Velocity *= 0.9f;
        s.Position += s.Velocity * TickDelta;
        s.YawRate = 0f;
        s.VerticalSpeed = 0f;
        s.Height = -MathF.Min(2.5f, s.FallTime * 3f);
        TrackQuery q = Track.Query(s.Position, car.TrackHint);
        car.TrackHint = q.Segment;
        s.TrackDistance = q.Distance;
        s.Lateral = q.Lateral;
        if (s.FallTime < p.FallDuration) return;

        float center = Track.Features.BridgeAt(Track, s.TrackDistance)?.Center ?? 0f;
        CarPhysics.ResetToTrack(ref s, Track, ref car.TrackHint);
        (_, Vector2 tangent) = Track.SampleAt(s.TrackDistance);
        s.Position += new Vector2(-tangent.Y, tangent.X) * center;
        s.Lateral = center;
        s.FallTime = 0f;
        s.ProtectedTime = p.ProtectionTime;
        s.Events |= CarEvents.Respawned;
        car.PreviousState = s;
    }

    /// <summary>Turns what happened to a car this tick into style points.</summary>
    private void CollectScoreEvents(RaceCar car)
    {
        CarEvents e = car.State.Events;
        if ((e & CarEvents.ItemPickup) != 0) _scoreEvents.Add(new ScoreEvent(car.Id, ScoreKind.Pickup));
        if ((e & CarEvents.Jumped) != 0) _scoreEvents.Add(new ScoreEvent(car.Id, ScoreKind.Jump));
        if ((e & CarEvents.SlipstreamBoost) != 0) _scoreEvents.Add(new ScoreEvent(car.Id, ScoreKind.Slipstream));
        // A long drift scores when it is finished, whether the boost fits in the store or not.
        bool driftBoost = (e & (CarEvents.BoostEarned | CarEvents.BoostWasted)) != 0 && (e & CarEvents.SlipstreamBoost) == 0;
        if (driftBoost && car.State.LastBoostTier == 2) _scoreEvents.Add(new ScoreEvent(car.Id, ScoreKind.Boost));
        if ((e & CarEvents.ItemUsed) != 0 && car.PreviousState.Item == ItemKind.Joker) _scoreEvents.Add(new ScoreEvent(car.Id, ScoreKind.Joker));

        if ((e & (CarEvents.WallHit | CarEvents.WallSlam)) != 0) car.LapTouchedWall = true;
        if ((e & CarEvents.LapCompleted) != 0)
        {
            if (!car.LapTouchedWall) _scoreEvents.Add(new ScoreEvent(car.Id, ScoreKind.CleanLap));
            car.LapTouchedWall = false;
        }

        if (!car.State.Airborne) car.FlownOver.Clear();
    }

    private void UseItem(RaceCar car)
    {
        ref CarState s = ref car.State;
        bool pressed = car.Input.UseItem && !car.UseItemWasDown;
        car.UseItemWasDown = car.Input.UseItem;
        if (s.Item == ItemKind.None) return;

        s.ItemHeldTime += TickDelta;
        if (!pressed) return;

        CarParams p = car.Params;
        switch (s.Item)
        {
            case ItemKind.Marbles:
                Drop(car, DropKind.Marbles, p.MarbleRadius, p.MarbleLifetime);
                break;
            case ItemKind.Butter:
                Drop(car, DropKind.Butter, p.ButterRadius, p.ButterLifetime);
                break;
            case ItemKind.FakeBox:
                Drop(car, DropKind.FakeBox, TrackFeatures.ItemBoxRadius, p.FakeBoxLifetime);
                break;
            case ItemKind.SandBucket:
                Drop(car, DropKind.Castle, SandCastle.Radius, p.BucketCastleLifetime);
                break;
            case ItemKind.Bubble:
                s.BubbleTime = p.BubbleTime;
                break;
            case ItemKind.Bouncer:
                int ballId = (car.Id << 16) | (++car.DropCount & 0xFFFF);
                float start = Track.Wrap(s.TrackDistance + p.Radius + RollingBall.Radius + 0.5f);
                float speed = MathF.Max(p.BouncerSpeed, s.ForwardSpeed + 12f);
                var ball = new RollingBall(ballId, car.Id, start, s.Lateral, speed, Clock, Clock + p.BouncerLifetime);
                _balls.Add(ball);
                _newBalls.Add(ball);
                break;
            case ItemKind.Spring:
                if (s.Airborne) return;
                s.VerticalSpeed = p.SpringJumpSpeed;
                s.Height = 0.01f;
                s.Events |= CarEvents.Jumped;
                break;
            case ItemKind.Turbo:
                s.BoostTime = MathF.Max(s.BoostTime, p.TurboTime);
                s.LastBoostTier = 2;
                s.Events |= CarEvents.BoostStarted;
                break;
            case ItemKind.Joker:
                // One joker per race.
                car.JokerAllowed = false;
                break;
            case ItemKind.Magnet:
                s.MagnetTime = p.MagnetTime;
                break;
            case ItemKind.Ink:
                StatusOnFront(car, HitKind.Ink, p.InkTime);
                break;
            case ItemKind.Shrink:
                StatusOnFront(car, HitKind.Shrink, p.ShrinkTime);
                break;
        }

        s.Events |= CarEvents.ItemUsed;
        s.ShiftItems();
    }

    /// <summary>
    /// The car an attack from <paramref name="car"/> goes for: the leader, or the second car if
    /// <paramref name="car"/> leads. Cars that have finished are left alone. Null if there is nobody.
    /// </summary>
    public RaceCar? FrontTarget(RaceCar car)
    {
        RaceCar? best = null;
        foreach (RaceCar other in _cars)
        {
            if (other == car || other.Finished) continue;
            if (best == null || other.Laps.RaceDistance > best.Laps.RaceDistance) best = other;
        }

        return best;
    }

    /// <summary>Ink or a shrink ray on the car in front. A car simulated elsewhere gets it via the network, like a knock.</summary>
    private void StatusOnFront(RaceCar car, HitKind kind, float time)
    {
        if (FrontTarget(car) is not { } target) return;
        HitEffect effect = HitEffect.Status(car.Id, target.Id, kind, time);
        if (target.Simulated) effect.ApplyTo(ref target.State);
        else _outgoing.Add(effect);
    }

    /// <summary>The nearest car ahead on the road within the magnet's reach, or null.</summary>
    public RaceCar? MagnetTarget(RaceCar car)
    {
        RaceCar? best = null;
        float bestAhead = float.MaxValue;
        foreach (RaceCar other in _cars)
        {
            if (other == car || other.State.Falling) continue;
            float ahead = TrackFeatures.Delta(Track, car.State.TrackDistance, other.State.TrackDistance);
            if (ahead < 1.5f || ahead > car.Params.MagnetRange || ahead >= bestAhead) continue;
            best = other;
            bestAhead = ahead;
        }

        return best;
    }

    /// <summary>The magnet tugs the car towards its target: turns its velocity that way and adds a little speed.</summary>
    private static void PullTowards(RaceCar car, RaceCar target)
    {
        ref CarState s = ref car.State;
        if (s.SpinTime > 0f || s.Airborne) return;
        Vector2 to = target.State.Position - s.Position;
        float distance = to.Length();
        if (distance < 0.5f) return;
        s.Velocity += to / distance * car.Params.MagnetPull * TickDelta;
    }

    /// <summary>Toots the horn on a press. Only for show and sound.</summary>
    private static void Horn(RaceCar car)
    {
        bool pressed = car.Input.Horn && !car.HornWasDown;
        car.HornWasDown = car.Input.Horn;
        if (!pressed) return;
        car.State.HornTime = 0.45f;
        car.State.Events |= CarEvents.Honked;
    }

    private void Drop(RaceCar car, DropKind kind, float radius, float lifetime)
    {
        float back = car.Params.Radius + radius * 0.7f + (kind is DropKind.FakeBox or DropKind.Castle ? 0.8f : 0f);
        AddOwnDrop(car, kind, car.State.Position - car.State.Forward * back, radius, lifetime);
    }

    private void AddOwnDrop(RaceCar car, DropKind kind, Vector2 position, float radius, float lifetime)
    {
        int id = (car.Id << 16) | (++car.DropCount & 0xFFFF);
        var patch = new MarblePatch(id, car.Id, position, radius, Clock + lifetime, Clock + 1.5f, kind, car.State.Ground);
        _patches.Add(patch);
        _newDrops.Add(patch);
    }

    /// <summary>The car cracked the egg: it is gone, and its yolk lies on the road (sent to everyone like a drop).</summary>
    private void CrackEgg(RaceCar car, BallState egg)
    {
        _crackedEgg = egg.Start;
        car.State.Events |= CarEvents.EggCracked;
        AddOwnDrop(car, DropKind.Yolk, egg.Position, car.Params.YolkRadius, car.Params.YolkLifetime);
    }

    /// <summary>
    /// Rolls the rubber balls along the road. A ball that reaches a car bursts on it; only a car this world
    /// simulates is spun by it (others feel it in their own game), and the thrower gets the style points.
    /// </summary>
    private void RollBalls()
    {
        for (int i = _balls.Count - 1; i >= 0; i--)
        {
            RollingBall ball = _balls[i];
            if (ball.ExpiresAt <= Clock)
            {
                _balls.RemoveAt(i);
                continue;
            }

            float distance = Track.Wrap(ball.Distance + ball.Speed * TickDelta);
            (float min, float max) = Track.Features.SafeSpanAt(Track, distance);
            float lateral = Math.Clamp(ball.Lateral, min + RollingBall.Radius, max - RollingBall.Radius);
            ball = ball with { Distance = distance, Lateral = lateral };
            _balls[i] = ball;

            (Vector2 at, Vector2 velocity) = BallPose(ball);
            foreach (RaceCar car in _cars)
            {
                if (car.Id == ball.OwnerId && Clock - ball.ThrownAt < 0.6f) continue;
                if (car.State.Height > 1.2f || car.State.Falling) continue;
                if (MathF.Abs(car.State.Ground - Track.Features.RoadHeightAt(Track, ball.Distance)) > 1.5f) continue;
                float reach = RollingBall.Radius + car.Params.Radius;
                if (Vector2.DistanceSquared(car.State.Position, at) > reach * reach) continue;

                if (car.Simulated)
                {
                    bool wasSpinning = car.State.SpinTime > 0f;
                    TrackHazards.HitByBouncer(ref car.State, car.Params, velocity);
                    if (!wasSpinning && car.State.SpinTime > 0f && ball.OwnerId != car.Id && ball.OwnerId < _cars.Count)
                    {
                        _scoreEvents.Add(new ScoreEvent(ball.OwnerId, ScoreKind.Spin));
                    }
                }

                _balls.RemoveAt(i);
                break;
            }
        }
    }

    /// <summary>Fires one stored boost on a press. Boosts fired back to back add up, to at most three boosts' worth.</summary>
    private static void FireBoost(RaceCar car)
    {
        ref CarState s = ref car.State;
        bool pressed = car.Input.Boost && !car.BoostWasDown;
        car.BoostWasDown = car.Input.Boost;
        if (!pressed || s.BoostCharges <= 0 || s.SpinTime > 0f || s.Falling) return;

        float charge = car.Params.BoostChargeTime;
        s.BoostCharges--;
        s.BoostTime = MathF.Min(s.BoostTime + charge, charge * CarState.MaxBoostCharges);
        s.LastBoostTier = 2;
        s.Events |= CarEvents.BoostStarted | CarEvents.BoostFired;
    }

    /// <summary>Tucked in close behind another car, a boost charges up.</summary>
    private void Slipstream(RaceCar car)
    {
        ref CarState s = ref car.State;
        CarParams p = car.Params;
        bool inSlip = false;
        if (!s.Airborne && s.ForwardSpeed > 14f)
        {
            Vector2 forward = s.Forward;
            Vector2 right = s.Right;
            foreach (RaceCar other in _cars)
            {
                if (other == car || other.State.Airborne || other.State.Falling || MathF.Abs(other.State.Ground - s.Ground) > 1.5f) continue;
                Vector2 d = other.State.Position - s.Position;
                float along = Vector2.Dot(d, forward);
                if (along < 2.5f || along > p.SlipstreamRange) continue;
                if (MathF.Abs(Vector2.Dot(d, right)) > 2.2f) continue;
                if (Vector2.Dot(other.State.Forward, forward) < 0.7f) continue;
                inSlip = true;
                break;
            }
        }

        s.SlipCharge = inSlip ? s.SlipCharge + TickDelta : MathF.Max(0f, s.SlipCharge - 2f * TickDelta);
        if (s.SlipCharge >= p.SlipstreamTime)
        {
            s.SlipCharge = 0f;
            s.EarnBoost(1, 1);
            s.Events |= CarEvents.SlipstreamBoost;
        }
    }

    /// <summary>
    /// Gift boxes: any car driving through one takes it (so everyone sees it vanish), but only cars simulated
    /// here get an item from it; other players get theirs in their own game.
    /// </summary>
    private void ItemBoxes()
    {
        List<ItemBoxRow> rows = Track.Features.ItemBoxRows;
        for (int r = 0; r < rows.Count; r++)
        {
            for (int i = 0; i < rows[r].Laterals.Length; i++)
            {
                if (_boxReadyAt[r][i] > Clock) continue;
                Vector2 box = TrackFeatures.BoxPosition(Track, rows[r], i);
                float boxGround = Track.Features.RoadHeightAt(Track, rows[r].Distance);
                foreach (RaceCar car in _cars)
                {
                    if (car.State.Height > 1.5f || car.State.Falling || MathF.Abs(car.State.Ground - boxGround) > 1.5f) continue;
                    float reach = car.Params.Radius + TrackFeatures.ItemBoxRadius;
                    if (Vector2.DistanceSquared(car.State.Position, box) > reach * reach) continue;

                    _boxReadyAt[r][i] = Clock + car.Params.ItemBoxRespawn;
                    car.State.Events |= CarEvents.ItemPickup;
                    car.State.LastBox = r * 16 + i;
                    // Two boxes touched side by side in one row still give only one gift.
                    bool sameRow = car.LastGiftRow == r && Clock - car.LastGiftAt < 1.5f;
                    if (car.Simulated && !sameRow)
                    {
                        car.LastGiftRow = r;
                        car.LastGiftAt = Clock;
                    }

                    if (car.Simulated && !sameRow && car.State.ItemCount >= CarState.MaxItems)
                    {
                        car.State.Events |= CarEvents.ItemStoreFull;
                    }
                    else if (car.Simulated && !sameRow)
                    {
                        // Far behind: always a turbo, so a weaker driver gets back into the race.
                        bool farBehind = car.Params.CatchUpMaxBonus > 0f && car.State.CatchUp >= car.Params.CatchUpMaxBonus * car.Params.TurboGuaranteeShare;
                        bool jokerAllowed = car.JokerAllowed && !car.State.Carries(ItemKind.Joker);
                        ItemKind item = ItemRoll.Pick(PlaceOf(car), _cars.Count, _rng.NextSingle(), _rng.NextSingle(), jokerAllowed);
                        if (item == ItemKind.FakeBox && Track.Theme == TrackTheme.Sandbox) item = ItemKind.SandBucket;
                        car.State.AddItem(farBehind && item != ItemKind.Joker ? ItemKind.Turbo : item);
                    }

                    break;
                }
            }
        }
    }

    /// <summary>
    /// Sand castles on the track: a car driving through one smashes it (every game sees it crumble, like a gift box),
    /// but only a car simulated here is slowed by it. It stands again after a while.
    /// </summary>
    private void Castles()
    {
        List<SandCastle> castles = Track.Features.Castles;
        for (int i = 0; i < castles.Count; i++)
        {
            if (_castleReadyAt[i] > Clock) continue;
            Vector2 at = TrackFeatures.CastlePosition(Track, castles[i]);
            float ground = Track.Features.RoadHeightAt(Track, castles[i].Distance);
            foreach (RaceCar car in _cars)
            {
                if (car.State.Height > 1.5f || car.State.Falling || MathF.Abs(car.State.Ground - ground) > 1.5f) continue;
                float reach = car.Params.Radius + SandCastle.Radius;
                if (Vector2.DistanceSquared(car.State.Position, at) > reach * reach) continue;
                _castleReadyAt[i] = Clock + car.Params.CastleRebuild;
                if (car.Simulated) TrackHazards.HitSandCastle(ref car.State, car.Params);
                else car.State.Events |= CarEvents.CastleSmashed;
                break;
            }
        }
    }

    /// <summary>
    /// Driving into marbles spins a car (once per patch, and not the one who just dropped them); butter and yolk
    /// make it slide. A fake gift box bursts on the first car to touch it in every game (like a real box), but
    /// only spins a car simulated here.
    /// </summary>
    private void MarblePatches()
    {
        _patches.RemoveAll(p => p.ExpiresAt <= Clock);
        _inPatch.RemoveWhere(k => !_patches.Any(p => p.Id == k.Patch));

        for (int i = _patches.Count - 1; i >= 0; i--)
        {
            MarblePatch patch = _patches[i];
            bool box = patch.Kind is DropKind.FakeBox or DropKind.Castle;
            foreach (RaceCar car in _cars)
            {
                var key = (patch.Id, car.Id);
                float reach = patch.Radius + car.Params.Radius * (box ? 1f : 0.4f);
                bool inside = car.State.Height < (box ? 1.5f : 0.4f) && !car.State.Falling && MathF.Abs(car.State.Ground - patch.Level) < 1.5f && Vector2.DistanceSquared(car.State.Position, patch.Position) < reach * reach;
                if (!inside)
                {
                    _inPatch.Remove(key);
                    continue;
                }

                if (!_inPatch.Add(key)) continue;
                if (car.Id == patch.OwnerId && Clock < patch.SafeForOwnerUntil) continue;
                if (box)
                {
                    _patches.RemoveAt(i);
                    if (car.Simulated && patch.Kind == DropKind.Castle)
                    {
                        TrackHazards.HitSandCastle(ref car.State, car.Params);
                    }
                    else if (car.Simulated)
                    {
                        bool wasBoxSpinning = car.State.SpinTime > 0f;
                        TrackHazards.HitFakeBox(ref car.State, car.Params);
                        if (!wasBoxSpinning && car.State.SpinTime > 0f) CreditSpin(patch.OwnerId, car);
                    }

                    break;
                }

                if (!car.Simulated) continue;
                if (patch.Kind is DropKind.Butter or DropKind.Yolk)
                {
                    TrackHazards.SlipOnButter(ref car.State, car.Params);
                    continue;
                }

                bool wasSpinning = car.State.SpinTime > 0f;
                TrackHazards.SlipOnMarbles(ref car.State, car.Params);
                if (!wasSpinning && car.State.SpinTime > 0f) CreditSpin(patch.OwnerId, car);
            }
        }
    }

    /// <summary>Style points to whoever dropped what spun <paramref name="victim"/> (not for spinning yourself).</summary>
    private void CreditSpin(int ownerId, RaceCar victim)
    {
        if (ownerId != victim.Id && ownerId >= 0 && ownerId < _cars.Count) _scoreEvents.Add(new ScoreEvent(ownerId, ScoreKind.Spin));
    }
}
