using CrashCade.Sim;

namespace CrashCade.Net;

public sealed class ServerOptions
{
    public int Laps = 3;

    /// <summary>Fill empty grid slots with bots up to <see cref="BotFillTarget"/> cars (the host's "Biler" choice).</summary>
    public bool FillWithBots = true;
    public int BotFillTarget = 4;

    /// <summary>The car everyone drives. The host's tuning panel edits this; changes apply from the next race.</summary>
    public CarParams CarParams = new();

    /// <summary>
    /// How the host picks tracks: one fixed track, or a new generated one for every race. The whole track is
    /// sent with every race start, so every game drives exactly the host's track.
    /// </summary>
    public TrackSelection Track = TrackSelection.Fixed(TrackCode.Classic(TrackId.Toybox));

    /// <summary>
    /// Bot names the host chose, by bot index. Only these are sent; a bot without one is sent nameless and
    /// every player shows it under the default name in their own language.
    /// </summary>
    public Func<int, string?>? BotNames;

    /// <summary>How strong the bots are. The host's choice.</summary>
    public BotDifficulty BotDifficulty = BotDifficulty.Normal;

    /// <summary>Races per championship.</summary>
    public int SeriesLength = 1;

    /// <summary>The catch-up level the host chose (already applied to <see cref="CarParams"/>), shown in the lobby.</summary>
    public CatchUpLevel CatchUpLevel = CatchUpLevel.Normal;

    /// <summary>Day, night or random (about one race in four at night).</summary>
    public TimeOfDay TimeOfDay = TimeOfDay.Day;
}

/// <summary>
/// The host: owns the lobby and the <see cref="Race"/>. Each player simulates their own car and sends
/// its state; the host tracks laps and finish order, drives the bots and broadcasts snapshots.
/// The host's own player connects to this like everyone else, so a dedicated server is the same code.
/// Call <see cref="Tick"/> at <see cref="World.TickRate"/>.
/// </summary>
public sealed class RaceServer : IDisposable
{
    private readonly IServerTransport _transport;
    private readonly ServerOptions _options;
    private readonly ByteWriter _writer = new();
    private readonly Dictionary<int, Player> _players = [];

    private Race? _race;
    private int _raceId;
    private readonly Dictionary<byte, RaceCar> _carByPlayer = [];
    private readonly Dictionary<byte, uint> _lastCarUpdate = [];

    /// <summary>Which player drives each car (by car id); bots are not in it.</summary>
    private readonly Dictionary<int, byte> _ownerOfCar = [];
    private CarLook[] _carLooks = [];
    private int[] _carKeys = [];
    private Championship? _series;
    private bool _recorded;

    /// <summary>The car key (player id, or 1000 + bot) that came last in the previous race and gets the rotten egg, or -1.</summary>
    private int _rottenEggKey = -1;

    private uint _tick;
    private byte _nextPlayerId = 1;
    private byte _leaderId;
    private bool _lobbyDirty;

    public RaceServer(IServerTransport transport, ServerOptions? options = null)
    {
        _transport = transport;
        _options = options ?? new ServerOptions();
        _transport.ClientConnected += OnConnected;
        _transport.ClientDisconnected += OnDisconnected;
        _transport.Received += OnReceived;
    }

    public ServerOptions Options => _options;
    public Race? Race => _race;
    public int PlayerCount => _players.Values.Count(p => p.Welcomed);

    public void Tick()
    {
        _transport.Poll();

        if (_race is { } race)
        {
            foreach (RaceCar car in race.Cars)
            {
                if (car.IsBot && car.Simulated) car.Input = AutoPilot.Drive(car, race.World);
            }

            race.Step();
            if (race.Phase == RacePhase.Finished && !_recorded && _series != null)
            {
                _recorded = true;
                _rottenEggKey = Race.RottenEggFor(race.Standings()) is { } loser ? _carKeys[loser.Id] : -1;
                _series.Record(race.Cars.Select(c => (_carKeys[c.Id], c.Score)));
                foreach (RaceCar car in race.Cars) car.SeriesTotal = _series.TotalOf(_carKeys[car.Id]);
            }

            foreach (HitEffect hit in race.World.OutgoingHits) DeliverHit(hit);
            foreach (MarblePatch drop in race.World.NewDrops) BroadcastDrop(drop, drop.ExpiresAt - race.World.Clock, except: null);
            foreach (RollingBall ball in race.World.NewBalls) BroadcastBall(ball, ball.ExpiresAt - race.World.Clock, except: null);
            if (_tick % Protocol.SendInterval == 0) BroadcastSnapshot(race);
        }

        TryStartRace();

        if (_lobbyDirty)
        {
            _lobbyDirty = false;
            BroadcastLobby();
        }

        _tick++;
    }

