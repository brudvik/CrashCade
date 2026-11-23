using CrashCade.Sim;

namespace CrashCade.Net;

public enum ClientStatus
{
    Connecting,
    Connected,
    Disconnected,
}

public sealed record LobbyPlayer(byte Id, string Name, CarLook Look, bool Ready)
{
    public byte Color => Look.Color;
}

/// <summary>
/// A player connected to a host. Simulates its own car locally (so driving always feels instant), sends
/// its state to the host, and shows everyone else slightly in the past, interpolated between snapshots.
/// </summary>
public sealed class RaceClient : IRaceSession
{
    /// <summary>How far behind the newest snapshot other cars are drawn: 6 ticks = 100 ms.</summary>
    public const float InterpolationDelayTicks = 6f;

    private readonly IClientTransport _transport;
    private readonly string _name;
    private readonly ByteWriter _writer = new();
    private readonly NetRaceView _view = new();
    private readonly Dictionary<int, SnapshotBuffer> _buffers = [];

    private World? _world;
    private RaceCar? _local;
    private readonly CarLook _look;
    private int _raceId;
    private uint _sendSequence;
    private long _clientTicks;

    private uint _newestServerTick;
    private bool _haveServerTick;

    /// <param name="look">The colour and hat the player would like; the host may change the colour if it is taken.</param>
    public RaceClient(IClientTransport transport, string name, CarLook look = default)
    {
        _transport = transport;
        _name = name;
        _look = look;
        _transport.Connected += OnConnected;
        _transport.Disconnected += reason =>
        {
            Status = ClientStatus.Disconnected;
            DisconnectReason ??= reason;
        };
        _transport.Received += OnReceived;
    }

    /// <summary>Names for bots the host didn't name, by bot index (the game's language or the player's own names).</summary>
    public Func<int, string?>? BotNames { get; set; }

    public ClientStatus Status { get; private set; } = ClientStatus.Connecting;
    public string? DisconnectReason { get; private set; }
    public byte PlayerId { get; private set; }
    public byte LeaderId { get; private set; }
    public bool IsLeader => PlayerId != 0 && PlayerId == LeaderId;
    public bool FillWithBots { get; private set; }
    public bool RaceInProgress { get; private set; }

    /// <summary>The host's choices, for the lobby.</summary>
    public BotDifficulty HostBotDifficulty { get; private set; }

    /// <summary>How the host picks tracks, and the track of the next race (from the lobby).</summary>
    public TrackSelection HostTrack { get; private set; } = TrackSelection.Fixed(TrackCode.Classic(TrackId.Toybox));
    public CatchUpLevel HostCatchUp { get; private set; }

    /// <summary>When the host runs races (day, night or random), shown in the lobby.</summary>
    public TimeOfDay HostTimeOfDay { get; private set; }
    public int HostSeriesLength { get; private set; } = 1;

    /// <summary>How many cars the host fills the grid up to with bots.</summary>
    public int HostCarCount { get; private set; } = 4;
    public IReadOnlyList<LobbyPlayer> Players { get; private set; } = [];
    public bool LocalReady => Players.FirstOrDefault(p => p.Id == PlayerId)?.Ready ?? false;

    // IRaceSession
    public Track? Track => _world?.Track;
    public World? World => _world;
    public SeriesInfo Series { get; private set; } = new(1, 1, false);
    public IRaceView? View => _world != null ? _view : null;
    public IReadOnlyList<RaceCar> Cars => _world?.Cars ?? (IReadOnlyList<RaceCar>)[];
    public RaceCar? LocalCar => _local;
    public CarParams? LocalParams => _local?.Params;
    public int RaceGeneration => _raceId;

    public void SetReady(bool ready) => SendReliable(_writer.Begin(MessageType.SetReady), w => w.WriteBool(ready));

    public void SetFillWithBots(bool fill) => SendReliable(_writer.Begin(MessageType.SetFillBots), w => w.WriteBool(fill));

    public void RequestRematch()
    {
        if (_view.Phase == RacePhase.Finished && !LocalReady) SetReady(true);
    }

