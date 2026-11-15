using System.Numerics;
using CrashCade.Net;

namespace CrashCade.Sim.Tests;

/// <summary>The fake gift, the kitchen egg, the rotten egg, the number of bots and catch-up off.</summary>
public class FeedbackTests
{
    [Fact]
    public void A_fake_gift_spins_the_car_that_hits_it_credits_the_dropper_and_is_gone()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar dropper = world.AddCar(new CarParams());
        RaceCar victim = world.AddCar(new CarParams());
        (Vector2 p, Vector2 t) = world.Track.SampleAt(100f);
        victim.State.Position = p - t * 6f;
        victim.State.Heading = MathF.Atan2(t.Y, t.X);
        victim.State.Velocity = t * 15f;
        world.AddPatch((dropper.Id << 16) | 1, dropper.Id, p, TrackFeatures.ItemBoxRadius, 30f, DropKind.FakeBox);

        bool hit = false;
        bool credited = false;
        for (int i = 0; i < 60 && !hit; i++)
        {
            victim.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
            hit = (victim.State.Events & CarEvents.FakeBoxHit) != 0;
            credited |= world.ScoreEvents.Any(e => e.ScorerId == dropper.Id && e.Kind == ScoreKind.Spin);
        }

        Assert.True(hit, "Never reached the fake gift.");
        Assert.True(victim.State.SpinTime > 0f);
        Assert.True(credited);
        Assert.Empty(world.Patches);
    }

    [Fact]
    public void A_fake_gift_bursts_on_a_remote_car_too_but_only_its_own_game_spins_it()
    {
        var world = new World(TrackLayouts.Toybox());
        world.AddCar(new CarParams());
        RaceCar remote = world.AddCar(new CarParams());
        remote.Simulated = false;
        (Vector2 p, _) = world.Track.SampleAt(100f);
        remote.State.Position = p;
        world.AddPatch(1, 0, p, TrackFeatures.ItemBoxRadius, 30f, DropKind.FakeBox);

        world.Step();

        Assert.Empty(world.Patches);
        Assert.Equal(0f, remote.State.SpinTime);
    }

    [Fact]
    public void Bots_can_get_and_drop_the_fake_gift()
    {
        int fakes = Enumerable.Range(0, 1000).Count(i => ItemRoll.Pick(1, 4, i / 1000f) == ItemKind.FakeBox);
        int fakesAtTheBack = Enumerable.Range(0, 1000).Count(i => ItemRoll.Pick(4, 4, i / 1000f) == ItemKind.FakeBox);
        Assert.InRange(fakes, 50, 250);
        Assert.True(fakesAtTheBack < fakes / 3, "The fake gift is for defending in front.");
    }

    /// <summary>A race time when the ball (egg) is out and in the middle of the road.</summary>
    private static (float Time, BallState Ball) BallMidRoad(World world)
    {
        for (float t = 0f; t < 300f; t += 0.05f)
        {
            if (world.Hazards.Ball(t) is not { } ball) continue;
            if (MathF.Abs(world.Track.Query(ball.Position).Lateral) < 1.5f) return (t, ball);
        }

        throw new InvalidOperationException("No ball on this track.");
    }

    [Fact]
    public void The_kitchen_egg_cracks_on_the_first_car_and_leaves_slippery_yolk_for_everyone()
    {
        var world = new World(TrackLayouts.Kitchen(), seed: 3);
        RaceCar car = world.AddCar(new CarParams());
        (float time, BallState egg) = BallMidRoad(world);
        world.HazardTime = time;
        car.State.Position = egg.Position + Vector2.Normalize(egg.Velocity) * 3f;

        world.Step();

        Assert.True((car.State.Events & CarEvents.EggCracked) != 0);
        Assert.Null(world.Ball);
        MarblePatch yolk = Assert.Single(world.NewDrops);
        Assert.Equal(DropKind.Yolk, yolk.Kind);
        Assert.Equal(car.Id, yolk.OwnerId);

        // Another player's game hears about the yolk and loses its egg too.
        var other = new World(TrackLayouts.Kitchen(), seed: 3) { HazardTime = time };
        other.AddCar(new CarParams());
        other.AddCar(new CarParams());
        Assert.NotNull(other.Ball);
        other.AddPatch(yolk.Id, yolk.OwnerId, yolk.Position, yolk.Radius, 10f, yolk.Kind);
        Assert.Null(other.Ball);

        // Driving into the yolk slides like butter.
        RaceCar next = other.Cars[1];
        next.State.Position = yolk.Position;
        other.Step();
        Assert.True((next.State.Events & CarEvents.Butter) != 0);
    }

    [Fact]
    public void The_beach_ball_in_the_playroom_does_not_crack()
    {
        var world = new World(TrackLayouts.Toybox(), seed: 3);
        RaceCar car = world.AddCar(new CarParams());
        (float time, BallState ball) = BallMidRoad(world);
        world.HazardTime = time;
        car.State.Position = ball.Position + Vector2.Normalize(ball.Velocity) * 3f;

        world.Step();

        Assert.NotNull(world.Ball);
        Assert.Empty(world.NewDrops);
    }

    private static void DriveToFinish(OfflineSession session)
    {
        for (int t = 0; t < 60 * 200 && session.View.Phase != RacePhase.Finished; t++)
        {
            RaceCar me = session.LocalCar;
            session.Tick(AutoPilot.Drive(me.State, session.Track, me.TrackHint), false);
        }

        Assert.Equal(RacePhase.Finished, session.View.Phase);
    }

    [Fact]
    public void Whoever_comes_last_wears_the_rotten_egg_in_the_next_race()
    {
        var session = new OfflineSession("P", new CarParams(), laps: 1, seed: 5, seriesLength: 3);
        Assert.DoesNotContain(session.Cars, c => c.RottenEgg);
        DriveToFinish(session);
        RaceCar last = Race.ScoreOrder(session.View.Standings())[^1];

        session.RequestRematch();

        Assert.Equal(last.Id, Assert.Single(session.Cars, c => c.RottenEgg).Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    public void Offline_races_take_any_number_of_bots_and_finish(int bots)
    {
        var session = new OfflineSession("P", new CarParams(), laps: 1, seed: 2, bots: bots);
        Assert.Equal(bots + 1, session.Cars.Count);
        Assert.Equal(bots + 1, session.Cars.Select(c => c.Look.Color).Distinct().Count());
        DriveToFinish(session);
        Assert.True(session.LocalCar.Finished);

        // Alone there is nobody to give the rotten egg to.
        session.RequestRematch();
        if (bots == 0) Assert.False(session.LocalCar.RottenEgg);
    }

    [Fact]
    public void Catch_up_off_gives_no_tailwind_or_headwind_while_normal_does()
    {
        foreach (CatchUpLevel level in new[] { CatchUpLevel.Normal, CatchUpLevel.Off })
        {
            var parameters = new CarParams();
            CatchUpPresets.Apply(parameters, level);
            var world = new World(TrackLayouts.Toybox());
            RaceCar leader = world.AddCar(parameters);
            RaceCar slow = world.AddCar(parameters);
            float maxTail = 0f;
            float maxHead = 0f;
            for (int i = 0; i < 20 * World.TickRate; i++)
            {
                leader.Input = AutoPilot.Drive(leader.State, world.Track, leader.TrackHint);
                slow.Input = default;
                world.Step();
                maxTail = MathF.Max(maxTail, slow.State.CatchUp);
                maxHead = MathF.Max(maxHead, leader.State.Headwind);
            }

            if (level == CatchUpLevel.Off)
            {
                Assert.Equal(0f, maxTail);
                Assert.Equal(0f, maxHead);
            }
            else
            {
                Assert.True(maxTail > 0.1f, $"Tailwind {maxTail}");
                Assert.True(maxHead > 0f, $"Headwind {maxHead}");
            }
        }
    }

    [Fact]
    public void Stored_catch_up_levels_read_back_and_unknown_ones_fall_back_to_normal()
    {
        Assert.Equal(CatchUpLevel.Off, CatchUpPresets.From(3));
        Assert.Equal(CatchUpLevel.Low, CatchUpPresets.From(0));
        Assert.Equal(CatchUpLevel.Normal, CatchUpPresets.From(42));
        Assert.Equal(4, CatchUpPresets.MenuOrder.Distinct().Count());
    }

    [Fact]
    public void The_grater_on_the_kitchen_straight_slows_cars_but_less_than_syrup()
    {
        Track track = TrackLayouts.Kitchen();
        Assert.Empty(track.Features.Narrowings);
        SurfacePatch grater = track.Features.Surfaces.First(s => s.Kind == SurfaceKind.Grater);
        var world = new World(track);
        RaceCar car = world.AddCar(new CarParams());
        (Vector2 p, Vector2 t) = track.SampleAt(grater.Distance + 1f);
        car.State.Position = p + new Vector2(-t.Y, t.X) * grater.CenterLateral;
        car.State.Heading = MathF.Atan2(t.Y, t.X);
        car.State.Velocity = t * car.Params.MaxSpeed;
        int ticksOnGrater = 0;
        float speed = 0f;
        for (int i = 0; i < 120 && ticksOnGrater < 25; i++)
        {
            car.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
            if ((car.State.Events & CarEvents.Grater) == 0) continue;
            ticksOnGrater++;
            speed = car.State.Velocity.Length();
        }

        Assert.True(ticksOnGrater >= 25, $"Only {ticksOnGrater} ticks on the grater.");
        Assert.True(speed < car.Params.MaxSpeed * 0.8f, $"Speed {speed}");
        Assert.True(speed > car.Params.MaxSpeed * car.Params.SyrupMaxSpeed, $"Speed {speed}");
    }
}