    public void Dispose() => _transport.Dispose();

    private void OnConnected(int connection)
    {
        _players[connection] = new Player(connection, _nextPlayerId++);
        if (_nextPlayerId == 0) _nextPlayerId = 1; // 0 means "bot" in the protocol
    }

    private void OnDisconnected(int connection)
    {
        if (!_players.Remove(connection, out Player? player)) return;

        // A player who leaves mid-race is taken over by a bot so the others can finish.
        if (_race != null && _carByPlayer.Remove(player.Id, out RaceCar? car))
        {
            car.Simulated = true;
            car.IsBot = true;
        }

        if (_leaderId == player.Id)
        {
            _leaderId = _players.Values.Where(p => p.Welcomed).Select(p => p.Id).DefaultIfEmpty((byte)0).Min();
        }

        if (PlayerCount == 0) _race = null;
        _lobbyDirty = true;
    }

    private void OnReceived(int connection, byte[] data)
    {
        if (!_players.TryGetValue(connection, out Player? player)) return;

        try
        {
            var r = new ByteReader(data);
            var type = (MessageType)r.ReadByte();
            if (type != MessageType.Hello && !player.Welcomed) return;

            switch (type)
            {
                case MessageType.Hello:
                    OnHello(player, r);
                    break;
                case MessageType.SetReady:
                    player.Ready = r.ReadBool();
                    _lobbyDirty = true;
                    break;
                case MessageType.SetFillBots:
                    bool fill = r.ReadBool();
                    if (player.Id == _leaderId)
                    {
                        _options.FillWithBots = fill;
                        _lobbyDirty = true;
                    }

                    break;
                case MessageType.CarUpdate:
                    OnCarUpdate(player, r);
                    break;
                case MessageType.HitOn:
                    OnHitFromPlayer(player, r);
                    break;
                case MessageType.ItemDrop:
                    OnDropFromPlayer(player, r);
                    break;
                case MessageType.BallThrown:
                    OnBallFromPlayer(player, r);
                    break;
                case MessageType.ScoreEvent:
                    OnScoreFromPlayer(player, r);
                    break;
            }
        }
        catch (InvalidDataException)
        {
            // Malformed packet: ignore it.
        }
    }

    private void OnHello(Player player, ByteReader r)
    {
        if (player.Welcomed) return;

        ushort version = r.ReadUShort();
        string name = r.ReadString().Trim();
        if (version == Protocol.Version)
        {
            CarLook wanted = r.ReadLook();
            player.Look = wanted with { Color = FreeColor(wanted.Color) };
        }
        else
        {
            Send(player, _writer.Begin(MessageType.Reject), Delivery.Reliable, w =>
                w.WriteString($"Hosten har en annen versjon av spillet (protokoll {Protocol.Version}, du har {version})."));
            _transport.Disconnect(player.Connection);
            return;
        }

        player.Name = name.Length == 0 ? $"Spiller {player.Id}" : name[..Math.Min(name.Length, Protocol.MaxNameLength)];
        player.Welcomed = true;
        if (_leaderId == 0) _leaderId = player.Id;

        Send(player, _writer.Begin(MessageType.Welcome), Delivery.Reliable, w => w.WriteByte(player.Id));
        _lobbyDirty = true;
    }

    private void OnCarUpdate(Player player, ByteReader r)
    {
        int raceId = r.ReadInt();
        uint sequence = r.ReadUInt();
        CarState state = r.ReadCarState(out float steer);

        if (raceId != _raceId || !_carByPlayer.TryGetValue(player.Id, out RaceCar? car)) return;
        if (_lastCarUpdate.TryGetValue(player.Id, out uint last) && sequence <= last) return;
        _lastCarUpdate[player.Id] = sequence;

        state.TrackDistance = car.State.TrackDistance;
        car.State = state;
        car.Input = new CarInput(0f, 0f, steer, false, false);
    }

    /// <summary>A player's car hit another car: apply the knock to a bot here, or pass it on to the victim's player.</summary>
    private void OnHitFromPlayer(Player player, ByteReader r)
    {
        int raceId = r.ReadInt();
        HitEffect hit = r.ReadHitEffect();
        if (raceId != _raceId || _race == null || !_carByPlayer.TryGetValue(player.Id, out RaceCar? attacker)) return;
        if (hit.AttackerId != attacker.Id || hit.VictimId == attacker.Id || hit.VictimId >= _race.Cars.Count) return;
        DeliverHit(hit);
    }

