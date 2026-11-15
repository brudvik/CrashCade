using System.Numerics;

namespace CrashCade.Sim.Tests;

public class GiftStoreTests
{
    [Fact]
    public void Gifts_queue_up_to_three_and_the_oldest_is_used_first()
    {
        var s = new CarState();
        Assert.True(s.AddItem(ItemKind.Marbles));
        Assert.True(s.AddItem(ItemKind.Turbo));
        Assert.True(s.AddItem(ItemKind.Spring));
        Assert.False(s.AddItem(ItemKind.Turbo));
        Assert.Equal(3, s.ItemCount);
        Assert.Equal(ItemKind.Marbles, s.Item);

        s.ShiftItems();
        Assert.Equal(ItemKind.Turbo, s.Item);
        Assert.Equal(ItemKind.Spring, s.ItemAt(1));
        Assert.Equal(ItemKind.None, s.ItemAt(2));
    }

    [Fact]
    public void Using_a_gift_moves_the_next_one_up()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());
        (Vector2 p, Vector2 t) = world.Track.SampleAt(20f);
        car.ResetTo(world.Track, p, MathF.Atan2(t.Y, t.X));
        car.State.Velocity = t * 15f;
        car.State.AddItem(ItemKind.Turbo);
        car.State.AddItem(ItemKind.Spring);

        car.Input = new CarInput(1f, 0f, 0f, false, UseItem: true);
        world.Step();
        Assert.True(car.State.BoostTime > 0f);
        Assert.Equal(ItemKind.Spring, car.State.Item);
        Assert.Equal(1, car.State.ItemCount);
    }

    [Fact]
    public void Driving_between_two_boxes_takes_both_but_gives_one_gift()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());
        ItemBoxRow row = world.Track.Features.ItemBoxRows[0];
        float between = (row.Laterals[1] + row.Laterals[2]) / 2f;
        (Vector2 p, Vector2 t) = world.Track.SampleAt(row.Distance - 8f);
        car.ResetTo(world.Track, p + new Vector2(-t.Y, t.X) * between, MathF.Atan2(t.Y, t.X));
        car.State.Velocity = t * 15f;

        for (int i = 0; i < World.TickRate; i++)
        {
            car.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
        }

        Assert.False(world.BoxReady(0, 1));
        Assert.False(world.BoxReady(0, 2));
        Assert.Equal(1, car.State.ItemCount);
    }

    [Fact]
    public void A_full_store_leaves_the_gift_and_says_so()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());
        ItemBoxRow row = world.Track.Features.ItemBoxRows[0];
        (Vector2 p, Vector2 t) = world.Track.SampleAt(row.Distance - 8f);
        car.ResetTo(world.Track, p + new Vector2(-t.Y, t.X) * row.Laterals[1], MathF.Atan2(t.Y, t.X));
        car.State.AddItem(ItemKind.Marbles);
        car.State.AddItem(ItemKind.Marbles);
        car.State.AddItem(ItemKind.Spring);
        car.State.Velocity = t * 15f;

        CarEvents seen = CarEvents.None;
        for (int i = 0; i < World.TickRate; i++)
        {
            car.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
            seen |= car.State.Events;
        }

        Assert.True(seen.HasFlag(CarEvents.ItemStoreFull));
        Assert.Equal(ItemKind.Spring, car.State.ItemAt(2));
    }
}
