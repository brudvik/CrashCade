using System.Numerics;
using CrashCade.Net;

namespace CrashCade.Sim.Tests;

/// <summary>Version-2 tracks that cross themselves: figure-8s with an overpass.</summary>
public class CrossingTests
{
    private static IEnumerable<uint> Seeds(int count, uint salt = 0) => Enumerable.Range(1, count).Select(i => (uint)i * 2654435761u + salt & TrackCode.SeedMask);

    /// <summary>The first generated figure-8 of a theme (by seed), for tests that need one.</summary>
    private static Track FigureEight(TrackTheme theme = TrackTheme.Playroom) =>
        Seeds(200, 5).Select(s => TrackGenerator.Generate(theme, s)).First(t => t.Features.Overpasses.Count == 1);

    [Theory]
    [InlineData(TrackTheme.Playroom)]
    [InlineData(TrackTheme.Kitchen)]
    [InlineData(TrackTheme.Bathroom)]
    [InlineData(TrackTheme.Sandbox)]
    public void Some_tracks_are_figure_eights_and_every_crossing_has_its_overpass(TrackTheme theme)
    {
        int eights = 0;
        const int count = 150;
        foreach (uint seed in Seeds(count, 3))
        {
            Track track = TrackGenerator.Generate(theme, seed);
            string id = track.Code.ToString();
            Assert.True(track.Code == TrackCode.Generated(theme, seed), $"{id}: no attempt worked.");
            Assert.Empty(TrackValidator.Problems(track).Select(p => $"{id}: {p}"));
            var analysis = TrackAnalysis.Of(track);
            Assert.Equal(analysis.Crossings.Count, track.Features.Overpasses.Count);
            if (track.Features.Overpasses.Count == 0) continue;

            eights++;
            Overpass o = track.Features.Overpasses[0];
            TrackCrossing c = analysis.Crossings[0];
            Assert.True(c.Angle >= TrackValidator.MinCrossingAngle, $"{id}: shallow crossing.");
            Assert.InRange(track.Features.RoadHeightAt(track, o.Center), Overpass.DefaultHeight - 0.01f, Overpass.DefaultHeight + 0.01f);
            Assert.Equal(0f, track.Features.RoadHeightAt(track, o.LowerCenter));
            Assert.Equal(0f, track.Features.RoadHeightAt(track, 0f));

            // Nothing that sits on the road may be near either pass of the crossing.
            foreach (ItemBoxRow row in track.Features.ItemBoxRows) Assert.True(MathF.Abs(TrackFeatures.Delta(track, o.LowerCenter, row.Distance)) > 20f, $"{id}: gift row under the overpass.");
            foreach (TrackRange ball in track.Features.BallRanges)
            {
                Assert.False(TrackValidator.Overlap(track, ball.Start, ball.End - ball.Start, o.LowerCenter - 20f, 40f, 0f), $"{id}: ball under the overpass.");
            }
        }

        if (theme == TrackTheme.Sandbox) Assert.Equal(count, eights);
        else Assert.InRange(eights, count / 7, count * 3 / 5);
    }

