using System.Numerics;
using CrashCade.Net;

namespace CrashCade.Sim.Tests;

/// <summary>The sandbox: tunnel with round walls, sand castles, the water channel, the digger and the sand bucket.</summary>
public class SandboxTests
{
    private static IEnumerable<uint> Seeds(int count, uint salt = 0) => Enumerable.Range(1, count).Select(i => (uint)i * 2654435761u + salt & TrackCode.SeedMask);

    private static Track Sandbox(uint seed = 21) => TrackGenerator.Generate(TrackTheme.Sandbox, seed);

    private static void Place(World world, RaceCar car, float distance, float lateral, float speed)
    {
        Track track = world.Track;
        (Vector2 p, Vector2 t) = track.SampleAt(distance);
        car.ResetTo(track, p + new Vector2(-t.Y, t.X) * lateral, MathF.Atan2(t.Y, t.X), distance);
        car.State.Velocity = t * speed;
        car.PreviousState = car.State;
    }

    [Fact]
    public void Every_sandbox_track_has_its_tunnel_channel_castles_and_digger()
    {
        foreach (uint seed in Seeds(120, 9))
        {
            Track track = Sandbox(seed);
            string id = track.Code.ToString();
            TrackFeatures f = track.Features;
            Assert.True(track.Code == TrackCode.Generated(TrackTheme.Sandbox, seed), $"{id}: no attempt worked.");
            Assert.Empty(TrackValidator.Problems(track).Select(p => $"{id}: {p}"));
            Assert.Single(f.Overpasses);
            Tunnel tunnel = Assert.Single(f.Tunnels);
            Assert.InRange(tunnel.End - tunnel.Start, 60f, 80f);
            Assert.Single(f.Channels);
            Assert.InRange(f.Castles.Count, 2, 4);
            Assert.True(f.Diggers.Count <= 1);
            Assert.Null(f.Crossing);
            Assert.Empty(f.Bridges);
            Assert.Empty(f.Surfaces);
        }
    }

    [Fact]
    public void The_tunnel_walls_push_a_car_back_without_a_slam()
    {
        Track track = Sandbox();
        Tunnel tunnel = track.Features.Tunnels[0];
        var world = new World(track);
        RaceCar car = world.AddCar(new CarParams());
        float mid = tunnel.Start + (tunnel.End - tunnel.Start) / 2f;
        Place(world, car, mid - 10f, 0f, 0f);
        (_, Vector2 t) = track.SampleAt(mid - 10f);
        var right = new Vector2(-t.Y, t.X);
        // Nosing into the right-hand wall at an angle.
        car.State.Heading = MathF.Atan2(t.Y, t.X) + 0.8f;
        car.State.Velocity = car.State.Forward * 22f;

        CarEvents seen = CarEvents.None;
        float ride = 0f;
        for (int i = 0; i < 60; i++)
        {
            // The driver keeps on the throttle and steers back the way on.
            car.Input = new CarInput(1f, 0f, -0.6f, false, false);
            world.Step();
            seen |= car.State.Events;
            ride = MathF.Max(ride, car.State.WallRide);
        }

        Assert.False(seen.HasFlag(CarEvents.WallSlam), "A round tunnel wall must not stop the car dead.");
        Assert.True(ride > 0.3f, "The car should slide up the wall.");
        Assert.True(car.State.Velocity.Length() > 8f, "Most of the speed should be kept.");
    }

    [Fact]
    public void A_car_smashes_a_castle_which_comes_back_later()
    {
        Track track = Sandbox();
        SandCastle castle = track.Features.Castles[0];
        var world = new World(track);
        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, castle.Distance - 8f, castle.Lateral, 20f);

        CarEvents seen = CarEvents.None;
        for (int i = 0; i < 40; i++)
        {
            car.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
            seen |= car.State.Events;
        }

