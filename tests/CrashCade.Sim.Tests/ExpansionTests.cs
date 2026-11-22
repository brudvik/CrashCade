using System.Numerics;
using CrashCade.Net;

namespace CrashCade.Sim.Tests;

/// <summary>The horn, the magnet, ink, the shrink ray and the compact snapshots.</summary>
public class ExpansionTests
{
    private static readonly CarInput FullThrottle = new(1f, 0f, 0f, false, false);

    private static void Place(World world, RaceCar car, float distance, float lateral = 0f, float speed = 0f)
    {
        (Vector2 p, Vector2 t) = world.Track.SampleAt(distance);
        car.ResetTo(world.Track, p + new Vector2(-t.Y, t.X) * lateral, MathF.Atan2(t.Y, t.X));
        car.State.Velocity = t * speed;
    }

    private static CarEvents Run(World world, RaceCar watched, float seconds, Action? beforeStep = null)
    {
        CarEvents seen = CarEvents.None;
        for (int i = 0; i < seconds * World.TickRate; i++)
        {
            beforeStep?.Invoke();
            world.Step();
            seen |= watched.State.Events;
        }

        return seen;
    }

    [Fact]
    public void The_horn_toots_once_per_press()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());
        int honks = 0;
        for (int i = 0; i < 60; i++)
        {
            car.Input = FullThrottle with { Horn = i < 30 };
            world.Step();
            if (car.State.Events.HasFlag(CarEvents.Honked)) honks++;
        }

        Assert.Equal(1, honks);
        Assert.Equal(0f, car.State.HornTime);
    }

    [Fact]
    public void Ink_lands_on_the_leader_and_a_bubble_takes_it()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar leader = world.AddCar(new CarParams());
        RaceCar thrower = world.AddCar(new CarParams());
        Place(world, leader, 60f, 0f, 15f);
        Place(world, thrower, 30f, 0f, 15f);
        thrower.State.Item = ItemKind.Ink;
        thrower.State.Item2 = ItemKind.Ink;

        int tick = 0;
        CarEvents seen = Run(world, leader, 0.2f, () =>
        {
            leader.Input = FullThrottle;
            thrower.Input = FullThrottle with { UseItem = tick++ == 1 };
        });

        Assert.True(seen.HasFlag(CarEvents.Inked));
        Assert.True(leader.State.InkTime > 3f);
        Assert.Equal(0f, thrower.State.InkTime);

        leader.State.InkTime = 0f;
        leader.State.BubbleTime = 5f;
        tick = 0;
        seen = Run(world, leader, 0.2f, () => thrower.Input = FullThrottle with { UseItem = tick++ == 1 });
        Assert.True(seen.HasFlag(CarEvents.BubblePopped));
        Assert.Equal(0f, leader.State.InkTime);
    }

    [Fact]
    public void A_shrunk_car_is_slower_and_easier_to_spin()
    {
        float TopSpeed(bool shrunk)
        {
            var world = new World(TrackLayouts.Toybox());
            RaceCar car = world.AddCar(new CarParams());
            Place(world, car, 20f);
            for (int i = 0; i < 3 * World.TickRate; i++)
            {
                if (shrunk) car.State.ShrinkTime = 1f;
                car.Input = AutoPilot.Drive(car.State, world.Track, car.TrackHint);
                world.Step();
            }

            return car.State.Velocity.Length();
        }

        Assert.True(TopSpeed(shrunk: true) < TopSpeed(shrunk: false) * 0.92f);

        // A side hit too soft to spin a normal car spins a shrunk one.
        HitKind SideHit(bool shrunk)
        {
            var p = new CarParams();
            var victim = new CarState { Position = Vector2.Zero, Heading = 0f, ShrinkTime = shrunk ? 3f : 0f };
            var attacker = new CarState { Position = new Vector2(0f, -2.3f), Heading = MathF.PI / 2f, Velocity = new Vector2(0f, 8f) };
            (HitKind onVictim, _) = CarCollision.Resolve(ref victim, p, ref attacker, p);
            return onVictim;
        }

        Assert.Equal(HitKind.Bump, SideHit(shrunk: false));
        Assert.Equal(HitKind.Spin, SideHit(shrunk: true));
    }

    [Fact]
    public void The_magnet_pulls_a_car_closer_to_the_one_ahead()
    {
        float GapAfter(bool magnet)
        {
            var world = new World(TrackLayouts.Toybox());
            RaceCar front = world.AddCar(new CarParams());
            RaceCar behind = world.AddCar(new CarParams());
            Place(world, front, 60f, 0f, 20f);
            Place(world, behind, 30f, 0f, 20f);
            if (magnet) behind.State.Item = ItemKind.Magnet;
            int tick = 0;
            Run(world, behind, 2.5f, () =>
            {
                front.Input = AutoPilot.Drive(front.State, world.Track, front.TrackHint);
                behind.Input = AutoPilot.Drive(behind.State, world.Track, behind.TrackHint) with { UseItem = tick++ == 1 };
            });
            return TrackFeatures.Delta(world.Track, behind.State.TrackDistance, front.State.TrackDistance);
        }

        Assert.True(GapAfter(magnet: true) < GapAfter(magnet: false) - 4f);
    }

    [Fact]
    public void The_new_gifts_go_mostly_to_cars_at_the_back()
    {
        int Count(int place, ItemKind kind) => Enumerable.Range(0, 1000).Count(i => ItemRoll.Pick(place, 4, i / 1000f) == kind);
        foreach (ItemKind kind in new[] { ItemKind.Magnet, ItemKind.Ink, ItemKind.Shrink })
        {
            Assert.True(Count(4, kind) > Count(1, kind), $"{kind} should favour the back.");
            Assert.True(Count(4, kind) > 20, $"{kind} should turn up at the back.");
        }

        Assert.Equal(0, Count(1, ItemKind.Magnet));
        Assert.Equal(0, Count(1, ItemKind.Shrink));
    }

    [Fact]
    public void A_car_state_survives_the_compact_encoding()
    {
        var s = new CarState
        {
            Position = new Vector2(-312.4567f, 845.123f),
            Velocity = new Vector2(33.3f, -12.7f),
            Heading = -2.5f,
            YawRate = 9.1f,
            Drifting = true,
            DriftDirection = -1,
            DriftTime = 1.23f,
            BoostTime = 2.4f,
            DizzyTime = 0.5f,
            Height = 3.21f,
            HornTime = 0.3f,
            ShrinkTime = 2f,
            InkTime = 1f,
            MagnetTime = 1f,
            BubbleTime = 4f,
        };
        var w = new ByteWriter();
        w.WriteCarState(s, -0.5f);
        Assert.Equal(21, w.Length);

        CarState r = new ByteReader(w.Buffer[..w.Length]).ReadCarState(out float steer);
        Assert.True(Vector2.Distance(s.Position, r.Position) < 0.03f);
        Assert.True(Vector2.Distance(s.Velocity, r.Velocity) < 0.01f);
        Assert.True(MathF.Abs(CarPhysics.WrapAngle(s.Heading - r.Heading)) < 0.001f);
        Assert.Equal(s.YawRate, r.YawRate, 2);
        Assert.Equal(-1, r.DriftDirection);
        Assert.Equal(s.DriftTime, r.DriftTime, 1);
        Assert.Equal(s.BoostTime, r.BoostTime, 1);
        Assert.Equal(s.Height, r.Height, 2);
        Assert.Equal(-0.5f, steer, 2);
        Assert.True(r.HornTime > 0f && r.ShrinkTime > 0f && r.InkTime > 0f && r.MagnetTime > 0f && r.BubbleTime > 0f);
    }

    private static Track BathroomTrack() => TrackGenerator.Generate(TrackTheme.Bathroom, 1234);

    [Fact]
    public void A_drain_pulls_a_car_in_and_spins_it_over_the_middle()
    {
        Track track = BathroomTrack();
        Drain drain = Assert.Single(track.Features.Drains);
        var world = new World(track);
        RaceCar car = world.AddCar(new CarParams());

        // Rolling slowly past the edge of the swirl: pulled towards the middle.
        Place(world, car, drain.Distance - 2f, drain.Lateral + drain.Radius * 0.7f, 4f);
        System.Numerics.Vector2 middle = TrackFeatures.DrainPosition(track, drain);
        float before = System.Numerics.Vector2.Distance(car.State.Position, middle);
        for (int i = 0; i < 20; i++)
        {
            car.Input = default;
            world.Step();
        }

        float after = System.Numerics.Vector2.Distance(car.State.Position, middle);
        Assert.True(after < before - 0.3f, $"The drain should pull the car in ({before:0.00} → {after:0.00} m).");

        // Straight over the middle: spun round.
        Place(world, car, drain.Distance - 6f, drain.Lateral, 12f);
        CarEvents seen = Run(world, car, 1f, () => car.Input = FullThrottle);
        Assert.True(seen.HasFlag(CarEvents.DrainSwirled));
        Assert.True(seen.HasFlag(CarEvents.Spun));
    }

    [Fact]
    public void The_shower_runs_now_and_then_and_slows_cars_under_it()
    {
        Track track = BathroomTrack();
        Shower shower = Assert.Single(track.Features.Showers);
        var world = new World(track, seed: 7);
        var phases = Enumerable.Range(0, 600).Select(i => world.Hazards.Shower(i * 0.1f).Phase).ToList();
        Assert.Contains(ShowerPhase.Dripping, phases);
        Assert.Contains(ShowerPhase.On, phases);
        Assert.True(phases.Count(p => p == ShowerPhase.Off) > phases.Count / 3, "Mostly off.");

        float SpeedThrough(bool on)
        {
            var w = new World(track, seed: 7);
            RaceCar car = w.AddCar(new CarParams());
            float time = Enumerable.Range(0, 600).Select(i => i * 0.1f).First(t => w.Hazards.Shower(t).Phase == (on ? ShowerPhase.On : ShowerPhase.Off));
            Place(w, car, shower.Start + 1f, 0f, 28f);
            for (int i = 0; i < 30; i++)
            {
                w.HazardTime = time;
                car.Input = AutoPilot.Drive(car.State, w.Track, car.TrackHint);
                w.Step();
            }

            return car.State.Velocity.Length();
        }

        Assert.True(SpeedThrough(on: true) < SpeedThrough(on: false) - 4f);
    }

    [Fact]
    public void Drains_and_showers_travel_with_the_track()
    {
        Track track = BathroomTrack();
        var w = new ByteWriter();
        w.WriteTrack(track);
        Track back = new ByteReader(w.Buffer[..w.Length]).ReadTrack();
        Assert.Equal(track.Features.Drains, back.Features.Drains);
        Assert.Equal(track.Features.Showers, back.Features.Showers);
    }

    /// <summary>A host and two players wired together in memory.</summary>
    private sealed class Online : IDisposable
    {
        public Online(bool bots = false)
        {
            var transport = new LoopbackServerTransport();
            Server = new RaceServer(transport, new ServerOptions { FillWithBots = bots, BotFillTarget = 8 });
            Clients = [new RaceClient(transport.CreateClient(), "A"), new RaceClient(transport.CreateClient(), "B")];
        }

        public RaceServer Server { get; }
        public RaceClient[] Clients { get; }

        public void Tick(Func<RaceClient, CarInput, CarInput>? drive = null)
        {
            Server.Tick();
            foreach (RaceClient c in Clients)
            {
                CarInput input = c.LocalCar is { } car ? AutoPilot.Drive(car.State, c.Track!, car.TrackHint) : default;
                c.Tick(drive?.Invoke(c, input) ?? input, resetCar: false);
            }
        }

        public void Until(Func<bool> condition, float seconds = 30f, Func<RaceClient, CarInput, CarInput>? drive = null)
        {
            for (int i = 0; i < seconds * World.TickRate; i++)
            {
                if (condition()) return;
                Tick(drive);
            }

            Assert.Fail("Condition not reached in time.");
        }

        public void StartRace()
        {
            Until(() => Clients.All(c => c.Players.Count == 2));
            foreach (RaceClient c in Clients) c.SetReady(true);
            Until(() => Clients.All(c => c.LocalCar != null && c.View!.Phase == RacePhase.Racing));
        }

        public void Dispose() => Server.Dispose();
    }

    [Fact]
    public void Online_ink_and_shrink_reach_the_other_players_game_and_everyone_sees_the_shrink()
    {
        using var o = new Online();
        o.StartRace();
        RaceClient a = o.Clients[0];
        RaceClient b = o.Clients[1];
        a.LocalCar!.State.Item = ItemKind.Ink;
        a.LocalCar.State.Item2 = ItemKind.Shrink;

        int tick = 0;
        o.Until(() => b.LocalCar!.State.InkTime > 0f && b.LocalCar.State.ShrinkTime > 0f, 3f,
            (c, input) => c == a ? input with { UseItem = tick++ is 2 or 6 } : input);

        // A sees B shrunk (for drawing it small and for bumping it about).
        int victim = b.LocalCar!.Id;
        o.Until(() => a.Cars[victim].State.ShrinkTime > 0f, 1f);
        Assert.Equal(0f, a.LocalCar.State.InkTime);
    }

    [Fact]
    public void Online_the_other_players_hear_the_horn()
    {
        using var o = new Online();
        o.StartRace();
        RaceClient a = o.Clients[0];
        RaceClient b = o.Clients[1];
        int tick = 0;
        o.Until(() => b.Cars[a.LocalCar!.Id].State.HornTime > 0f, 2f,
            (c, input) => c == a ? input with { Horn = tick++ < 3 } : input);
    }

    [Fact]
    public void A_full_grid_snapshot_is_small()
    {
        using var o = new Online(bots: true);
        o.StartRace();
        for (int i = 0; i < 120; i++) o.Tick();

        Assert.Equal(8, o.Server.Race!.Cars.Count);
        var sizes = new List<int>();
        for (int i = 0; i < 60; i++)
        {
            o.Tick();
            sizes.Add(o.Server.LastSnapshotBytes);
        }

        // Most snapshots carry only the cars (~23 bytes each); stats and scores ride along now and then.
        Assert.True(sizes.Order().ElementAt(30) < 230, $"Median snapshot {sizes.Order().ElementAt(30)} bytes.");
        Assert.True(sizes.Max() < 500, $"Largest snapshot {sizes.Max()} bytes.");
    }
}