    public CarState GetRenderState(RaceCar car, float alpha)
    {
        if (car == _local) return CarState.Lerp(car.PreviousState, car.State, alpha);
        if (!_buffers.TryGetValue(car.Id, out SnapshotBuffer? buffer) || !buffer.TrySample(buffer.RenderTick + alpha, out CarState s, out _)) return car.State;

        // The road height isn't sent: this game worked it out for the car this tick.
        s.Ground = car.State.Ground;
        s.WallRide = car.State.WallRide;
        return s;
    }

    public void Tick(CarInput localInput, bool resetCar)
    {
        _transport.Poll();
        _clientTicks++;
        _view.ClientTicks = _clientTicks;

        if (_world == null || _local == null) return;

        AdvanceRenderClock();

        // Other cars: put them where we draw them, so our car bumps into what we see.
        foreach (RaceCar car in _world.Cars)
        {
            if (car == _local) continue;
            if (_buffers.TryGetValue(car.Id, out SnapshotBuffer? buffer) && buffer.TrySample(buffer.RenderTick, out CarState s, out float steer))
            {
                car.State = s;
                car.Input = new CarInput(0f, 0f, steer, false, false);
            }
        }

        RacePhase phase = _view.Phase;
        if (phase != RacePhase.Finished) StartLine.Track(_local, localInput, phase == RacePhase.Countdown ? _view.CountdownRemaining : -_view.RaceTime, 0);
        if (phase == RacePhase.Countdown) localInput = new CarInput(0f, 0f, 0f, false, false, Horn: localInput.Horn);
        else if (_local.Finished) localInput = AutoPilot.Drive(_local, _world, cruise: true) with { Horn = localInput.Horn };

        if (resetCar && phase == RacePhase.Racing && !_local.Finished) _world.ResetCar(_local);

        _local.Input = localInput;
        _world.HazardTime = phase == RacePhase.Racing ? _view.RaceTime : -1f;
        _world.Step();

        foreach (ScoreEvent e in _world.ScoreEvents)
        {
            ByteWriter scoreMessage = _writer.Begin(MessageType.ScoreEvent);
            scoreMessage.WriteInt(_raceId);
            scoreMessage.WriteByte((byte)e.ScorerId);
            scoreMessage.WriteByte((byte)e.Kind);
            _transport.Send(scoreMessage.Buffer, scoreMessage.Length, Delivery.Reliable);
        }

        foreach (MarblePatch drop in _world.NewDrops)
        {
            ByteWriter dropMessage = _writer.Begin(MessageType.ItemDrop);
            dropMessage.WriteInt(_raceId);
            dropMessage.WriteMarblePatch(drop, drop.ExpiresAt - _world.Clock);
            _transport.Send(dropMessage.Buffer, dropMessage.Length, Delivery.Reliable);
        }

        foreach (RollingBall ball in _world.NewBalls)
        {
            ByteWriter ballMessage = _writer.Begin(MessageType.BallThrown);
            ballMessage.WriteInt(_raceId);
            ballMessage.WriteBall(ball, ball.ExpiresAt - _world.Clock);
            _transport.Send(ballMessage.Buffer, ballMessage.Length, Delivery.Reliable);
        }

        // We hit someone: their game applies the knock, via the host (which also counts it).
        foreach (HitEffect hit in _world.OutgoingHits)
        {
            ByteWriter report = _writer.Begin(MessageType.HitOn);
            report.WriteInt(_raceId);
            report.WriteHitEffect(hit);
            _transport.Send(report.Buffer, report.Length, Delivery.Reliable);
        }

        if (_clientTicks % Protocol.SendInterval == 0)
        {
            ByteWriter w = _writer.Begin(MessageType.CarUpdate);
            w.WriteInt(_raceId);
            w.WriteUInt(++_sendSequence);
            w.WriteCarState(_local.State, _local.Input.Steer);
            _transport.Send(w.Buffer, w.Length, Delivery.Unreliable);
        }
    }

    public void Dispose() => _transport.Dispose();

    private void OnConnected()
    {
        Status = ClientStatus.Connected;
        SendReliable(_writer.Begin(MessageType.Hello), w =>
        {
            w.WriteUShort(Protocol.Version);
            w.WriteString(_name);
            w.WriteLook(_look);
        });
    }

