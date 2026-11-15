using System.Numerics;

namespace CrashCade.Sim.Tests;

public class CarPhysicsTests
{
    private const float Dt = World.TickDelta;

    private static void Run(ref CarState s, CarInput input, CarParams p, float seconds)
    {
        for (int i = 0; i < (int)(seconds * World.TickRate); i++) CarPhysics.Step(ref s, input, p, Dt);
    }

    [Fact]
    public void Throttle_reaches_top_speed_but_not_beyond()
    {
        var p = new CarParams();
        var s = new CarState();
        Run(ref s, new CarInput(1f, 0f, 0f, false, false), p, 6f);

        Assert.InRange(s.ForwardSpeed, p.MaxSpeed * 0.95f, p.MaxSpeed * 1.01f);
    }

    [Fact]
    public void Brake_stops_the_car_and_then_reverses()
    {
        var p = new CarParams();
        var s = new CarState { Velocity = new Vector2(p.MaxSpeed, 0f) };
        Run(ref s, new CarInput(0f, 1f, 0f, false, false), p, p.MaxSpeed / p.BrakeDeceleration + 0.05f);
        Assert.InRange(s.ForwardSpeed, -1.5f, 0.5f);

        Run(ref s, new CarInput(0f, 1f, 0f, false, false), p, 3f);
        Assert.InRange(s.ForwardSpeed, -p.MaxReverseSpeed - 0.1f, -p.MaxReverseSpeed * 0.8f);
    }

    [Fact]
    public void Positive_steer_turns_right_which_is_clockwise()
    {
        var p = new CarParams();
        var s = new CarState { Velocity = new Vector2(20f, 0f) };
        Run(ref s, new CarInput(1f, 0f, 1f, false, false), p, 0.3f);

        Assert.True(s.Heading > 0f);
        Assert.True(s.Position.Y > 0f);
    }

    [Fact]
    public void A_long_drift_puts_two_boosts_in_store_on_release()
    {
        var p = new CarParams();
        var s = new CarState { Velocity = new Vector2(p.MaxSpeed, 0f) };

        Run(ref s, new CarInput(1f, 0f, 1f, true, false), p, p.DriftTier2Time + 0.2f);
        Assert.True(s.Drifting);
        Assert.Equal(2, s.DriftTier(p));

        CarPhysics.Step(ref s, new CarInput(1f, 0f, 0f, false, false), p, Dt);
        Assert.False(s.Drifting);
        Assert.True(s.Events.HasFlag(CarEvents.BoostEarned));
        Assert.Equal(2, s.BoostCharges);
        Assert.Equal(0f, s.BoostTime);
    }

    [Fact]
    public void A_short_drift_gives_no_boost()
    {
        var p = new CarParams();
        var s = new CarState { Velocity = new Vector2(p.MaxSpeed, 0f) };

        Run(ref s, new CarInput(1f, 0f, 1f, true, false), p, p.DriftTier1Time * 0.5f);
        CarPhysics.Step(ref s, new CarInput(1f, 0f, 0f, false, false), p, Dt);

        Assert.Equal(0f, s.BoostTime);
        Assert.Equal(0, s.BoostCharges);
    }

    [Fact]
    public void Drifting_slides_more_than_normal_cornering()
    {
        var p = new CarParams();
        var grip = new CarState { Velocity = new Vector2(p.MaxSpeed, 0f) };
        var drift = grip;

        Run(ref grip, new CarInput(1f, 0f, 1f, false, false), p, 0.8f);
        Run(ref drift, new CarInput(1f, 0f, 1f, true, false), p, 0.8f);

        Assert.True(MathF.Abs(drift.SideSlip) > MathF.Abs(grip.SideSlip) * 2f);
    }
}

public class TrackTests
{
    private static Track Circle(float radius, float width, int points = 256)
    {
        var pts = new Vector2[points];
        for (int i = 0; i < points; i++)
        {
            float a = MathF.Tau * i / points;
            pts[i] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
        }

        return new Track(pts, width / 2f);
    }

    [Fact]
    public void Circle_track_length_is_close_to_circumference()
    {
        Track t = Circle(100f, 10f);
        Assert.Equal(MathF.Tau * 100f, t.Length, 1f);
    }

    [Fact]
    public void Query_reports_signed_lateral_offset()
    {
        // Increasing angle is clockwise on a Y-down screen, so the centre is to the driver's right.
        Track t = Circle(100f, 10f);
        Assert.Equal(3f, t.Query(new Vector2(97f, 0f)).Lateral, 0.1f);
        Assert.Equal(-3f, t.Query(new Vector2(103f, 0f)).Lateral, 0.1f);
    }

