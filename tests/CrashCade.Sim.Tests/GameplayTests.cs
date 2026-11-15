using System.Numerics;

namespace CrashCade.Sim.Tests;

/// <summary>Catch-up, slipstream, track features, hazards and items.</summary>
public class GameplayTests
{
    private static readonly CarInput FullThrottle = new(1f, 0f, 0f, false, false);

    /// <summary>Puts a car on the track at a distance and lateral offset, facing the driving direction, at a speed.</summary>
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

    private static CarEvents RunCollecting(World world, RaceCar car, float seconds, Func<CarInput>? drive = null)
    {
        CarEvents seen = CarEvents.None;
        Run(world, seconds, () =>
        {
            car.Input = drive?.Invoke() ?? FullThrottle;
            seen |= car.State.Events;
        });
        return seen | car.State.Events;
    }

    [Fact]
    public void A_car_far_behind_gets_a_catch_up_bonus_and_the_leader_none()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar leader = world.AddCar(new CarParams());
        RaceCar last = world.AddCar(new CarParams());
        Place(world, leader, 200f);
        Place(world, last, 60f);
        world.Step();

        Assert.Equal(0f, leader.State.CatchUp);
        Assert.Equal(last.Params.CatchUpMaxBonus, last.State.CatchUp, 0.001f);
    }

    [Fact]
    public void Catch_up_raises_top_speed()
    {
        var p = new CarParams();
        var s = new CarState();
        for (int i = 0; i < 8 * World.TickRate; i++) CarPhysics.Step(ref s, FullThrottle, p, World.TickDelta, 1.12f);
        Assert.True(s.ForwardSpeed > p.MaxSpeed * 1.08f);
    }

    [Fact]
    public void Following_closely_charges_a_slipstream_boost()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar front = world.AddCar(new CarParams());
        RaceCar behind = world.AddCar(new CarParams());
        Place(world, front, 10f, 0f, 22f);
        Place(world, behind, 2f, 0f, 22f);

        CarEvents seen = CarEvents.None;
        Run(world, 2f, () =>
        {
            front.Input = AutoPilot.Drive(front.State, world.Track, front.TrackHint);
            behind.Input = AutoPilot.Drive(behind.State, world.Track, behind.TrackHint);
            seen |= behind.State.Events;
        });

        Assert.True(seen.HasFlag(CarEvents.SlipstreamBoost));
    }

    [Fact]
    public void A_boost_pad_kicks_a_boost_once_per_pass()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());
        BoostPad pad = world.Track.Features.BoostPads[0];
        Place(world, car, pad.Distance - 10f, pad.CenterLateral, 20f);

        int kicks = 0;
        Run(world, 1.2f, () =>
        {
            car.Input = FullThrottle;
            if (car.State.Events.HasFlag(CarEvents.PadBoost)) kicks++;
        });

        Assert.Equal(1, kicks);
    }

    [Fact]
    public void A_ramp_launches_a_fast_car_which_lands_again()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());
        Ramp ramp = world.Track.Features.Ramps[0];
        Place(world, car, ramp.Distance - 6f, ramp.CenterLateral, 25f);

        float highest = 0f;
        CarEvents seen = CarEvents.None;
        Run(world, 2f, () =>
        {
            car.Input = FullThrottle;
            seen |= car.State.Events;
            highest = MathF.Max(highest, car.State.Height);
        });

        Assert.True(seen.HasFlag(CarEvents.Jumped));
        Assert.True(seen.HasFlag(CarEvents.Landed));
        Assert.InRange(highest, 1f, 4f);
        Assert.Equal(0f, car.State.Height);
    }

    [Fact]
    public void Only_one_car_fits_through_a_narrowing()
    {
        var world = new World(TrackLayouts.Toybox());
        Narrowing n = world.Track.Features.Narrowings[0];
        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, n.Start - 30f, 0f, 20f);
        float startDistance = car.Laps.RaceDistance;

        float widest = 0f;
        Run(world, 4f, () =>
        {
            car.Input = AutoPilot.Drive(car, world);
            float into = TrackFeatures.DistanceInto(world.Track, n.Start, car.State.TrackDistance);
            if (into < n.End - n.Start)
            {
                float offCentre = MathF.Abs(car.State.Lateral - n.GapCenter);
                widest = MathF.Max(widest, offCentre);
            }
        });

        Assert.True(car.Laps.RaceDistance - startDistance > n.End - n.Start + 30f, "The car should get through.");
        float freeHalf = n.GapWidth / 2f - car.Params.Radius;
        Assert.True(widest <= freeHalf + 0.05f, $"Stayed within the gap (off centre {widest:F2} m).");
        Assert.True(2f * freeHalf < 2f * car.Params.Radius, "Two cars can't pass side by side.");
    }

    [Fact]
    public void Driving_straight_at_the_narrowing_blocks_costs_speed()
    {
        var world = new World(TrackLayouts.Toybox());
        Narrowing n = world.Track.Features.Narrowings[0];
        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, n.Start - n.Taper - 8f, world.Track.HalfWidth - 2f, 28f);

        CarEvents seen = RunCollecting(world, car, 1f);

        Assert.True(seen.HasFlag(CarEvents.WallHit));
        Assert.True(car.State.ForwardSpeed < 26f);
    }

    [Fact]
    public void Hazards_follow_the_seed()
    {
        Track track = TrackLayouts.Toybox();
        var a = new Hazards(track, 42);
        var b = new Hazards(track, 42);
        var c = new Hazards(track, 7);

        bool anyBall = false;
        bool differs = false;
        for (float t = 0f; t < 120f; t += 0.25f)
        {
            Assert.Equal(a.Ball(t), b.Ball(t));
            Assert.Equal(a.Train(t), b.Train(t));
            anyBall |= a.Ball(t).HasValue;
            differs |= a.Ball(t) != c.Ball(t) || a.Train(t) != c.Train(t);
        }

        Assert.True(anyBall);
        Assert.True(differs);
    }

    [Fact]
    public void A_passing_train_stops_cars_at_the_crossing()
    {
        var world = new World(TrackLayouts.Toybox(), seed: 3);
        RailCrossing crossing = world.Track.Features.Crossing!.Value;
        float closedAt = Enumerable.Range(0, 2000).Select(i => i * 0.1f).First(t => world.Hazards.Train(t).Phase == TrainPhase.Closed);
        RaceCar car = world.AddCar(new CarParams());
        Place(world, car, crossing.Distance - 25f, 0f, 25f);

        float time = closedAt + 0.2f;
        Run(world, 2f, () =>
        {
            world.HazardTime = time += World.TickDelta;
            car.Input = FullThrottle;
        });

        float gap = TrackFeatures.Delta(world.Track, car.State.TrackDistance, crossing.Distance);
        Assert.True(gap >= crossing.HalfDepth + car.Params.Radius - 0.1f, $"Car got onto the crossing ({gap:F1} m short).");
        Assert.True(world.Hazards.Train(time).Phase == TrainPhase.Closed);
    }

    [Fact]
    public void The_ball_knocks_a_car_it_rolls_into()
    {
        var world = new World(TrackLayouts.Toybox(), seed: 11);
        RaceCar car = world.AddCar(new CarParams());
        float start = Enumerable.Range(0, 4000).Select(i => i * 0.05f).First(t => world.Hazards.Ball(t).HasValue);

        // Park the car where the ball will be a little later.
        BallState later = world.Hazards.Ball(start + 1.2f)!.Value;
        TrackQuery q = world.Track.Query(later.Position);
        Place(world, car, q.Distance, Math.Clamp(q.Lateral, -6f, 6f));

        float time = start;
        CarEvents seen = CarEvents.None;
        Run(world, 2.5f, () =>
        {
            world.HazardTime = time += World.TickDelta;
            car.Input = default;
            seen |= car.State.Events;
        });

        Assert.True(seen.HasFlag(CarEvents.HazardHit));
    }

    [Fact]
    public void Driving_through_a_gift_box_gives_an_item_and_the_box_respawns()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());
        ItemBoxRow row = world.Track.Features.ItemBoxRows[0];
        Place(world, car, row.Distance - 8f, row.Laterals[1], 15f);

        CarEvents seen = RunCollecting(world, car, 1f);

        Assert.True(seen.HasFlag(CarEvents.ItemPickup));
        Assert.NotEqual(ItemKind.None, car.State.Item);
        Assert.False(world.BoxReady(0, 1));
        Run(world, car.Params.ItemBoxRespawn);
        Assert.True(world.BoxReady(0, 1));
    }

    [Fact]
    public void Marbles_spin_the_car_behind_but_not_the_one_that_dropped_them()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar front = world.AddCar(new CarParams());
        RaceCar behind = world.AddCar(new CarParams());
        Place(world, front, 320f, -4f, 15f);
        Place(world, behind, 300f, -4f, 15f);
        front.State.Item = ItemKind.Marbles;

        CarEvents frontSeen = CarEvents.None;
        CarEvents behindSeen = CarEvents.None;
        int tick = 0;
        Run(world, 2.5f, () =>
        {
            front.Input = FullThrottle with { UseItem = tick++ == 1 };
            behind.Input = FullThrottle;
            frontSeen |= front.State.Events;
            behindSeen |= behind.State.Events;
        });

        Assert.True(frontSeen.HasFlag(CarEvents.ItemUsed));
        Assert.Equal(ItemKind.None, front.State.Item);
        Assert.False(frontSeen.HasFlag(CarEvents.Spun));
        Assert.True(behindSeen.HasFlag(CarEvents.MarbleHit));
        Assert.True(behindSeen.HasFlag(CarEvents.Spun));
    }

    [Fact]
    public void A_spring_jumps_over_another_car()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar jumper = world.AddCar(new CarParams());
        RaceCar parked = world.AddCar(new CarParams());
        Place(world, jumper, 300f, 0f, 25f);
        Place(world, parked, 309f, 0f, 0f);
        jumper.State.Item = ItemKind.Spring;

        CarEvents seen = CarEvents.None;
        int tick = 0;
        Run(world, 1.2f, () =>
        {
            jumper.Input = FullThrottle with { UseItem = tick++ == 1 };
            parked.Input = default;
            seen |= jumper.State.Events | parked.State.Events;
        });

        Assert.False(seen.HasFlag(CarEvents.CarHit), "Should fly over, not into, the parked car.");
        Assert.True(jumper.Laps.RaceDistance > parked.Laps.RaceDistance + 5f);
    }

    [Fact]
    public void A_leader_far_ahead_meets_headwind()
    {
        float LeaderDistanceAfter(float lastCarAt)
        {
            var world = new World(TrackLayouts.Toybox());
            RaceCar leader = world.AddCar(new CarParams());
            RaceCar last = world.AddCar(new CarParams());
            Place(world, last, lastCarAt);
            Place(world, leader, 400f, 0f, 28f);
            float start = leader.Laps.RaceDistance;
            Run(world, 2f, () =>
            {
                leader.Input = AutoPilot.Drive(leader.State, world.Track, leader.TrackHint);
                last.Input = default;
            });
            return leader.Laps.RaceDistance - start;
        }

        // Both past half a lap, so race distance compares directly (placing resets the lap count).
        float close = LeaderDistanceAfter(390f);
        float farAhead = LeaderDistanceAfter(342f);
        Assert.True(farAhead < close * 0.97f, $"Far ahead {farAhead:F1} m vs close {close:F1} m in 2 s.");
    }

    [Fact]
    public void A_car_far_behind_always_gets_a_turbo_from_a_gift_box()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar leader = world.AddCar(new CarParams());
        RaceCar last = world.AddCar(new CarParams());
        ItemBoxRow row = world.Track.Features.ItemBoxRows[0];
        for (int attempt = 0; attempt < 6; attempt++)
        {
            Place(world, leader, row.Distance + 130f);
            Place(world, last, row.Distance - 6f, row.Laterals[attempt % 4], 12f);
            Run(world, last.Params.ItemBoxRespawn + 0.5f, () =>
            {
                leader.Input = default;
                last.Input = new CarInput(1f, 0f, 0f, false, false);
            });
            Assert.Equal(ItemKind.Turbo, last.State.Item);
        }
    }

    [Fact]
    public void Easy_bots_are_slower_get_no_catch_up_and_keep_their_marbles_from_those_behind()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar leader = world.AddCar(new CarParams());
        RaceCar easy = world.AddCar(new CarParams());
        RaceCar chaser = world.AddCar(new CarParams());
        easy.IsBot = true;
        easy.Skill = BotSkill.For(BotDifficulty.Easy);
        Place(world, leader, 400f);
        Place(world, easy, 300f, 0f, 0f);
        Place(world, chaser, 260f, 0f, 0f);
        easy.State.Item = ItemKind.Marbles;

        float fastest = 0f;
        Run(world, 3f, () =>
        {
            leader.Input = default;
            chaser.Input = AutoPilot.Drive(chaser, world);
            easy.Input = AutoPilot.Drive(easy, world);
            fastest = MathF.Max(fastest, easy.State.ForwardSpeed);
        });

        Assert.Equal(0f, easy.State.CatchUp);
        Assert.True(fastest < easy.Params.MaxSpeed * 0.85f, $"Easy bot reached {fastest:F1} m/s.");
        Assert.Equal(ItemKind.Marbles, easy.State.Item);
    }

    [Fact]
    public void Leaders_rarely_get_a_turbo_and_the_last_car_often_does()
    {
        int TurboCount(int place) => Enumerable.Range(0, 1000).Count(i => ItemRoll.Pick(place, 4, i / 1000f) == ItemKind.Turbo);
        Assert.True(TurboCount(1) < 50);
        Assert.True(TurboCount(4) > 400);
    }

    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Normal)]
    public void Easier_bots_drive_around_a_slow_car_instead_of_into_it(BotDifficulty difficulty)
    {
        int Touches(float avoid)
        {
            var world = new World(TrackLayouts.Toybox());
            RaceCar slow = world.AddCar(new CarParams());
            RaceCar bot = world.AddCar(new CarParams());
            bot.IsBot = true;
            bot.Skill = BotSkill.For(difficulty) with { AvoidCars = avoid };
            Place(world, slow, 330f, 0f, 6f);
            Place(world, bot, 300f, 0f, 14f);
            int touches = 0;
            Run(world, 6f, () =>
            {
                slow.Input = AutoPilot.Drive(slow.State, world.Track, slow.TrackHint) with { Throttle = 0.3f };
                bot.Input = AutoPilot.Drive(bot, world);
                if (Vector2.Distance(slow.State.Position, bot.State.Position) < slow.Params.Radius + bot.Params.Radius + 0.05f) touches++;
            });
            return touches;
        }

        int without = Touches(0f);
        int with = Touches(BotSkill.For(difficulty).AvoidCars);
        Assert.True(without > 0, "The setup should make a bot without avoidance hit the slow car.");
        Assert.True(with < without, $"Touch ticks: {with} with avoidance, {without} without.");
    }
}