    private void OnReceived(byte[] data)
    {
        try
        {
            var r = new ByteReader(data);
            switch ((MessageType)r.ReadByte())
            {
                case MessageType.Welcome:
                    PlayerId = r.ReadByte();
                    break;
                case MessageType.Reject:
                    DisconnectReason = r.ReadString();
                    break;
                case MessageType.Lobby:
                    ReadLobby(r);
                    break;
                case MessageType.RaceStart:
                    ReadRaceStart(r);
                    break;
                case MessageType.Snapshot:
                    ReadSnapshot(r);
                    break;
                case MessageType.HitOn:
                    ReadHit(r);
                    break;
                case MessageType.ItemDrop:
                    ReadDrop(r);
                    break;
                case MessageType.BallThrown:
                    ReadBall(r);
                    break;
            }
        }
        catch (InvalidDataException)
        {
            // Malformed packet: ignore it.
        }
    }

    private void ReadLobby(ByteReader r)
    {
        LeaderId = r.ReadByte();
        FillWithBots = r.ReadBool();
        RaceInProgress = r.ReadBool();
        HostBotDifficulty = (BotDifficulty)Math.Min(r.ReadByte(), (byte)2);
        HostCatchUp = CatchUpPresets.From(r.ReadByte());
        HostTimeOfDay = TimeOfDayRules.From(r.ReadByte());
        HostSeriesLength = Math.Max((int)r.ReadByte(), 1);
        HostCarCount = Math.Clamp((int)r.ReadByte(), 1, Protocol.MaxPlayers);
        var source = (TrackSource)Math.Min(r.ReadByte(), (byte)TrackSource.Random);
        HostTrack = new TrackSelection(source, r.ReadTrackCode());
        int count = r.ReadByte();
        var players = new List<LobbyPlayer>(count);
        for (int i = 0; i < count; i++)
        {
            byte id = r.ReadByte();
            string name = r.ReadString();
            CarLook look = r.ReadLook();
            players.Add(new LobbyPlayer(id, name, look, r.ReadBool()));
        }

        Players = players;
    }

    private void ReadRaceStart(ByteReader r)
    {
        int raceId = r.ReadInt();
        int seed = r.ReadInt();
        Track track = r.ReadTrack();
        int seriesRace = r.ReadByte();
        int seriesLength = r.ReadByte();
        int laps = r.ReadByte();
        float countdown = r.ReadFloat();
        CarParams parameters = r.ReadCarParams();
        Daylight light = TimeOfDayRules.LightFrom(r.ReadByte());
        int count = r.ReadByte();

        var world = new World(track, seed) { Light = light };
        RaceCar? local = null;
        int bots = 0;
        for (int i = 0; i < count; i++)
        {
            string name = r.ReadString();
            int jokerCooldown = r.ReadByte();
            CarLook look = r.ReadLook();
            byte owner = r.ReadByte();
            bool rottenEgg = r.ReadBool();
            if (owner == 0 && name.Length == 0) name = BotRoster.NameOf(bots, BotNames);
            if (owner == 0) bots++;

            RaceCar car = world.AddCar(CarClasses.Apply(parameters, look.Class));
            car.Name = name;
            car.Look = look;
            car.IsBot = owner == 0;
            car.Simulated = owner == PlayerId;
            car.JokerCooldown = jokerCooldown;
            car.JokerAllowed = jokerCooldown == 0;
            car.RottenEgg = rottenEgg;
            if (owner == PlayerId) local = car;
        }

        // Not in this race (joined while it was running): wait in the lobby for the next one.
        if (local == null) return;

        _raceId = raceId;
        Series = new SeriesInfo(Math.Max(1, seriesRace), Math.Max(1, seriesLength), false);
        _world = world;
        _local = local;
        _buffers.Clear();
        _haveServerTick = false;
        _view.Reset(world.Cars, laps, countdown, _clientTicks);
    }

    /// <summary>Someone else dropped marbles or butter.</summary>
    private void ReadDrop(ByteReader r)
    {
        int raceId = r.ReadInt();
        (DropKind kind, int id, int owner, System.Numerics.Vector2 position, float radius, float lifetime, float level) = r.ReadMarblePatch();
        if (raceId != _raceId || _world == null || owner == _local?.Id) return;
        _world.AddPatch(id, owner, position, radius, lifetime, kind, level);
    }

