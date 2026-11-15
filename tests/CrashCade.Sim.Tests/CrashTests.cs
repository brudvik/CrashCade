using System.Numerics;

namespace CrashCade.Sim.Tests;

public class CrashTests
{
    private static readonly CarParams P = new();

    private static CarState Car(float x, float y, float heading, float vx, float vy) =>
        new() { Position = new Vector2(x, y), Heading = heading, Velocity = new Vector2(vx, vy) };

    [Fact]
    public void A_nudge_on_the_side_makes_the_victim_skid_and_costs_the_attacker_little()
    {
        var victim = Car(0, 0, 0f, 25, 0);
        var attacker = Car(-0.5f, -2.3f, 0.12f, 25, 3);
        float before = attacker.Velocity.Length();

        (HitKind onAttacker, HitKind onVictim) = CarCollision.Resolve(ref attacker, P, ref victim, P);

        Assert.Equal(HitKind.None, onAttacker);
        Assert.Equal(HitKind.Bump, onVictim);
        Assert.True(victim.SkidTime > 0f);
        Assert.Equal(0f, victim.SpinTime);
        Assert.True(attacker.Velocity.Length() > before * 0.88f, $"Attacker kept {attacker.Velocity.Length() / before:P0}.");
    }

    [Fact]
    public void Ploughing_square_into_a_side_spins_the_victim_and_costs_the_attacker_a_lot()
    {
        var victim = Car(0, 0, 0f, 15, 0);
        var attacker = Car(0, -2.4f, MathF.PI / 2f, 0, 20);

        (_, HitKind onVictim) = CarCollision.Resolve(ref attacker, P, ref victim, P);

        Assert.Equal(HitKind.Spin, onVictim);
        Assert.True(victim.SpinTime > 0f);
        Assert.True(attacker.Velocity.Length() < 20f * 0.75f);
    }

    [Fact]
    public void An_angled_hit_on_a_rear_corner_spins_the_victim_round()
    {
        var victim = Car(0, 0, 0f, 20, 0);
        var attacker = Car(-1.6f, -1.7f, 0.4f, 22, 7);

        (_, HitKind onVictim) = CarCollision.Resolve(ref attacker, P, ref victim, P);
        Assert.Equal(HitKind.Pit, onVictim);

        float startHeading = victim.Heading;
        float turned = 0f;
        for (int i = 0; i < World.TickRate / 2; i++)
        {
            float h = victim.Heading;
            CarPhysics.Step(ref victim, new CarInput(1f, 0f, 1f, false, false), P, World.TickDelta);
            turned += CarPhysics.WrapAngle(victim.Heading - h);
        }

        Assert.True(MathF.Abs(turned) > 1.5f, $"Turned only {turned:0.00} rad from {startHeading}.");
        Assert.True(turned < 0f, "The tail was pushed right, so the nose should swing left.");
    }

    [Fact]
    public void Front_to_front_both_lose_most_of_their_speed_and_see_stars()
    {
        var a = Car(0, 0, 0f, 20, 0);
        var b = Car(2.3f, 0, MathF.PI, -20, 0);

        (HitKind onA, HitKind onB) = CarCollision.Resolve(ref a, P, ref b, P);

        Assert.Equal(HitKind.HeadOn, onA);
        Assert.Equal(HitKind.HeadOn, onB);
        Assert.True(a.Velocity.Length() < 10f && b.Velocity.Length() < 10f);
        Assert.True(a.DizzyTime > 0f && b.DizzyTime > 0f);
    }

    [Fact]
    public void A_push_from_behind_only_wobbles_the_car_in_front()
    {
        var victim = Car(0, 0, 0f, 15, 0);
        var attacker = Car(-2.4f, 0, 0f, 25, 0);

        (_, HitKind onVictim) = CarCollision.Resolve(ref attacker, P, ref victim, P);

        Assert.Equal(HitKind.RearPush, onVictim);
        Assert.Equal(0f, victim.SpinTime);
        Assert.True(victim.Velocity.X > 15f, "The car in front gets shoved forward.");
    }

    [Fact]
    public void A_boosting_car_rams_harder_and_loses_less()
    {
        var victimPlain = Car(0, 0, 0f, 15, 0);
        var plain = Car(0, -2.4f, MathF.PI / 2f, 0, 20);
        CarCollision.Resolve(ref plain, P, ref victimPlain, P);

        var victimBoosted = Car(0, 0, 0f, 15, 0);
        var boosted = Car(0, -2.4f, MathF.PI / 2f, 0, 20);
        boosted.BoostTime = 1f;
        CarCollision.Resolve(ref boosted, P, ref victimBoosted, P);

        Assert.True(boosted.Velocity.Length() > plain.Velocity.Length() * 2f);
        Assert.True(victimBoosted.Velocity.Y > victimPlain.Velocity.Y);
    }

