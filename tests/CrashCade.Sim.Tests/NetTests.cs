using System.Diagnostics;
using System.Numerics;
using CrashCade.Net;

namespace CrashCade.Sim.Tests;

public class NetTests
{
    /// <summary>A host and some players wired together in memory.</summary>
    private sealed class Setup : IDisposable
    {
        public Setup(int players, int laps = 3, bool bots = false, TrackId track = TrackId.Toybox, TrackSelection? tracks = null, int cars = 4)
        {
            var transport = new LoopbackServerTransport();
            Server = new RaceServer(transport, new ServerOptions { Laps = laps, FillWithBots = bots, BotFillTarget = cars, Track = tracks ?? TrackSelection.Fixed(TrackCode.Classic(track)) });
            for (int i = 0; i < players; i++) Clients.Add(new RaceClient(transport.CreateClient(), $"Spiller{i}"));
        }

        public RaceServer Server { get; }
        public List<RaceClient> Clients { get; } = [];

        /// <summary>One tick everywhere. Players drive with the given function (default: autopilot).</summary>
        public void Tick(Func<RaceClient, CarInput>? drive = null)
        {
            Server.Tick();
            foreach (RaceClient client in Clients)
            {
                CarInput input = client.LocalCar is { } car && client.Track is { } track
                    ? drive?.Invoke(client) ?? AutoPilot.Drive(car.State, track, car.TrackHint)
                    : default;
                client.Tick(input, resetCar: false);
            }
        }

        public void TickUntil(Func<bool> condition, float maxSeconds = 120f, Func<RaceClient, CarInput>? drive = null)
        {
            for (int i = 0; i < maxSeconds * World.TickRate; i++)
            {
                if (condition()) return;
                Tick(drive);
            }

            Assert.Fail("Condition not reached in time.");
        }

        public void AllReady()
        {
            foreach (RaceClient client in Clients) client.SetReady(true);
        }

        public void Dispose() => Server.Dispose();
    }