    [Fact]
    public void Crossing_tracks_come_as_figure_eights_and_as_loops_with_a_loop_inside()
    {
        // Whole turns in a lap: 0 for a figure-8 (the lobes turn opposite ways), 2 for a loop with a loop inside.
        static int Turns(Track track)
        {
            float sum = 0f;
            ReadOnlySpan<Vector2> p = track.Points;
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = p[(i + 1) % p.Length] - p[i];
                Vector2 b = p[(i + 2) % p.Length] - p[(i + 1) % p.Length];
                sum += MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b));
            }

            return (int)MathF.Round(MathF.Abs(sum) / MathF.Tau);
        }

        int[] turns = Seeds(60, 17).Select(s => Turns(TrackGenerator.Generate(TrackTheme.Sandbox, s))).ToArray();
        Assert.All(turns, t => Assert.True(t is 0 or 2, $"{t} turns"));
        Assert.InRange(turns.Count(t => t == 2), 60 / 6, 60 * 2 / 3);
    }

    [Fact]
    public void Old_codes_keep_their_version_and_build_as_loops()
    {
        Assert.True(TrackCode.TryParse("L1-7KQ2MX", out TrackCode? old));
        Track track = TrackCatalog.Create(old.Value);
        Assert.Equal(1, track.Code.Version);
        Assert.Empty(track.Features.Overpasses);
        Assert.False(TrackCatalog.CanBuild(new TrackCode(TrackTheme.Sandbox, 1, 5)));
        Assert.True(TrackCatalog.CanBuild(TrackCode.Generated(TrackTheme.Sandbox, 5)));
        Assert.Equal(TrackTheme.Sandbox, TrackSelection.Parse("random-sandbox")!.Value.Theme);
        Assert.True(TrackCode.TryParse(TrackCode.Generated(TrackTheme.Sandbox, 77).ToString(), out TrackCode? sand));
        Assert.Equal(TrackTheme.Sandbox, sand.Value.Theme);
    }

    [Fact]
    public void Cars_on_the_overpass_and_under_it_do_not_touch()
    {
        Track track = FigureEight();
        Overpass o = track.Features.Overpasses[0];
        var world = new World(track);
        RaceCar over = world.AddCar(new CarParams());
        RaceCar under = world.AddCar(new CarParams());
        Place(world, over, o.Center, 12f);
        Place(world, under, o.LowerCenter, 12f);
        Assert.True(Vector2.Distance(over.State.Position, under.State.Position) < 1f, "Both cars should be right at the crossing.");

        CarEvents seen = CarEvents.None;
        for (int i = 0; i < 20; i++)
        {
            over.Input = new CarInput(0.5f, 0f, 0f, false, false);
            under.Input = new CarInput(0.5f, 0f, 0f, false, false);
            world.Step();
            seen |= over.State.Events | under.State.Events;
            Assert.DoesNotContain(world.ScoreEvents, e => e.Kind == ScoreKind.Flyover);
        }

        Assert.False(seen.HasFlag(CarEvents.CarHit), "Cars on different levels must not collide.");
        Assert.True(over.State.Ground > 4f);
        Assert.True(under.State.Ground < 0.1f);
    }

    [Fact]
    public void Driving_through_the_crossing_stays_on_the_right_pass_and_a_reset_there_too()
    {
        Track track = FigureEight();
        Overpass o = track.Features.Overpasses[0];
        foreach (float pass in new[] { o.Center, o.LowerCenter })
        {
            var world = new World(track);
            RaceCar car = world.AddCar(new CarParams());
            Place(world, car, pass - 30f, 20f);
            float last = car.State.TrackDistance;
            for (int i = 0; i < 180; i++)
            {
                car.Input = AutoPilot.Drive(car.State, track, car.TrackHint);
                world.Step();
                float step = TrackFeatures.Delta(track, last, car.State.TrackDistance);
                Assert.InRange(step, -0.2f, 1.5f);
                last = car.State.TrackDistance;
            }

            // Back to the crossing and reset there: still on the same pass.
            Place(world, car, pass, 0f);
            world.ResetCar(car);
            Assert.True(MathF.Abs(TrackFeatures.Delta(track, pass, car.State.TrackDistance)) < 2f, "The reset jumped to the other pass.");
        }
    }

    [Fact]
    public void Marbles_on_the_overpass_only_catch_cars_up_there()
    {
        Track track = FigureEight();
        Overpass o = track.Features.Overpasses[0];
        var world = new World(track);
        RaceCar under = world.AddCar(new CarParams());
        Place(world, under, o.LowerCenter - 8f, 15f);
        world.Step();
        (Vector2 at, _) = track.SampleAt(o.Center);
        world.AddPatch(99, 5, at, 3f, 10f, DropKind.Marbles, level: Overpass.DefaultHeight);

        CarEvents seen = CarEvents.None;
        for (int i = 0; i < 60; i++)
        {
            under.Input = new CarInput(1f, 0f, 0f, false, false);
            world.Step();
            seen |= under.State.Events;
        }

        Assert.False(seen.HasFlag(CarEvents.MarbleHit));
    }

    [Theory]
    [InlineData(TrackTheme.Playroom)]
    [InlineData(TrackTheme.Sandbox)]
    public void A_figure_eight_goes_over_the_network_with_its_overpass(TrackTheme theme)
    {
        Track sent = FigureEight(theme);
        var w = new ByteWriter();
        w.WriteTrack(sent);
        Track got = new ByteReader(w.Buffer[..w.Length]).ReadTrack();
        Assert.Equal(sent.Features.Overpasses, got.Features.Overpasses);
        Assert.Equal(sent.Points.ToArray(), got.Points.ToArray());
    }

    [Theory]
    [InlineData(BotDifficulty.Easy)]
    [InlineData(BotDifficulty.Normal)]
    [InlineData(BotDifficulty.Hard)]
    public void Bots_get_round_figure_eights(BotDifficulty difficulty)
    {
        foreach (TrackTheme theme in new[] { TrackTheme.Playroom, TrackTheme.Kitchen, TrackTheme.Bathroom, TrackTheme.Sandbox })
        {
            Track track = Seeds(200, 11 + (uint)difficulty).Select(s => TrackGenerator.Generate(theme, s)).First(t => t.Features.Overpasses.Count == 1);
            var race = new Race(track, new RaceSettings { Laps = 2, CountdownSeconds = 0.1f, FinishGraceSeconds = 120f }, seed: 3);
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

    private static void Place(World world, RaceCar car, float distance, float speed)
    {
        Track track = world.Track;
        (Vector2 p, Vector2 t) = track.SampleAt(distance);
        car.ResetTo(track, p, MathF.Atan2(t.Y, t.X), distance);
        car.State.Velocity = t * speed;
        car.State.Ground = track.Features.RoadHeightAt(track, distance);
        car.PreviousState = car.State;
    }
}