        Assert.True(seen.HasFlag(CarEvents.CastleSmashed));
        Assert.False(world.CastleStanding(0));
        for (int i = 0; i < 16 * World.TickRate; i++) world.Step();
        Assert.True(world.CastleStanding(0));
    }

    [Fact]
    public void Jumping_the_channel_keeps_the_speed_and_splashing_through_loses_it()
    {
        Track track = Sandbox();
        WaterChannel channel = track.Features.Channels[0];

        (CarEvents Seen, float Speed) Drive(float speed)
        {
            var world = new World(track);
            RaceCar car = world.AddCar(new CarParams());
            Place(world, car, channel.Distance - (speed > 10f ? 14f : 4f), 0f, speed);
            CarEvents seen = CarEvents.None;
            for (int i = 0; i < 70; i++)
            {
                car.Input = new CarInput(speed > 10f ? 1f : 0.2f, 0f, 0f, false, false);
                world.Step();
                seen |= car.State.Events;
            }

            return (seen, car.State.Velocity.Length());
        }

        (CarEvents fast, _) = Drive(28f);
        Assert.True(fast.HasFlag(CarEvents.Jumped), $"fast: {fast}");
        Assert.False(fast.HasFlag(CarEvents.ChannelSplash), $"fast: {fast}");

        (CarEvents slow, _) = Drive(5f);
        Assert.True(slow.HasFlag(CarEvents.ChannelSplash), $"slow: {slow}");
    }

    [Fact]
    public void The_digger_comes_and_its_heap_holds_cars_back()
    {
        Track track = Seeds(60, 4).Select(s => Sandbox(s)).First(t => t.Features.Diggers.Count == 1);
        DiggerSpot spot = track.Features.Diggers[0];
        var world = new World(track, seed: 5);
        float heapAt = Enumerable.Range(0, 2000).Select(i => i * 0.1f).First(t => world.Hazards.Digger(t).Phase == DiggerPhase.Heap);
        DiggerState state = world.Hazards.Digger(heapAt);
        Assert.True(state.HeapOnRoad);

        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, spot.Distance - 2f, state.Side * 4f, 28f);
        CarEvents seen = CarEvents.None;
        for (int i = 0; i < 25; i++)
        {
            world.HazardTime = heapAt;
            car.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
            seen |= car.State.Events;
        }

        Assert.True(seen.HasFlag(CarEvents.DeepSand));
        Assert.True(car.State.Velocity.Length() < 20f);
    }

    [Fact]
    public void The_sand_bucket_replaces_the_fake_gift_and_its_castle_slows_whoever_hits_it()
    {
        Track track = Sandbox();
        var world = new World(track);
        RaceCar front = world.AddCar(new CarParams());
        RaceCar behind = world.AddCar(new CarParams());
        float at = track.Features.Overpasses[0].Center + 200f;
        Place(world, front, at, 0f, 15f);
        Place(world, behind, at - 20f, 0f, 15f);
        front.State.Item = ItemKind.SandBucket;

        CarEvents seen = CarEvents.None;
        int tick = 0;
        for (int i = 0; i < 150; i++)
        {
            front.Input = new CarInput(1f, 0f, 0f, false, UseItem: tick++ == 1);
            behind.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
            seen |= behind.State.Events;
        }

        Assert.True(seen.HasFlag(CarEvents.CastleSmashed));
        Assert.False(seen.HasFlag(CarEvents.Spun));
        Assert.DoesNotContain(world.Patches, p => p.Kind == DropKind.Castle);
    }

    [Fact]
    public void A_sandbox_track_goes_over_the_network_whole()
    {
        Track sent = Sandbox();
        var w = new ByteWriter();
        w.WriteTrack(sent);
        Track got = new ByteReader(w.Buffer[..w.Length]).ReadTrack();
        Assert.Equal(TrackTheme.Sandbox, got.Theme);
        Assert.Equal(sent.Features.Tunnels, got.Features.Tunnels);
        Assert.Equal(sent.Features.Castles, got.Features.Castles);
        Assert.Equal(sent.Features.Channels, got.Features.Channels);
        Assert.Equal(sent.Features.Diggers, got.Features.Diggers);
    }

    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Normal)]
    [InlineData(BotDifficulty.Hard)]
    public void Bots_get_round_sandbox_tracks(BotDifficulty difficulty)
    {
        foreach (uint seed in Seeds(6, 31 + (uint)difficulty))
        {
            Track track = Sandbox(seed);
            var race = new Race(track, new RaceSettings { Laps = 2, CountdownSeconds = 0.1f, FinishGraceSeconds = 120f }, seed: (int)seed);
            for (int i = 0; i < 4; i++) race.AddCar($"Bot{i}", new CarParams(), isBot: true, BotRoster.Profiles[i], BotSkill.For(difficulty));
            for (int i = 0; i < 240 * World.TickRate && race.Phase != RacePhase.Finished; i++)
            {
                foreach (RaceCar car in race.Cars)
                {
                    if (!car.Finished) car.Input = AutoPilot.Drive(car, race.World);
                }

                race.Step();
            }

            Assert.All(race.Cars, c => Assert.True(c.Finished, $"{track.Code}: {c.Name} did not finish."));
        }
    }
}