    [Fact]
    public void Wall_keeps_a_car_inside_the_track()
    {
        var p = new CarParams();
        Track t = Circle(100f, 16f);
        var s = new CarState { Position = new Vector2(100f, 0f), Heading = MathF.PI / 2f };
        int hint = -1;

        // Full throttle straight ahead; on a circle that means driving into the outer wall repeatedly.
        for (int i = 0; i < 10 * World.TickRate; i++)
        {
            CarPhysics.Step(ref s, new CarInput(1f, 0f, 0f, false, false), p, World.TickDelta);
            TrackCollision.Resolve(ref s, p, t, ref hint);
            Assert.True(MathF.Abs(t.Query(s.Position).Lateral) <= t.HalfWidth - p.Radius + 0.01f);
        }
    }

    [Fact]
    public void Toybox_has_no_curve_tighter_than_the_rails_can_follow()
    {
        // The rails sit ~9 m from the centreline. A curve tighter than that folds the inner edge of the
        // track mesh into a spike, so keep a healthy margin.
        Track t = TrackLayouts.Toybox();
        ReadOnlySpan<Vector2> p = t.Points;
        float tightest = float.MaxValue;
        for (int i = 0; i < p.Length; i++)
        {
            Vector2 a = p[(i - 3 + p.Length) % p.Length], b = p[i], c = p[(i + 3) % p.Length];
            float area = MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y)) / 2f;
            if (area < 1e-4f) continue;
            float radius = Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(c, a) / (4f * area);
            tightest = MathF.Min(tightest, radius);
        }

        Assert.True(tightest > t.HalfWidth + 5f, $"Tightest curve radius is {tightest:0.0} m.");
    }

    [Fact]
    public void Toybox_layout_has_sensible_length_and_grid()
    {
        Track t = TrackLayouts.Toybox();
        Assert.InRange(t.Length, 500f, 1000f);

        for (int i = 0; i < 4; i++)
        {
            (Vector2 pos, _) = t.GridSlot(i);
            TrackQuery q = t.Query(pos);
            Assert.True(MathF.Abs(q.Lateral) < t.HalfWidth - 1.5f);
            Assert.True(q.Distance > t.Length / 2f, "Grid slots should be behind the start line.");
        }
    }
}

public class LapTrackerTests
{
    [Fact]
    public void Counts_start_then_laps()
    {
        var laps = new LapTracker(100f, 95f);
        Assert.Equal(LapEvent.None, laps.Update(98f));
        Assert.Equal(LapEvent.StartLineCrossed, laps.Update(1f));

        for (float d = 2f; d < 100f; d += 2f) Assert.Equal(LapEvent.None, laps.Update(d));
        Assert.Equal(LapEvent.LapCompleted, laps.Update(1f));
        Assert.Equal(1, laps.LapsCompleted);
    }

    [Fact]
    public void Rocking_back_and_forth_over_the_line_does_not_count_laps()
    {
        var laps = new LapTracker(100f, 95f);
        laps.Update(1f);
        for (int i = 0; i < 10; i++)
        {
            laps.Update(98f);
            laps.Update(2f);
        }

        Assert.Equal(0, laps.LapsCompleted);
    }
}

public class CarCollisionTests
{
    [Fact]
    public void Overlapping_cars_are_separated_and_bounce()
    {
        var p = new CarParams();
        var a = new CarState { Position = new Vector2(0f, 0f), Velocity = new Vector2(10f, 0f) };
        var b = new CarState { Position = new Vector2(2f, 0f), Velocity = Vector2.Zero };

        CarCollision.Resolve(ref a, p, ref b, p);

        Assert.True(Vector2.Distance(a.Position, b.Position) >= p.Radius * 2f - 0.001f);
        Assert.True(b.Velocity.X > 0f);
        Assert.True(a.Velocity.X < 10f);
        Assert.True(a.Events.HasFlag(CarEvents.CarHit));
    }
}

public class WorldTests
{
    [Fact]
    public void Autopilot_completes_a_lap_of_toybox_without_getting_stuck()
    {
        var world = new World(TrackLayouts.Toybox());
        RaceCar car = world.AddCar(new CarParams());

        for (int i = 0; i < 90 * World.TickRate && car.Laps.LapsCompleted < 1; i++)
        {
            car.Input = AutoPilot.Drive(car.State, world.Track, car.TrackHint);
            world.Step();
        }

        Assert.Equal(1, car.Laps.LapsCompleted);
        Assert.NotNull(car.LastLapTime);
        Assert.InRange(car.LastLapTime!.Value, 15f, 60f);
    }

    [Fact]
    public void Four_cars_on_the_grid_do_not_overlap()
    {
        var world = new World(TrackLayouts.Toybox());
        var p = new CarParams();
        for (int i = 0; i < 4; i++) world.AddCar(p);

        world.Step();

        foreach (RaceCar car in world.Cars)
        {
            Assert.False(car.State.Events.HasFlag(CarEvents.CarHit));
        }
    }
}