    /// <summary>Someone else threw a rubber ball: roll it here too, so it can hit us.</summary>
    private void ReadBall(ByteReader r)
    {
        int raceId = r.ReadInt();
        RollingBall ball = r.ReadBall(out float lifetime);
        if (raceId != _raceId || _world == null || ball.OwnerId == _local?.Id) return;
        _world.AddBall(ball.Id, ball.OwnerId, ball.Distance, ball.Lateral, ball.Speed, lifetime);
    }

    /// <summary>Someone hit our car: feel it.</summary>
    private void ReadHit(ByteReader r)
    {
        int raceId = r.ReadInt();
        HitEffect hit = r.ReadHitEffect();
        if (raceId != _raceId || _local == null || hit.VictimId != _local.Id) return;
        hit.ApplyTo(ref _local.State);
    }

    private void ReadSnapshot(ByteReader r)
    {
        int raceId = r.ReadInt();
        if (raceId != _raceId || _world == null) return;

        uint tick = r.ReadUInt();
        var phase = (RacePhase)r.ReadByte();
        float phaseTime = r.ReadFloat();
        float raceTime = r.ReadFloat();
        float countdown = r.ReadFloat();
        float grace = r.ReadFloat();
        byte flags = r.ReadByte();
        bool seriesOver = (flags & 1) != 0;
        bool hasExtras = (flags & 2) != 0;
        int count = r.ReadByte();
        if (count != _world.Cars.Count) return;

        bool newest = !_haveServerTick || tick > _newestServerTick;
        if (!newest) return;

        for (int i = 0; i < count; i++)
        {
            RaceCar car = _world.Cars[i];
            ushort source = r.ReadUShort();
            CarState state = r.ReadCarState(out float steer);
            int laps = r.ReadByte();
            int position = r.ReadByte();
            if (car != _local)
            {
                if (!_buffers.TryGetValue(car.Id, out SnapshotBuffer? buffer)) _buffers[car.Id] = buffer = new SnapshotBuffer();
                buffer.Add(source, state, steer);
            }

            _view.SetCar(car.Id, position, laps);
        }

        if (hasExtras)
        {
            foreach (RaceCar car in _world.Cars)
            {
                float finish = r.ReadFloat();
                car.SpinsCaused = r.ReadByte();
                car.TimesSpun = r.ReadByte();
                car.HeadOns = r.ReadByte();
                r.ReadScore(car);
                car.FinishTime = finish >= 0f ? finish : null;
            }
        }

        Series = Series with { Over = seriesOver };
        _view.SetRace(phase, phaseTime, raceTime, countdown, grace >= 0f ? grace : null, _clientTicks);
        _newestServerTick = tick;
        _haveServerTick = true;
    }

    /// <summary>
    /// Runs a clock that trails the newest snapshot by the interpolation delay. It ticks at a steady rate and
    /// is corrected only slowly, and not at all for small errors: packets arrive unevenly, and chasing every
    /// arrival makes the other cars visibly speed up and slow down.
    /// </summary>
    private void AdvanceRenderClock()
    {
        foreach (SnapshotBuffer buffer in _buffers.Values) buffer.AdvanceClock();
    }

    private void SendReliable(ByteWriter w, Action<ByteWriter> body)
    {
        body(w);
        _transport.Send(w.Buffer, w.Length, Delivery.Reliable);
    }

    /// <summary>Recent snapshots of one remote car, for interpolation.</summary>
    private sealed class SnapshotBuffer
    {
        private const int Capacity = 32;
        private readonly List<(uint Tick, CarState State, float Steer)> _entries = [];
        private long _newest = -1;

        /// <summary>Where this car is drawn on its driver's clock: trails the newest state by the interpolation delay.</summary>
        public float RenderTick { get; private set; }