    /// <summary>A player dropped marbles: put them in the host's world (for the bots) and tell everyone else.</summary>
    private void OnDropFromPlayer(Player player, ByteReader r)
    {
        int raceId = r.ReadInt();
        (DropKind kind, int id, int owner, System.Numerics.Vector2 position, float radius, float lifetime, float level) = r.ReadMarblePatch();
        if (raceId != _raceId || _race == null || !_carByPlayer.TryGetValue(player.Id, out RaceCar? car) || owner != car.Id) return;
        if (id >> 16 != car.Id) return;

        _race.World.AddPatch(id, owner, position, radius, lifetime, kind, level);
        BroadcastDrop(new MarblePatch(id, owner, position, radius, 0f, 0f, kind, level), lifetime, except: player);
    }

    /// <summary>A player threw a rubber ball: roll it in the host's world (it can hit the bots) and tell everyone else.</summary>
    private void OnBallFromPlayer(Player player, ByteReader r)
    {
        int raceId = r.ReadInt();
        RollingBall ball = r.ReadBall(out float lifetime);
        if (raceId != _raceId || _race == null || !_carByPlayer.TryGetValue(player.Id, out RaceCar? car) || ball.OwnerId != car.Id) return;
        if (ball.Id >> 16 != car.Id) return;

        _race.World.AddBall(ball.Id, ball.OwnerId, ball.Distance, ball.Lateral, ball.Speed, lifetime);
        BroadcastBall(ball, lifetime, except: player);
    }

    private void BroadcastBall(RollingBall ball, float lifetime, Player? except)
    {
        ByteWriter w = _writer.Begin(MessageType.BallThrown);
        w.WriteInt(_raceId);
        w.WriteBall(ball, lifetime);
        foreach (Player player in _players.Values)
        {
            if (player.Welcomed && player != except) _transport.Send(player.Connection, w.Buffer, w.Length, Delivery.Reliable);
        }
    }

    /// <summary>
    /// A player's game says their car earned something. Only their own car can score, except a spin caused by
    /// someone's marbles, which the spun player's game reports for the marbles' owner.
    /// </summary>
    private void OnScoreFromPlayer(Player player, ByteReader r)
    {
        int raceId = r.ReadInt();
        int scorer = r.ReadByte();
        var kind = (ScoreKind)r.ReadByte();
        if (raceId != _raceId || _race == null || !_carByPlayer.TryGetValue(player.Id, out RaceCar? car)) return;
        if (!Enum.IsDefined(kind) || scorer >= _race.Cars.Count) return;
        if (scorer != car.Id && kind != ScoreKind.Spin) return;
        _race.AddScore(new ScoreEvent(scorer, kind));
    }

    private void BroadcastDrop(MarblePatch drop, float lifetime, Player? except)
    {
        ByteWriter w = _writer.Begin(MessageType.ItemDrop);
        w.WriteInt(_raceId);
        w.WriteMarblePatch(drop, lifetime);
        foreach (Player player in _players.Values)
        {
            if (player.Welcomed && player != except) _transport.Send(player.Connection, w.Buffer, w.Length, Delivery.Reliable);
        }
    }

    /// <summary>Counts a knock and makes sure the victim's car feels it, wherever that car is simulated.</summary>
    private void DeliverHit(HitEffect hit)
    {
        if (_race == null) return;
        _race.RecordHit(hit.Record);

        RaceCar victim = _race.Cars[hit.VictimId];
        if (victim.Simulated)
        {
            hit.ApplyTo(ref victim.State);
            return;
        }

        byte owner = _carByPlayer.FirstOrDefault(kv => kv.Value == victim).Key;
        Player? target = _players.Values.FirstOrDefault(p => p.Id == owner && p.Welcomed);
        if (target == null) return;

        ByteWriter w = _writer.Begin(MessageType.HitOn);
        w.WriteInt(_raceId);
        w.WriteHitEffect(hit);
        _transport.Send(target.Connection, w.Buffer, w.Length, Delivery.Reliable);
    }

    private void TryStartRace()
    {
        if (_race is { Phase: not RacePhase.Finished }) return;

        List<Player> players = _players.Values.Where(p => p.Welcomed).OrderBy(p => p.Id).ToList();
        if (players.Count == 0 || players.Any(p => !p.Ready)) return;

        StartRace(players);
    }

