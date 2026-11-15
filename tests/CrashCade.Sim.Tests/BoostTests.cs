using System.Numerics;

namespace CrashCade.Sim.Tests;

public class BoostTests
{
    private static (World World, RaceCar Car) OnStraight()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());
        (Vector2 p, Vector2 t) = world.Track.SampleAt(20f);
        car.ResetTo(world.Track, p, MathF.Atan2(t.Y, t.X));
        car.State.Velocity = t * 15f;
        return (world, car);
    }

    private static void Press(World world, RaceCar car)
    {
        car.Input = new CarInput(1f, 0f, 0f, false, false, Boost: true);
        world.Step();
        car.Input = new CarInput(1f, 0f, 0f, false, false);
        world.Step();
    }

    [Fact]
    public void The_store_holds_three_boosts_and_says_when_one_is_wasted()
    {
        var s = new CarState();
        s.EarnBoost(2, 2);
        Assert.Equal(2, s.BoostCharges);
        s.Events = CarEvents.None;
        s.EarnBoost(2, 2);
        Assert.Equal(CarState.MaxBoostCharges, s.BoostCharges);
        Assert.True(s.Events.HasFlag(CarEvents.BoostEarned));

        s.Events = CarEvents.None;
        s.EarnBoost(1, 1);
        Assert.Equal(CarState.MaxBoostCharges, s.BoostCharges);
        Assert.True(s.Events.HasFlag(CarEvents.BoostWasted));
        Assert.False(s.Events.HasFlag(CarEvents.BoostEarned));
    }

    [Fact]
    public void Each_press_fires_one_boost_and_fired_boosts_stack()
    {
        (World world, RaceCar car) = OnStraight();
        car.State.BoostCharges = 3;
        float charge = car.Params.BoostChargeTime;

        Press(world, car);
        Assert.Equal(2, car.State.BoostCharges);
        Assert.True(car.State.BoostTime > charge * 0.9f);

        // Holding the button fires nothing more.
        car.Input = new CarInput(1f, 0f, 0f, false, false, Boost: true);
        world.Step();
        world.Step();
        world.Step();
        Assert.Equal(1, car.State.BoostCharges);

        car.Input = default;
        world.Step();
        Press(world, car);
        Assert.Equal(0, car.State.BoostCharges);
        Assert.True(car.State.BoostTime > charge * 2.5f, $"Three stacked boosts should last ~{charge * 3f:F1} s, got {car.State.BoostTime:F2} s.");
        Assert.True(car.State.BoostTime <= charge * CarState.MaxBoostCharges);
    }

    [Fact]
    public void No_boost_is_fired_from_an_empty_store_or_during_a_spin()
    {
        (World world, RaceCar car) = OnStraight();
        Press(world, car);
        Assert.Equal(0f, car.State.BoostTime);

        car.State.BoostCharges = 1;
        car.State.SpinTime = 1f;
        Press(world, car);
        Assert.Equal(1, car.State.BoostCharges);
    }

    [Fact]
    public void A_slipstream_puts_a_boost_in_store()
    {
        var world = new World(TrackLayouts.Toybox());
        var p0 = new CarParams { CatchUpMaxBonus = 0f, CatchUpMinBonus = 0f, LeaderHeadwindMax = 0f };
        RaceCar front = world.AddCar(p0);
        RaceCar back = world.AddCar(p0);
        foreach ((RaceCar car, float d) in new[] { (front, 30f), (back, 22f) })
        {
            (Vector2 p, Vector2 t) = world.Track.SampleAt(d);
            car.ResetTo(world.Track, p, MathF.Atan2(t.Y, t.X));
            car.State.Velocity = t * 20f;
        }

        for (int i = 0; i < (back.Params.SlipstreamTime + 0.3f) * World.TickRate && back.State.BoostCharges == 0; i++)
        {
            front.Input = new CarInput(1f, 0f, 0f, false, false);
            back.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
        }

        Assert.True(back.State.BoostCharges == 1, $"charges {back.State.BoostCharges}, slip {back.State.SlipCharge:F2}, gap {Vector2.Distance(front.State.Position, back.State.Position):F1}, speed {back.State.ForwardSpeed:F1}");
        Assert.Equal(0f, back.State.BoostTime);
    }
}