    [Fact]
    public void Every_player_races_on_the_track_the_host_chose()
    {
        using var s = new Setup(players: 2, track: TrackId.Kitchen);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));
        Assert.All(s.Clients, c => Assert.Equal(TrackCode.Classic(TrackId.Kitchen), c.HostTrack.Next));

        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.Track != null));
        Assert.All(s.Clients, c => Assert.Equal(TrackCode.Classic(TrackId.Kitchen), c.Track!.Code));
        Assert.All(s.Clients, c => Assert.Single(c.Track!.Features.Bridges));
    }

    [Fact]
    public void Random_tracks_reach_every_player_whole_and_change_every_race()
    {
        using var s = new Setup(players: 2, laps: 1, tracks: TrackSelection.RandomOf(TrackTheme.Kitchen, new Random(5)));
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));
        TrackCode announced = s.Clients[0].HostTrack.Next;
        Assert.Equal(TrackSource.Random, s.Clients[0].HostTrack.Source);
        Assert.False(announced.IsClassic);

        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.Track != null));
        Track expected = TrackCatalog.Create(announced);
        foreach (RaceClient c in s.Clients)
        {
            Assert.Equal(announced, c.Track!.Code);
            Assert.Equal(expected.ControlPoints, c.Track.ControlPoints);
            Assert.Equal(expected.Length, c.Track.Length, 3);
            Assert.Equal(expected.Features.Bridges, c.Track.Features.Bridges);
        }

        // The lobby already shows the next one.
        s.TickUntil(() => s.Clients[0].HostTrack.Next != announced);
    }

    [Fact]
    public void The_host_fills_to_the_chosen_number_of_cars_and_gives_the_last_one_the_rotten_egg()
    {
        using var s = new Setup(players: 2, laps: 1, bots: true, cars: 6);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));
        Assert.All(s.Clients, c => Assert.Equal(6, c.HostCarCount));
        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.LocalCar != null));
        Assert.All(s.Clients, c => Assert.Equal(6, c.Cars.Count));
        Assert.All(s.Clients, c => Assert.DoesNotContain(c.Cars, car => car.RottenEgg));

        s.TickUntil(() => s.Clients.All(c => c.View?.Phase == RacePhase.Finished), maxSeconds: 200f);
        string last = Race.ScoreOrder(s.Clients[0].View!.Standings())[^1].Name;
        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.View?.Phase == RacePhase.Countdown));

        Assert.All(s.Clients, c => Assert.Equal(last, Assert.Single(c.Cars, car => car.RottenEgg).Name));
    }

    [Fact]
    public void Players_join_the_lobby_with_names_ids_and_a_leader()
    {
        using var s = new Setup(players: 2);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));

        RaceClient first = s.Clients[0];
        Assert.Equal(ClientStatus.Connected, first.Status);
        Assert.True(first.IsLeader);
        Assert.False(s.Clients[1].IsLeader);
        Assert.Equal(["Spiller0", "Spiller1"], first.Players.Select(p => p.Name));
        Assert.Equal(2, first.Players.Select(p => p.Color).Distinct().Count());
    }

    [Fact]
    public void Everyone_gets_the_same_hazard_seed_and_sees_marbles_others_drop()
    {
        using var s = new Setup(players: 2);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));
        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.LocalCar != null && c.View!.Phase == RacePhase.Racing));

        int seed = s.Server.Race!.World.Hazards.Seed;
        Assert.All(s.Clients, c => Assert.Equal(seed, c.World!.Hazards.Seed));

        RaceClient dropper = s.Clients[0];
        dropper.LocalCar!.State.Item = ItemKind.Marbles;
        int ticks = 0;
        s.TickUntil(() => s.Clients[1].World!.Patches.Count > 0 && s.Server.Race!.World.Patches.Count > 0, maxSeconds: 5f, drive: c =>
        {
            CarInput input = AutoPilot.Drive(c.LocalCar!.State, c.Track!, c.LocalCar.TrackHint);
            return c == dropper ? input with { UseItem = ticks++ == 2 } : input;
        });

        MarblePatch onOther = s.Clients[1].World!.Patches[0];
        Assert.Equal(dropper.LocalCar.Id, onOther.OwnerId);
        Assert.Equal(ItemKind.None, dropper.LocalCar.State.Item);
    }

    [Fact]
    public void Bots_the_host_renamed_keep_that_name_and_the_others_get_each_players_own_default()
    {
        var transport = new LoopbackServerTransport();
        using var server = new RaceServer(transport, new ServerOptions { FillWithBots = true, BotNames = i => i == 0 ? "Hostens Bot" : null });
        using var english = new RaceClient(transport.CreateClient(), "A") { BotNames = i => $"English{i}" };
        using var plain = new RaceClient(transport.CreateClient(), "B");

        for (int i = 0; i < 600 && (english.LocalCar == null || plain.LocalCar == null); i++)
        {
            server.Tick();
            english.Tick(default, false);
            plain.Tick(default, false);
            if (english.Players.Count == 2 && !english.LocalReady) { english.SetReady(true); plain.SetReady(true); }
        }

        Assert.Equal(["Hostens Bot", "English1"], english.Cars.Where(c => c.IsBot).Select(c => c.Name));
        Assert.Equal(["Hostens Bot", BotRoster.DefaultNames[1]], plain.Cars.Where(c => c.IsBot).Select(c => c.Name));
    }

    [Fact]
    public void Style_points_a_player_earns_reach_the_host_and_come_back_in_snapshots()
    {
        using var s = new Setup(players: 1);
        s.TickUntil(() => s.Clients[0].Players.Count == 1);
        s.AllReady();
        RaceClient client = s.Clients[0];
        s.TickUntil(() => client.LocalCar != null && client.View!.Phase == RacePhase.Racing);

        // The autopilot drives through the first row of gift boxes.
        s.TickUntil(() => client.LocalCar!.Score.Points[(int)ScoreKind.Pickup] > 0f, maxSeconds: 10f);
        RaceCar onHost = s.Server.Race!.Cars[client.LocalCar!.Id];
        Assert.Equal(1, onHost.Score.Counts[(int)ScoreKind.Pickup]);
        Assert.Equal(1, client.Series.Race);
    }

    [Fact]
    public void Race_starts_only_when_everyone_is_ready()
    {
        using var s = new Setup(players: 2);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));

        s.Clients[0].SetReady(true);
        for (int i = 0; i < 30; i++) s.Tick();
        Assert.Null(s.Server.Race);

        s.Clients[1].SetReady(true);
        s.TickUntil(() => s.Clients.All(c => c.LocalCar != null));
        Assert.Equal(2, s.Server.Race!.Cars.Count);
        Assert.All(s.Clients, c => Assert.Equal(2, c.Cars.Count));
    }

    [Fact]
    public void Bots_fill_up_the_grid_when_enabled()
    {
        using var s = new Setup(players: 1, bots: true);
        s.TickUntil(() => s.Clients[0].Players.Count == 1);
        s.AllReady();
        s.TickUntil(() => s.Clients[0].LocalCar != null);

        Assert.Equal(4, s.Clients[0].Cars.Count);
        Assert.Equal(3, s.Clients[0].Cars.Count(c => c.IsBot));
    }

    [Fact]
    public void Each_player_sees_the_other_car_move()
    {
        using var s = new Setup(players: 2);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));
        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.LocalCar != null));

        RaceClient a = s.Clients[0];
        RaceClient b = s.Clients[1];
        Vector2 startOfBInA = a.Cars[b.LocalCar!.Id].State.Position;

        s.TickUntil(() => a.View!.Phase == RacePhase.Racing);
        for (int i = 0; i < 3 * World.TickRate; i++) s.Tick();

        Vector2 bAsSeenByA = a.Cars[b.LocalCar.Id].State.Position;
        Vector2 bItself = b.LocalCar.State.Position;
        Assert.True(Vector2.Distance(startOfBInA, bAsSeenByA) > 20f, "A should see B drive off.");
        Assert.True(Vector2.Distance(bAsSeenByA, bItself) < 8f, "A's view of B should trail B by only ~100 ms.");
    }

    [Fact]
    public void Cars_cannot_drive_during_the_countdown()
    {
        using var s = new Setup(players: 1);
        s.TickUntil(() => s.Clients[0].Players.Count == 1);
        s.AllReady();
        s.TickUntil(() => s.Clients[0].LocalCar != null);

        RaceCar car = s.Clients[0].LocalCar!;
        Vector2 start = car.State.Position;
        for (int i = 0; i < World.TickRate; i++) s.Tick(_ => new CarInput(1f, 0f, 0f, false, false));

        Assert.Equal(RacePhase.Countdown, s.Clients[0].View!.Phase);
        Assert.Equal(start, car.State.Position);
    }

    [Fact]
    public void A_full_online_race_finishes_with_the_same_results_everywhere_and_allows_a_rematch()
    {
        using var s = new Setup(players: 2, laps: 1);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));
        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.View?.Phase == RacePhase.Finished));

        string[] hostResults = s.Server.Race!.Standings().Select(st => st.Car.Name).ToArray();
        foreach (RaceClient client in s.Clients)
        {
            Assert.Equal(hostResults, client.View!.Standings().Select(st => st.Car.Name));
            Assert.All(client.View.Standings(), st => Assert.NotNull(st.FinishTime));
        }

        int generation = s.Clients[0].RaceGeneration;
        foreach (RaceClient client in s.Clients) client.RequestRematch();
        s.TickUntil(() => s.Clients.All(c => c.RaceGeneration > generation));
        Assert.All(s.Clients, c => Assert.Equal(RacePhase.Countdown, c.View!.Phase));
    }

    [Fact]
    public void Ramming_another_player_online_spins_them_on_their_screen_and_counts_for_the_attacker()
    {
        using var s = new Setup(players: 2);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));
        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.View?.Phase == RacePhase.Racing));

        RaceClient attackerClient = s.Clients[0];
        RaceClient victimClient = s.Clients[1];
        RaceCar attacker = attackerClient.LocalCar!;
        RaceCar victim = victimClient.LocalCar!;

        // The victim parks in the middle of the start straight; let everyone see it there.
        (Vector2 spot, Vector2 tangent) = attackerClient.Track!.SampleAt(30f);
        float heading = MathF.Atan2(tangent.Y, tangent.X);
        void Park()
        {
            victim.State.Position = spot;
            victim.State.Velocity = Vector2.Zero;
            victim.State.Heading = heading;
        }

        for (int i = 0; i < 30; i++)
        {
            Park();
            attacker.State.Position = spot + new Vector2(-tangent.Y, tangent.X) * 7f + tangent * 40f;
            s.Tick(_ => default);
        }

        // The attacker comes in square from the side at speed.
        var side = new Vector2(tangent.Y, -tangent.X);
        attacker.State.Position = spot - side * 6.5f;
        attacker.State.Velocity = side * 22f;
        attacker.State.Heading = MathF.Atan2(side.Y, side.X);

        bool spun = false;
        for (int i = 0; i < World.TickRate * 2 && !spun; i++)
        {
            if (victim.State.SpinTime <= 0f && !spun) victim.State.Velocity = Vector2.Zero;
            s.Tick(c => c == attackerClient ? new CarInput(1f, 0f, 0f, false, false) : default);
            spun = victim.State.SpinTime > 0f;
        }

        Assert.True(spun, "The victim's own game should spin its car after being rammed.");
        s.TickUntil(() => victimClient.Cars[attacker.Id].SpinsCaused == 1, maxSeconds: 2f);
        Assert.Equal(1, s.Server.Race!.Cars[attacker.Id].SpinsCaused);
        Assert.Equal(1, s.Server.Race!.Cars[victim.Id].TimesSpun);
    }

    [Fact]
    public void A_player_who_leaves_mid_race_is_taken_over_by_a_bot()
    {
        using var s = new Setup(players: 2, laps: 1);
        s.TickUntil(() => s.Clients.All(c => c.Players.Count == 2));
        s.AllReady();
        s.TickUntil(() => s.Clients.All(c => c.View?.Phase == RacePhase.Racing));

        RaceClient leaver = s.Clients[1];
        int carId = leaver.LocalCar!.Id;
        leaver.Dispose();
        s.Clients.Remove(leaver);
        for (int i = 0; i < 10; i++) s.Tick();

        RaceCar car = s.Server.Race!.Cars[carId];
        Assert.True(car.IsBot);
        Assert.True(car.Simulated);
        Assert.Single(s.Clients[0].Players);

        // The race can still be finished.
        s.TickUntil(() => s.Clients[0].View!.Phase == RacePhase.Finished);
    }

    [Fact]
    public void Host_can_listen_on_several_transports_at_once()
    {
        // The host's own player on one transport, a remote player on another (like loopback + Steam).
        var local = new LoopbackServerTransport();
        var remote = new LoopbackServerTransport();
        using var server = new RaceServer(new CompositeServerTransport(local, remote), new ServerOptions { Laps = 1, FillWithBots = false });
        var clients = new[] { new RaceClient(local.CreateClient(), "Vert"), new RaceClient(remote.CreateClient(), "Gjest") };

        void Tick()
        {
            server.Tick();
            foreach (RaceClient c in clients)
            {
                CarInput input = c.LocalCar is { } car && c.Track is { } track ? AutoPilot.Drive(car.State, track, car.TrackHint) : default;
                c.Tick(input, false);
            }
        }

        for (int i = 0; i < 30 && clients.Any(c => c.Players.Count < 2); i++) Tick();
        Assert.All(clients, c => Assert.Equal(["Vert", "Gjest"], c.Players.Select(p => p.Name)));
        Assert.NotEqual(clients[0].PlayerId, clients[1].PlayerId);

        foreach (RaceClient c in clients) c.SetReady(true);
        for (int i = 0; i < 120 * World.TickRate && clients.Any(c => c.View?.Phase != RacePhase.Finished); i++) Tick();
        Assert.All(clients, c => Assert.Equal(RacePhase.Finished, c.View!.Phase));
    }

    [Fact]
    public void Remote_cars_move_smoothly_over_real_udp()
    {
        using var serverTransport = new LiteNetServerTransport(0);
        using var server = new RaceServer(serverTransport, new ServerOptions { FillWithBots = false });
        using var a = new RaceClient(new LiteNetClientTransport("127.0.0.1", serverTransport.Port), "A");
        using var b = new RaceClient(new LiteNetClientTransport("127.0.0.1", serverTransport.Port), "B");

        // Real time at 60 Hz, like the game.
        var clock = Stopwatch.StartNew();
        double next = 0;
        void Tick()
        {
            while (clock.Elapsed.TotalSeconds < next) Thread.Sleep(0);
            next += World.TickDelta;
            server.Tick();
            foreach (RaceClient c in new[] { a, b })
            {
                CarInput input = c.LocalCar is { } car && c.Track is { } track ? AutoPilot.Drive(car.State, track, car.TrackHint) : default;
                c.Tick(input, false);
            }
        }

        void TickUntil(Func<bool> condition)
        {
            for (int i = 0; i < 20 * World.TickRate && !condition(); i++) Tick();
            Assert.True(condition());
        }

        TickUntil(() => a.Players.Count == 2 && b.Players.Count == 2);
        a.SetReady(true);
        b.SetReady(true);
        TickUntil(() => a.LocalCar != null && b.LocalCar != null && a.View!.Phase == RacePhase.Racing);

        // Let B get up to speed, then watch B's car from A's screen for three seconds.
        for (int i = 0; i < 2 * World.TickRate; i++) Tick();
        RaceCar bOnA = a.Cars[b.LocalCar!.Id];
        var steps = new List<float>();
        Vector2 last = a.GetRenderState(bOnA, 0f).Position;
        for (int i = 0; i < 3 * World.TickRate; i++)
        {
            Tick();
            Vector2 now = a.GetRenderState(bOnA, 0f).Position;
            steps.Add(Vector2.Distance(last, now));
            last = now;
        }

        float mean = steps.Average();
        int uneven = steps.Count(d => d < mean * 0.6f || d > mean * 1.4f);
        Assert.True(mean > 0.2f, $"B should be moving (mean step {mean:0.000} m).");
        Assert.True(uneven <= steps.Count / 50, $"{uneven} of {steps.Count} steps were uneven (mean {mean:0.000} m, min {steps.Min():0.000}, max {steps.Max():0.000}).");
    }

    [Fact]
    public void Works_over_real_udp_on_localhost()
    {
        using var serverTransport = new LiteNetServerTransport(0);
        using var server = new RaceServer(serverTransport, new ServerOptions { FillWithBots = true });
        using var client = new RaceClient(new LiteNetClientTransport("127.0.0.1", serverTransport.Port), "Udp");

        var clock = Stopwatch.StartNew();
        bool readySent = false;
        while (clock.Elapsed < TimeSpan.FromSeconds(10) && client.LocalCar == null)
        {
            server.Tick();
            client.Tick(default, false);
            if (!readySent && client.Players.Count == 1)
            {
                client.SetReady(true);
                readySent = true;
            }

            Thread.Sleep(5);
        }

        Assert.Equal(ClientStatus.Connected, client.Status);
        Assert.NotNull(client.LocalCar);
        Assert.Equal(4, client.Cars.Count);
    }
}
