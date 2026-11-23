using System.Numerics;
using CrashCade.Net;

namespace CrashCade.Sim.Tests;

public class KitchenTests
{
    private static void Place(World world, RaceCar car, float distance, float lateral = 0f, float speed = 0f)
    {
        (Vector2 p, Vector2 t) = world.Track.SampleAt(distance);
        car.ResetTo(world.Track, p + new Vector2(-t.Y, t.X) * lateral, MathF.Atan2(t.Y, t.X));
        car.State.Velocity = t * speed;
    }

    private static void Run(World world, float seconds, Action? beforeStep = null)
    {
        for (int i = 0; i < seconds * World.TickRate; i++)
        {
            beforeStep?.Invoke();
            world.Step();
        }
    }

    [Theory]
    [InlineData(TrackId.Toybox)]
    [InlineData(TrackId.Kitchen)]
    public void Every_track_keeps_its_curves_wide_and_its_parts_apart(TrackId id)
    {
        Track track = TrackLayouts.Create(id);
        Assert.Equal(TrackCode.Classic(id), track.Code);
        Vector2[] pts = track.Points.ToArray();
        int n = pts.Length;
        var along = new float[n];
        for (int i = 1; i < n; i++) along[i] = along[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);

        for (int i = 0; i < n; i++)
        {
            Vector2 a = pts[(i - 3 + n) % n], b = pts[i], c = pts[(i + 3) % n];
            float cross = MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X));
            if (cross < 1e-4f) continue;
            float radius = Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(c, a) / (2f * cross);
            Assert.True(radius > 13f, $"Curve radius {radius:F1} m at {along[i]:F0} m: the road mesh folds below ~9 m.");
        }

        for (int i = 0; i < n; i += 3)
        {
            for (int j = i + 1; j < n; j += 3)
            {
                float gap = MathF.Min(along[j] - along[i], track.Length - (along[j] - along[i]));
                if (gap < 60f) continue;
                Assert.True(Vector2.Distance(pts[i], pts[j]) > 35f, $"Track parts at {along[i]:F0} m and {along[j]:F0} m are too close.");
            }
        }
    }

    [Fact]
    public void Driving_off_the_bridge_drops_the_car_in_and_puts_it_back_on_the_deck()
    {
        var world = new World(TrackLayouts.Kitchen());
        Bridge bridge = world.Track.Features.Bridges[0];
        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, bridge.Start + 10f, bridge.MaxLateral + 1.5f, 10f);

        bool fell = false;
        bool sank = false;
        bool respawned = false;
        Run(world, car.Params.FallDuration + 0.5f, () =>
        {
            car.Input = default;
            fell |= (car.State.Events & CarEvents.FellIn) != 0;
            sank |= car.State.Height < -1f;
            respawned |= (car.State.Events & CarEvents.Respawned) != 0;
        });

        Assert.True(fell && sank && respawned, $"fell {fell}, sank {sank}, respawned {respawned}");
        Assert.False(car.State.Falling);
        Assert.InRange(car.State.Lateral, bridge.MinLateral, bridge.MaxLateral);
        Assert.InRange(TrackFeatures.DistanceInto(world.Track, bridge.Start, car.State.TrackDistance), 0f, bridge.End - bridge.Start);
    }

    [Fact]
    public void A_car_on_the_deck_crosses_without_falling()
    {
        var world = new World(TrackLayouts.Kitchen());
        Bridge bridge = world.Track.Features.Bridges[0];
        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, bridge.Start - 20f, 0f, 20f);
        bool fell = false;
        Run(world, 4f, () =>
        {
            car.Input = AutoPilot.Drive(car.State, world.Track, car.TrackHint);
            fell |= car.State.Falling;
        });

        Assert.False(fell);
        Assert.True(TrackFeatures.Delta(world.Track, bridge.End, car.State.TrackDistance) > 0f, "The car should be past the bridge.");
    }

    [Fact]
    public void Falling_cars_cannot_be_hit()
    {
        var world = new World(TrackLayouts.Kitchen());
        Bridge bridge = world.Track.Features.Bridges[0];
        RaceCar sinking = world.AddCar(new CarParams());
        RaceCar other = world.AddCar(new CarParams());
        Place(world, sinking, bridge.Start + 20f, bridge.MaxLateral + 2f);
        Place(world, other, bridge.Start + 20.5f, bridge.MaxLateral + 2f);
        sinking.State.FallTime = 0.5f;

        world.Step();
        Assert.Empty(world.Hits);
        Assert.True(sinking.State.Falling);
    }

    [Fact]
    public void Butter_makes_the_car_slide_and_syrup_slows_it_down()
    {
        Track track = TrackLayouts.Kitchen();
        SurfacePatch butter = track.Features.Surfaces.First(s => s.Kind == SurfaceKind.Butter);
        SurfacePatch syrup = track.Features.Surfaces.First(s => s.Kind == SurfaceKind.Syrup);

        var world = new World(track);
        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, butter.Distance + 1f, butter.CenterLateral, 15f);
        car.Input = new CarInput(1f, 0f, 0f, false, false);
        world.Step();
        Assert.True(car.State.SkidTime > 0f);
        Assert.True((car.State.Events & CarEvents.Butter) != 0);

        Place(world, car, syrup.Distance + 1f, syrup.CenterLateral, 25f);
        Run(world, 0.3f, () => car.Input = new CarInput(1f, 0f, 0f, false, false));
        Assert.True((car.State.Events & CarEvents.Syrup) != 0, "Still in the syrup.");
        Assert.True(car.State.Velocity.Length() < 17f, $"Speed in syrup: {car.State.Velocity.Length():F1} m/s.");
    }

    [Fact]
    public void Soap_in_the_bathroom_makes_the_car_slide()
    {
        Track track = TrackGenerator.Generate(TrackTheme.Bathroom, 4242);
        SurfacePatch soap = track.Features.Surfaces.First(s => s.Kind == SurfaceKind.Soap);

        var world = new World(track);
        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, soap.Distance + 1f, soap.CenterLateral, 15f);
        car.Input = new CarInput(1f, 0f, 0f, false, false);
        world.Step();
        Assert.True(car.State.SkidTime > 0.35f);
        Assert.True((car.State.Events & CarEvents.Butter) != 0);
        Assert.False(world.EggBreaks);
    }

    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Normal)]
    [InlineData(BotDifficulty.Hard)]
    public void Bots_get_round_the_kitchen_and_rarely_fall_in(BotDifficulty difficulty)
    {
        var race = new Race(TrackLayouts.Kitchen(), new RaceSettings { Laps = 2, CountdownSeconds = 0.1f, FinishGraceSeconds = 120f }, seed: 4);
        for (int i = 0; i < 4; i++) race.AddCar($"Bot{i}", new CarParams(), isBot: true, BotRoster.Profiles[i % BotRoster.Count], BotSkill.For(difficulty));

        int falls = 0;
        for (int i = 0; i < 240 * World.TickRate && race.Phase != RacePhase.Finished; i++)
        {
            foreach (RaceCar car in race.Cars)
            {
                if (!car.Finished) car.Input = AutoPilot.Drive(car, race.World);
            }

            race.Step();
            falls += race.Cars.Count(c => (c.State.Events & CarEvents.FellIn) != 0);
        }

        Assert.All(race.Cars, c => Assert.True(c.Finished, $"{c.Name} did not finish."));
        Assert.True(falls <= 2, $"Bots fell in {falls} times in 8 bridge crossings.");
    }
}