    [Fact]
    public void A_car_that_just_spun_is_protected_from_another_spin()
    {
        var victim = Car(0, 0, 0f, 15, 0);
        victim.ProtectedTime = 1f;
        var attacker = Car(0, -2.4f, MathF.PI / 2f, 0, 20);

        (_, HitKind onVictim) = CarCollision.Resolve(ref attacker, P, ref victim, P);

        Assert.Equal(HitKind.Bump, onVictim);
        Assert.Equal(0f, victim.SpinTime);
    }

    [Fact]
    public void While_spinning_the_steering_does_nothing_and_protection_follows()
    {
        var left = Car(0, 0, 0f, 20, 0);
        left.SpinTime = 0.5f;
        left.SpinRate = 8f;
        var right = left;

        for (int i = 0; i < 20; i++)
        {
            CarPhysics.Step(ref left, new CarInput(1f, 0f, -1f, false, false), P, World.TickDelta);
            CarPhysics.Step(ref right, new CarInput(1f, 0f, 1f, false, false), P, World.TickDelta);
        }

        Assert.Equal(left.Heading, right.Heading, 0.0001f);

        for (int i = 0; i < World.TickRate; i++) CarPhysics.Step(ref left, default, P, World.TickDelta);
        Assert.Equal(0f, left.SpinTime);
        Assert.True(left.ProtectedTime > 0f);
    }

    [Fact]
    public void Driving_straight_into_a_wall_stops_the_car_but_grazing_it_keeps_the_speed()
    {
        Track circle = Circle(100f, 16f);

        var slam = Car(106.9f, 0, 0f, 25, 0);
        int hint = -1;
        TrackCollision.Resolve(ref slam, P, circle, ref hint);
        Assert.Equal(HitKind.WallSlam, slam.LastHit);
        Assert.True(slam.Velocity.Length() < 8f);
        Assert.True(slam.DizzyTime > 0f);

        var graze = Car(106.9f, 0, MathF.PI / 2f, 3, 25);
        float before = graze.Velocity.Length();
        hint = -1;
        TrackCollision.Resolve(ref graze, P, circle, ref hint);
        Assert.NotEqual(HitKind.WallSlam, graze.LastHit);
        Assert.True(graze.Velocity.Length() > before * 0.9f);
    }

    [Fact]
    public void Awards_go_to_whoever_earned_them()
    {
        var world = new World(TrackLayouts.Toybox());
        var p = new CarParams();
        RaceCar a = world.AddCar(p);
        RaceCar b = world.AddCar(p);
        RaceCar c = world.AddCar(p);
        a.Name = "A"; b.Name = "B"; c.Name = "C";
        a.SpinsCaused = 3;
        b.TimesSpun = 2;

        IReadOnlyList<RaceAward> awards = RaceAwards.Compute(world.Cars);

        Assert.Contains(awards, w => w.Kind == AwardKind.BumpKing && w.Car == a && w.Count == 3);
        Assert.Contains(awards, w => w.Kind == AwardKind.Unluckiest && w.Car == b && w.Count == 2);
        Assert.DoesNotContain(awards, w => w.Kind == AwardKind.Kamikaze);
    }

    [Fact]
    public void Race_counts_spins_for_attacker_and_victim()
    {
        var race = new Race(TrackLayouts.Toybox(), new RaceSettings { CountdownSeconds = 0.1f });
        var p = new CarParams();
        RaceCar a = race.AddCar("A", p);
        RaceCar b = race.AddCar("B", p);
        for (int i = 0; i < 12; i++) race.Step();

        race.RecordHit(new HitRecord(a.Id, b.Id, HitKind.Pit));
        race.RecordHit(new HitRecord(b.Id, a.Id, HitKind.HeadOn));

        Assert.Equal(1, a.SpinsCaused);
        Assert.Equal(1, b.TimesSpun);
        Assert.Equal(1, a.HeadOns);
    }

    private static Track Circle(float radius, float width, int points = 256)
    {
        var pts = new Vector2[points];
        for (int i = 0; i < points; i++)
        {
            float angle = MathF.Tau * i / points;
            pts[i] = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
        }

        return new Track(pts, width / 2f);
    }
}