    private void StartRace(List<Player> players)
    {
        _raceId++;
        int seed = Random.Shared.Next();
        var race = new Race(TrackCatalog.Create(_options.Track.Next), new RaceSettings { Laps = _options.Laps }, seed);
        race.World.Light = TimeOfDayRules.Resolve(_options.TimeOfDay, seed);
        _options.Track = _options.Track.Advance();
        CarParams parameters = _options.CarParams.Clone();
        var looks = new List<CarLook>();
        var owners = new List<byte>();
        var sentNames = new List<string>();
        var keys = new List<int>();
        if (_series == null || _series.Over) (_series ??= new Championship(_options.SeriesLength)).Restart(_options.SeriesLength);
        _recorded = false;

        _carByPlayer.Clear();
        _ownerOfCar.Clear();
        _lastCarUpdate.Clear();
        _lastExtras = [];

        foreach (Player player in players)
        {
            RaceCar car = race.AddCar(player.Name, CarClasses.Apply(parameters, player.Look.Class));
            car.Simulated = false;
            _carByPlayer[player.Id] = car;
            _ownerOfCar[car.Id] = player.Id;
            car.Look = player.Look;
            looks.Add(car.Look);
            owners.Add(player.Id);
            sentNames.Add(player.Name);
            keys.Add(player.Id);
            player.Ready = false;
        }

        if (_options.FillWithBots)
        {
            var freeColors = new Queue<byte>(Enumerable.Range(0, CarLook.ColorCount).Select(i => (byte)i).Except(looks.Select(l => l.Color)));
            for (int i = 0; race.Cars.Count < Math.Min(_options.BotFillTarget, Protocol.MaxPlayers); i++)
            {
                int bot = i % BotRoster.Count;
                keys.Add(1000 + bot);
                string? chosen = _options.BotNames?.Invoke(bot);
                CarLook botLook = CarLook.ForBot(bot, freeColors.Count > 0 ? freeColors.Dequeue() : (byte)0);
                RaceCar botCar = race.AddCar(BotRoster.NameOf(bot, _options.BotNames), CarClasses.Apply(parameters, botLook.Class), isBot: true, BotRoster.Profiles[bot], BotSkill.For(_options.BotDifficulty));
                sentNames.Add(string.IsNullOrWhiteSpace(chosen) ? "" : chosen.Trim()[..Math.Min(chosen.Trim().Length, Protocol.MaxNameLength)]);
                botCar.Look = botLook;
                looks.Add(botCar.Look);
                owners.Add(0);
            }
        }

        _race = race;
        _carLooks = looks.ToArray();
        _carKeys = keys.ToArray();
        foreach (RaceCar car in race.Cars)
        {
            car.JokerAllowed = _series.JokerAllowed(_carKeys[car.Id]);
            car.JokerCooldown = _series.JokerCooldown(_carKeys[car.Id]);
            car.SeriesTotal = _series.TotalOf(_carKeys[car.Id]);
            car.RottenEgg = _carKeys[car.Id] == _rottenEggKey;
        }

        ByteWriter w = _writer.Begin(MessageType.RaceStart);
        w.WriteInt(_raceId);
        w.WriteInt(seed);
        w.WriteTrack(race.World.Track);
        w.WriteByte((byte)_series.CurrentRace);
        w.WriteByte((byte)_series.Length);
        w.WriteByte((byte)race.Settings.Laps);
        w.WriteFloat(race.Settings.CountdownSeconds);
        w.WriteCarParams(parameters);
        w.WriteByte((byte)race.World.Light);
        w.WriteByte((byte)race.Cars.Count);
        foreach (RaceCar car in race.Cars)
        {
            w.WriteString(sentNames[car.Id]);
            w.WriteByte((byte)Math.Min(car.JokerCooldown, 255));
            w.WriteLook(_carLooks[car.Id]);
            w.WriteByte(owners[car.Id]);
            w.WriteBool(car.RottenEgg);
        }

        Broadcast(w, Delivery.Reliable);
        _lobbyDirty = true;
    }

