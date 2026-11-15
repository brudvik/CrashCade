using System.Numerics;
using CrashCade.Net;

namespace CrashCade.Sim.Tests;

public class NewGiftTests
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
    public void A_bubble_takes_the_marbles_and_bursts()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar front = world.AddCar(new CarParams());
        RaceCar behind = world.AddCar(new CarParams());
        Place(world, front, 320f, -4f, 15f);
        Place(world, behind, 300f, -4f, 15f);
        front.State.Item = ItemKind.Marbles;
        behind.State.BubbleTime = 10f;

        int tick = 0;
        CarEvents seen = Run(world, behind, 2.5f, () =>
        {
            front.Input = FullThrottle with { UseItem = tick++ == 1 };
            behind.Input = FullThrottle;
        });

        Assert.True(seen.HasFlag(CarEvents.MarbleHit));
        Assert.True(seen.HasFlag(CarEvents.BubblePopped));
        Assert.False(seen.HasFlag(CarEvents.Spun));
        Assert.Equal(0f, behind.State.BubbleTime);
    }

    [Fact]
    public void A_bubble_takes_a_spin_from_a_side_hit_but_the_car_is_still_pushed()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar victim = world.AddCar(new CarParams());
        RaceCar attacker = world.AddCar(new CarParams());
        (Vector2 p, Vector2 t) = world.Track.SampleAt(20f);
        var left = new Vector2(t.Y, -t.X);
        victim.ResetTo(world.Track, p, MathF.Atan2(t.Y, t.X));
        victim.State.Velocity = t * 15f;
        victim.State.BubbleTime = 10f;
        attacker.ResetTo(world.Track, p + left * 2.4f, MathF.Atan2(-left.Y, -left.X));
        attacker.State.Velocity = -left * 20f;

        Vector2 before = victim.State.Velocity;
        CarEvents seen = Run(world, victim, 0.1f);

        Assert.True(seen.HasFlag(CarEvents.BubblePopped));
        Assert.False(seen.HasFlag(CarEvents.Spun));
        Assert.Equal(0f, victim.State.SpinTime);
        Assert.True(Vector2.Distance(before, victim.State.Velocity) > 2f, "The knock should still push the car.");
    }

    [Fact]
    public void A_knock_from_another_players_game_bursts_the_bubble_instead_of_spinning()
    {
        var s = new CarState { BubbleTime = 5f };
        new HitEffect(1, 0, HitKind.Spin, new Vector2(3f, 0f), 0.2f, 0.8f, 9f, 1f).ApplyTo(ref s);
        Assert.Equal(0f, s.SpinTime);
        Assert.Equal(0f, s.BubbleTime);
        Assert.True(s.Events.HasFlag(CarEvents.BubblePopped));
        Assert.Equal(3f, s.Velocity.X);
    }

    [Fact]
    public void Butter_makes_the_car_behind_slide_without_spinning()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar front = world.AddCar(new CarParams());
        RaceCar behind = world.AddCar(new CarParams());
        Place(world, front, 320f, -4f, 15f);
        Place(world, behind, 300f, -4f, 15f);
        front.State.Item = ItemKind.Butter;

        int tick = 0;
        float longestSkid = 0f;
        CarEvents seen = Run(world, behind, 2.5f, () =>
        {
            front.Input = FullThrottle with { UseItem = tick++ == 1 };
            behind.Input = FullThrottle;
            longestSkid = MathF.Max(longestSkid, behind.State.SkidTime);
        });

        Assert.Equal(DropKind.Butter, world.Patches.Single().Kind);
        Assert.True(seen.HasFlag(CarEvents.Butter));
        Assert.False(seen.HasFlag(CarEvents.Spun));
        Assert.True(longestSkid > 0.8f, $"skid {longestSkid:F2}");
    }

    [Fact]
    public void A_rubber_ball_rolls_round_the_bend_and_spins_the_car_ahead_for_points()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar thrower = world.AddCar(new CarParams());
        RaceCar target = world.AddCar(new CarParams());
        Place(world, thrower, 100f, 0f, 15f);
        Place(world, target, 150f, 0.5f, 0f);
        thrower.State.Item = ItemKind.Bouncer;

        int tick = 0;
        bool scored = false;
        CarEvents seen = Run(world, target, 3f, () =>
        {
            thrower.Input = FullThrottle with { UseItem = tick++ == 1 } with { Throttle = 0f };
            target.Input = default;
            scored |= world.ScoreEvents.Any(e => e.ScorerId == thrower.Id && e.Kind == ScoreKind.Spin);
        });

        Assert.True(seen.HasFlag(CarEvents.BouncerHit), $"thrower {thrower.State.TrackDistance:F1}/{thrower.State.Lateral:F1} item {thrower.State.Item} target {target.State.TrackDistance:F1}/{target.State.Lateral:F1} balls {world.Balls.Count}");
        Assert.True(seen.HasFlag(CarEvents.Spun));
        Assert.True(scored);
        Assert.Empty(world.Balls);
    }

    [Fact]
    public void A_rubber_ball_misses_a_car_in_another_lane_and_runs_out()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar thrower = world.AddCar(new CarParams());
        RaceCar other = world.AddCar(new CarParams());
        Place(world, thrower, 20f, -5f, 10f);
        Place(world, other, 60f, 5f, 0f);
        thrower.State.Item = ItemKind.Bouncer;

        int tick = 0;
        CarEvents seen = Run(world, other, thrower.Params.BouncerLifetime + 0.5f, () =>
        {
            thrower.Input = new CarInput(0f, 1f, 0f, false, tick++ == 1);
            other.Input = default;
        });

        Assert.False(seen.HasFlag(CarEvents.BouncerHit));
        Assert.Empty(world.Balls);
    }

    [Fact]
    public void Leaders_get_defence_and_the_back_of_the_field_gets_balls_and_turbos()
    {
        int Count(int place, ItemKind kind) => Enumerable.Range(0, 1000).Count(i => ItemRoll.Pick(place, 4, i / 1000f) == kind);
        Assert.True(Count(1, ItemKind.Bouncer) < Count(4, ItemKind.Bouncer));
        Assert.True(Count(1, ItemKind.Butter) > Count(4, ItemKind.Butter));
        Assert.True(Count(1, ItemKind.Bubble) > 100);
        foreach (ItemKind kind in new[] { ItemKind.Marbles, ItemKind.Butter, ItemKind.Spring, ItemKind.Bubble, ItemKind.Bouncer, ItemKind.Turbo })
        {
            Assert.True(Count(2, kind) > 0, $"{kind} never rolled.");
        }
    }

    [Fact]
    public void Online_a_thrown_ball_and_dropped_butter_reach_everyone_and_looks_travel_with_the_cars()
    {
        var transport = new LoopbackServerTransport();
        using var server = new RaceServer(transport, new ServerOptions { FillWithBots = true });
        using var a = new RaceClient(transport.CreateClient(), "A", new CarLook(5, HatKind.Crown));
        using var b = new RaceClient(transport.CreateClient(), "B", new CarLook(5, HatKind.VikingHelmet));
        RaceClient[] clients = [a, b];

        void Tick(Func<RaceClient, CarInput>? drive = null)
        {
            server.Tick();
            foreach (RaceClient c in clients)
            {
                CarInput input = c.LocalCar is { } car && c.World is { } w ? drive?.Invoke(c) ?? AutoPilot.Drive(car, w) : default;
                c.Tick(input, resetCar: false);
            }
        }

        void TickUntil(Func<bool> condition, float seconds, Func<RaceClient, CarInput>? drive = null)
        {
            for (int i = 0; i < seconds * World.TickRate && !condition(); i++) Tick(drive);
            Assert.True(condition(), "Condition not reached in time.");
        }

        TickUntil(() => clients.All(c => c.Players.Count == 2), 5f);
        // A asked first and got teal; B wanted it too and got another colour, but keeps the hat.
        Assert.Equal(new CarLook(5, HatKind.Crown), a.Players.Single(p => p.Name == "A").Look);
        LobbyPlayer bInLobby = a.Players.Single(p => p.Name == "B");
        Assert.NotEqual(5, bInLobby.Look.Color);
        Assert.Equal(HatKind.VikingHelmet, bInLobby.Look.Hat);

        foreach (RaceClient c in clients) c.SetReady(true);
        TickUntil(() => clients.All(c => c.LocalCar != null && c.View!.Phase == RacePhase.Racing), 10f);
        RaceCar aOnB = b.Cars.Single(c => c.Name == "A");
        Assert.Equal(HatKind.Crown, aOnB.Look.Hat);
        Assert.All(b.Cars.Where(c => c.IsBot), bot => Assert.NotEqual(HatKind.None, bot.Look.Hat));
        Assert.Equal(b.Cars.Count, b.Cars.Select(c => c.Look.Color).Distinct().Count());

        a.LocalCar!.State.Item = ItemKind.Bouncer;
        a.LocalCar.State.Item2 = ItemKind.Butter;
        int ticks = 0;
        int? ballOwner = null;
        TickUntil(() =>
        {
            if (b.World!.Balls.Count > 0) ballOwner = b.World.Balls[0].OwnerId;
            return ballOwner != null && b.World.Patches.Any(p => p.Kind == DropKind.Butter) && server.Race!.World.Patches.Count > 0;
        }, 3f, c =>
        {
            CarInput input = AutoPilot.Drive(c.LocalCar!, c.World!);
            if (c != a) return input;
            ticks++;
            return input with { UseItem = ticks == 4 || ticks == 12 };
        });

        Assert.Equal(a.LocalCar.Id, ballOwner);
    }
}