        /// <summary>A state stamped with the driving game's tick (16 bits on the wire, unwrapped here). Repeats are skipped.</summary>
        public void Add(ushort source, CarState state, float steer)
        {
            long tick = _newest < 0 ? source : _newest + (short)(ushort)(source - (ushort)_newest);
            if (tick <= _newest) return;
            if (_newest < 0) RenderTick = tick - InterpolationDelayTicks;
            _newest = tick;
            _entries.Add(((uint)tick, state, steer));
            if (_entries.Count > Capacity) _entries.RemoveAt(0);
        }

        /// <summary>
        /// One tick on: steady, corrected only slowly and not for small errors, since states arrive unevenly and
        /// chasing every arrival makes the car visibly speed up and slow down.
        /// </summary>
        public void AdvanceClock()
        {
            if (_newest < 0) return;
            float target = _newest - InterpolationDelayTicks;
            RenderTick += 1f;
            float error = target - RenderTick;
            if (MathF.Abs(error) > 20f) RenderTick = target;
            else if (MathF.Abs(error) > 1.5f) RenderTick += error * 0.02f;
        }

        public bool TrySample(float tick, out CarState state, out float steer)
        {
            state = default;
            steer = 0f;
            if (_entries.Count == 0) return false;

            if (tick <= _entries[0].Tick)
            {
                (_, state, steer) = _entries[0];
                return true;
            }

            for (int i = 1; i < _entries.Count; i++)
            {
                if (tick <= _entries[i].Tick)
                {
                    var (t0, s0, steer0) = _entries[i - 1];
                    var (t1, s1, steer1) = _entries[i];
                    float t = (tick - t0) / Math.Max(1u, t1 - t0);
                    state = CarState.Lerp(s0, s1, t);
                    steer = steer0 + (steer1 - steer0) * t;
                    return true;
                }
            }

            // Newer than anything we have (late packets): hold the newest rather than guess.
            (_, state, steer) = _entries[^1];
            return true;
        }
    }

    /// <summary>The host's race as seen by this player, ticking forward locally between snapshots.</summary>
    private sealed class NetRaceView : IRaceView
    {
        private IReadOnlyList<RaceCar> _cars = [];
        private int[] _positions = [];
        private int[] _laps = [];
        private RacePhase _phase;
        private float _phaseTime;
        private float _raceTime;
        private float _countdown;
        private float? _grace;
        private long _receivedAt;

        public long ClientTicks { get; set; }
        public int Laps { get; private set; }

        private float Elapsed => (ClientTicks - _receivedAt) * World.TickDelta;
        private bool CountdownOver => _phase == RacePhase.Countdown && _countdown - Elapsed <= 0f;

        public RacePhase Phase => CountdownOver ? RacePhase.Racing : _phase;
        public float CountdownRemaining => _phase == RacePhase.Countdown ? MathF.Max(0f, _countdown - Elapsed) : 0f;
        public float PhaseTime => CountdownOver ? Elapsed - _countdown : _phaseTime + Elapsed;

        public float RaceTime => _phase switch
        {
            RacePhase.Countdown => CountdownOver ? Elapsed - _countdown : 0f,
            RacePhase.Racing => _raceTime + Elapsed,
            _ => _raceTime,
        };

        public float? GraceRemaining => _grace is { } g && _phase == RacePhase.Racing ? MathF.Max(0f, g - Elapsed) : null;

        public void Reset(IReadOnlyList<RaceCar> cars, int laps, float countdown, long now)
        {
            _cars = cars;
            Laps = laps;
            _positions = Enumerable.Range(1, cars.Count).ToArray();
            _laps = new int[cars.Count];
            SetRace(RacePhase.Countdown, 0f, 0f, countdown, null, now);
        }

        public void SetCar(int carId, int position, int laps)
        {
            _positions[carId] = position;
            _laps[carId] = laps;
        }

        public void SetRace(RacePhase phase, float phaseTime, float raceTime, float countdown, float? grace, long now)
        {
            _phase = phase;
            _phaseTime = phaseTime;
            _raceTime = raceTime;
            _countdown = countdown;
            _grace = grace;
            _receivedAt = now;
        }

        public IReadOnlyList<RaceStanding> Standings() => _cars
            .OrderBy(c => _positions[c.Id])
            .Select((c, i) => new RaceStanding(i + 1, c, c.FinishTime, _laps[c.Id]))
            .ToList();
    }
}