    private void BroadcastSnapshot(Race race)
    {
        IReadOnlyList<RaceStanding> standings = race.Standings();
        var positions = new byte[race.Cars.Count];
        foreach (RaceStanding standing in standings) positions[standing.Car.Id] = (byte)standing.Position;

        // Finish times, stats and scores change rarely: they ride along only when they changed, and now and
        // then anyway in case that snapshot was lost (snapshots are unreliable).
        ByteWriter extras = _extrasWriter.Begin(MessageType.Snapshot);
        foreach (RaceCar car in race.Cars)
        {
            extras.WriteFloat(car.FinishTime ?? -1f);
            extras.WriteByte((byte)Math.Min(car.SpinsCaused, 255));
            extras.WriteByte((byte)Math.Min(car.TimesSpun, 255));
            extras.WriteByte((byte)Math.Min(car.HeadOns, 255));
            extras.WriteScore(car);
        }

        ReadOnlySpan<byte> extrasBytes = extras.Buffer.AsSpan(1, extras.Length - 1);
        bool sendExtras = _tick - _lastExtrasTick >= ExtrasRefreshTicks || !extrasBytes.SequenceEqual(_lastExtras);
        if (sendExtras)
        {
            _lastExtras = extrasBytes.ToArray();
            _lastExtrasTick = _tick;
        }

        ByteWriter w = _writer.Begin(MessageType.Snapshot);
        w.WriteInt(_raceId);
        w.WriteUInt(_tick);
        w.WriteByte((byte)race.Phase);
        w.WriteFloat(race.PhaseTime);
        w.WriteFloat(race.RaceTime);
        w.WriteFloat(race.CountdownRemaining);
        w.WriteFloat(race.GraceRemaining ?? -1f);
        w.WriteByte((byte)((_series?.Over ?? false ? 1 : 0) | (sendExtras ? 2 : 0)));
        w.WriteByte((byte)race.Cars.Count);
        foreach (RaceCar car in race.Cars)
        {
            // The tick of the game that drove the car (the player's own clock, or ours for bots), so the other
            // games can space its states evenly even when its updates reach us unevenly.
            uint source = _ownerOfCar.TryGetValue(car.Id, out byte owner) && _lastCarUpdate.TryGetValue(owner, out uint sequence)
                ? sequence * (uint)Protocol.SendInterval
                : _tick;
            w.WriteUShort((ushort)source);
            w.WriteCarState(car.State, car.Input.Steer);
            w.WriteByte((byte)Math.Min(car.Laps.LapsCompleted, race.Settings.Laps));
            w.WriteByte(positions[car.Id]);
        }

        if (sendExtras)
        {
            foreach (byte b in extrasBytes) w.WriteByte(b);
        }

        LastSnapshotBytes = w.Length;
        Broadcast(w, Delivery.Unreliable);
    }

    /// <summary>Size of the latest snapshot in bytes (for tests and diagnostics).</summary>
    public int LastSnapshotBytes { get; private set; }

    /// <summary>Extras are sent at least this often even when nothing changed: 20 ticks = a third of a second.</summary>
    private const int ExtrasRefreshTicks = 20;
    private readonly ByteWriter _extrasWriter = new();
    private byte[] _lastExtras = [];
    private uint _lastExtrasTick;

    private void BroadcastLobby()
    {
        List<Player> players = _players.Values.Where(p => p.Welcomed).OrderBy(p => p.Id).ToList();

        ByteWriter w = _writer.Begin(MessageType.Lobby);
        w.WriteByte(_leaderId);
        w.WriteBool(_options.FillWithBots);
        w.WriteBool(_race is { Phase: not RacePhase.Finished });
        w.WriteByte((byte)_options.BotDifficulty);
        w.WriteByte((byte)_options.CatchUpLevel);
        w.WriteByte((byte)_options.TimeOfDay);
        w.WriteByte((byte)_options.SeriesLength);
        w.WriteByte((byte)Math.Clamp(_options.BotFillTarget, 1, Protocol.MaxPlayers));
        w.WriteByte((byte)_options.Track.Source);
        w.WriteTrackCode(_options.Track.Next);
        w.WriteByte((byte)players.Count);
        foreach (Player player in players)
        {
            w.WriteByte(player.Id);
            w.WriteString(player.Name);
            w.WriteLook(player.Look);
            w.WriteBool(player.Ready);
        }

        Broadcast(w, Delivery.Reliable);
    }

    /// <summary>The colour the player asked for if nobody has it, else the lowest free one.</summary>
    private byte FreeColor(byte wanted)
    {
        var used = _players.Values.Where(p => p.Welcomed).Select(p => p.Look.Color).ToHashSet();
        if (!used.Contains(wanted)) return wanted;
        for (byte c = 0; c < CarLook.ColorCount; c++)
        {
            if (!used.Contains(c)) return c;
        }

        return wanted;
    }

    private void Broadcast(ByteWriter w, Delivery delivery)
    {
        foreach (Player player in _players.Values)
        {
            if (player.Welcomed) _transport.Send(player.Connection, w.Buffer, w.Length, delivery);
        }
    }

    private void Send(Player player, ByteWriter w, Delivery delivery, Action<ByteWriter> body)
    {
        body(w);
        _transport.Send(player.Connection, w.Buffer, w.Length, delivery);
    }

    private sealed class Player(int connection, byte id)
    {
        public int Connection { get; } = connection;
        public byte Id { get; } = id;
        public string Name { get; set; } = "";
        public CarLook Look { get; set; }
        public bool Ready { get; set; }
        public bool Welcomed { get; set; }
    }
}
