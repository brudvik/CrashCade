using System.Globalization;
using System.Numerics;
using System.Text;
using CrashCade.Net;

namespace CrashCade.Sim.Tests;

public class TrackGeneratorTests
{
    private static IEnumerable<uint> Seeds(int count, uint salt = 0) => Enumerable.Range(1, count).Select(i => (uint)i * 2654435761u + salt & TrackCode.SeedMask);

    [Fact]
    public void Track_codes_read_back_and_forgive_typing()
    {
        var code = TrackCode.Generated(TrackTheme.Kitchen, 0x2ABCDEF);
        string text = code.ToString();
        Assert.Matches($"^K{TrackGenerator.Version}-[0-9A-Z]{{6}}$", text);
        Assert.True(TrackCode.TryParse(text, out TrackCode? back));
        Assert.Equal(code, back);
        Assert.True(TrackCode.TryParse(" " + text.ToLowerInvariant().Replace("-", "") + " ", out back));
        Assert.Equal(code, back);

        // O for 0 and I/L for 1, as people type them.
        Assert.True(TrackCode.TryParse("L1-0O1IL0", out TrackCode? confused));
        Assert.True(TrackCode.TryParse("L1-001110", out TrackCode? plain));
        Assert.Equal(plain, confused);

        var bath = TrackCode.Generated(TrackTheme.Bathroom, 0x1234567);
        Assert.Matches($"^B{TrackGenerator.Version}-[0-9A-Z]{{6}}$", bath.ToString());
        Assert.True(TrackCode.TryParse(bath.ToString(), out TrackCode? bathBack));
        Assert.Equal(bath, bathBack);
        Assert.Equal(TrackTheme.Bathroom, TrackSelection.Parse("random-bathroom")!.Value.Theme);

        Assert.False(TrackCode.TryParse("X1-000000", out _));
        Assert.False(TrackCode.TryParse("L1-00000", out _));
        Assert.False(TrackCode.TryParse("L1-0000U0", out _));
        Assert.False(TrackCode.TryParse("", out _));
    }

    [Theory]
    [InlineData(TrackId.Toybox)]
    [InlineData(TrackId.Kitchen)]
    public void Classic_tracks_have_classic_codes_and_build_from_them(TrackId id)
    {
        TrackCode code = TrackCode.Classic(id);
        Assert.True(code.IsClassic);
        Assert.True(TrackCatalog.CanBuild(code));
        Track track = TrackCatalog.Create(code);
        Assert.Equal(code, track.Code);
        Assert.Equal(TrackLayouts.ThemeOf(id), track.Theme);
        Assert.Empty(TrackValidator.ShapeProblems(track));
    }

    [Fact]
    public void A_code_from_another_generator_version_is_not_built_here()
    {
        var future = new TrackCode(TrackTheme.Playroom, TrackGenerator.Version + 1, 12345);
        Assert.False(TrackCatalog.CanBuild(future));
        Assert.True(TrackCatalog.Create(future).Code.IsClassic);
    }

    [Theory]
    [InlineData(TrackTheme.Playroom)]
    [InlineData(TrackTheme.Kitchen)]
    [InlineData(TrackTheme.Bathroom)]
    public void The_same_seed_gives_the_same_track_and_other_seeds_other_tracks(TrackTheme theme)
    {
        Track a = TrackGenerator.Generate(theme, 777);
        Track b = TrackGenerator.Generate(theme, 777);
        Track c = TrackGenerator.Generate(theme, 778);
        Assert.Equal(Fingerprint(a), Fingerprint(b));
        Assert.NotEqual(Fingerprint(a), Fingerprint(c));
        Assert.Equal(TrackCode.Generated(theme, 777), a.Code);
    }

    /// <summary>
    /// Saved codes must keep giving the same track. If this fails, the generator changed: if that was meant,
    /// bump <see cref="TrackGenerator.Version"/> (old codes then can't be built) and update the fingerprints.
    /// </summary>
    [Theory]
    [InlineData("L1-000001", "72D6BF29")]
    [InlineData("L1-7KQ2MX", "13C6C415")]
    [InlineData("K1-000001", "82C37042")]
    [InlineData("K1-ZZZZZZ", "635C2688")]
    public void Saved_codes_keep_giving_the_same_track(string code, string fingerprint)
    {
        Assert.True(TrackCode.TryParse(code, out TrackCode? parsed));
        Assert.Equal(fingerprint, Fingerprint(TrackCatalog.Create(parsed.Value)));
    }

    [Theory]
    [InlineData(TrackTheme.Playroom)]
    [InlineData(TrackTheme.Kitchen)]
    [InlineData(TrackTheme.Bathroom)]
    public void Every_generated_track_is_valid_and_has_what_its_theme_needs(TrackTheme theme)
    {
        foreach (uint seed in Seeds(300))
        {
            Track track = TrackGenerator.Generate(theme, seed);
            string id = TrackCode.Generated(theme, seed).ToString();
            Assert.True(track.Code == TrackCode.Generated(theme, seed), $"{id}: no attempt worked, fell back to a classic.");
            Assert.Empty(TrackValidator.Problems(track).Select(p => $"{id}: {p}"));
            bool crosses = track.Features.Overpasses.Count > 0;
            Assert.InRange(track.Length, (crosses ? TrackGenerator.CrossingMinLength : TrackGenerator.MinLength) - 20f, (crosses ? TrackGenerator.CrossingMaxLength : TrackGenerator.MaxLength) + 20f);

            TrackFeatures f = track.Features;
            Assert.True(f.ItemBoxRows.Count == 2, $"{id}: {f.ItemBoxRows.Count} gift rows.");
            Assert.True(f.BoostPads.Count >= 2, $"{id}: {f.BoostPads.Count} boost pads.");
            Assert.True(f.BallRanges.Count >= 2, $"{id}: {f.BallRanges.Count} ball ranges.");
            if (theme == TrackTheme.Kitchen)
            {
                Assert.True(f.Bridges.Count == 1, $"{id}: no bridge.");
                Assert.True(f.Surfaces.Count >= 2, $"{id}: {f.Surfaces.Count} butter/syrup patches.");
                Assert.Null(f.Crossing);
            }
            else if (theme == TrackTheme.Bathroom)
            {
                Assert.True(f.Bridges.Count == 1, $"{id}: no bridge.");
                Assert.True(f.Surfaces.Count >= 2, $"{id}: {f.Surfaces.Count} soap patches.");
                Assert.All(f.Surfaces, s => Assert.Equal(SurfaceKind.Soap, s.Kind));
                Assert.Null(f.Crossing);
                Assert.True(f.Drains.Count == 1, $"{id}: {f.Drains.Count} drains.");
                Assert.True(f.Showers.Count == 1, $"{id}: {f.Showers.Count} showers.");
                foreach (Drain drain in f.Drains)
                {
                    (float min, float max) = f.SafeSpanAt(track, drain.Distance);
                    float room = MathF.Max(drain.Lateral - drain.Radius - min, max - drain.Lateral - drain.Radius);
                    Assert.True(room >= 3f, $"{id}: no room to drive round the drain.");
                }
            }
            else
            {
                Assert.True(f.Crossing.HasValue, $"{id}: no train crossing.");
                Assert.Empty(f.Bridges);
                Assert.Empty(f.Surfaces);
            }
        }
    }

    [Fact]
    public void Most_tracks_get_a_ramp_and_a_narrowing()
    {
        int ramps = 0;
        int narrowings = 0;
        int total = 0;
        foreach (TrackTheme theme in new[] { TrackTheme.Playroom, TrackTheme.Kitchen, TrackTheme.Bathroom })
        {
            foreach (uint seed in Seeds(100, 17))
            {
                Track track = TrackGenerator.Generate(theme, seed);
                total++;
                if (track.Features.Ramps.Count > 0) ramps++;
                if (track.Features.Narrowings.Count > 0) narrowings++;
            }
        }

        Assert.True(ramps > total * 0.8f, $"Ramps on {ramps} of {total}.");
        Assert.True(narrowings > total * 0.8f, $"Narrowings on {narrowings} of {total}.");
    }

    [Fact]
    public void Generated_tracks_differ_in_shape()
    {
        var sizes = Seeds(40).Select(s => TrackAnalysis.Of(TrackGenerator.Generate(TrackTheme.Playroom, s))).Select(a => a.Size.X / a.Size.Y).ToList();
        Assert.True(sizes.Max() - sizes.Min() > 0.4f, $"Aspect ratios {sizes.Min():F2}..{sizes.Max():F2}: too alike.");
    }

    /// <summary>
    /// Bots finish every generated track in a sensible time. Bridge falls vary from race to race (a shove at the
    /// wrong moment) on the hand-made kitchen too, which averages ~0.9 per two-lap race for Normal bots and ~1.1
    /// for Hard, so the bar is on the average over many tracks, not on each race.
    /// </summary>
    [Theory]
    [InlineData(TrackTheme.Playroom, BotDifficulty.Normal, 30)]
    [InlineData(TrackTheme.Kitchen, BotDifficulty.Normal, 30)]
    [InlineData(TrackTheme.Playroom, BotDifficulty.Easy, 8)]
    [InlineData(TrackTheme.Kitchen, BotDifficulty.Easy, 8)]
    [InlineData(TrackTheme.Playroom, BotDifficulty.Hard, 8)]
    [InlineData(TrackTheme.Kitchen, BotDifficulty.Hard, 8)]
    [InlineData(TrackTheme.Bathroom, BotDifficulty.Normal, 30)]
    [InlineData(TrackTheme.Bathroom, BotDifficulty.Easy, 8)]
    [InlineData(TrackTheme.Bathroom, BotDifficulty.Hard, 8)]
    public void Bots_get_round_generated_tracks(TrackTheme theme, BotDifficulty difficulty, int tracks)
    {
        var falls = new List<int>();
        foreach (uint seed in Seeds(tracks, (uint)difficulty * 101u))
        {
            Track track = TrackGenerator.Generate(theme, seed);
            string id = track.Code.ToString();
            var race = new Race(track, new RaceSettings { Laps = 2, CountdownSeconds = 0.1f, FinishGraceSeconds = 120f }, seed: (int)seed);
            for (int i = 0; i < 4; i++) race.AddCar($"Bot{i}", new CarParams(), isBot: true, BotRoster.Profiles[i % BotRoster.Count], BotSkill.For(difficulty));

            int fell = 0;
            for (int i = 0; i < 240 * World.TickRate && race.Phase != RacePhase.Finished; i++)
            {
                foreach (RaceCar car in race.Cars)
                {
                    if (!car.Finished) car.Input = AutoPilot.Drive(car, race.World);
                }

                race.Step();
                fell += race.Cars.Count(c => (c.State.Events & CarEvents.FellIn) != 0);
            }

            Assert.All(race.Cars, c => Assert.True(c.Finished, $"{id}: {c.Name} did not finish."));
            Assert.True(fell <= 6, $"{id}: bots fell in {fell} times.");
            falls.Add(fell);

            // A lap like the hand-made tracks' (they take the bots ~25–35 s).
            float winner = race.Cars.Min(c => c.FinishTime!.Value);
            Assert.InRange(winner / 2f, 15f, 45f);
        }

        // Hard bots ram on purpose, bridge or not.
        double allowed = difficulty == BotDifficulty.Hard ? 2.0 : 1.6;
        Assert.True(falls.Average() <= allowed, $"Bots fell in {falls.Average():F2} times per race on average: [{string.Join(",", falls)}].");
    }

    [Theory]
    [InlineData("L0-000000")]
    [InlineData("K0-000001")]
    [InlineData("L1-7KQ2MX")]
    [InlineData("K1-3GH8PA")]
    [InlineData("B1-3GH8PA")]
    public void A_track_sent_over_the_network_arrives_exactly(string text)
    {
        Assert.True(TrackCode.TryParse(text, out TrackCode? code));
        Track sent = TrackCatalog.Create(code.Value);
        var w = new ByteWriter();
        w.Begin(MessageType.RaceStart).WriteTrack(sent);
        var r = new ByteReader(w.Buffer[1..w.Length]);
        Track got = r.ReadTrack();

        Assert.Equal(Fingerprint(sent), Fingerprint(got));
        Assert.Equal(sent.Length, got.Length);
        Assert.Equal(sent.Points.ToArray(), got.Points.ToArray());
    }

    [Fact]
    public void Random_offline_races_change_track_at_the_rematch()
    {
        var session = new OfflineSession("Meg", new CarParams(), laps: 1, tracks: TrackSelection.RandomOf(TrackTheme.Playroom, new Random(3)));
        TrackCode first = session.Track.Code;
        Assert.NotEqual(first, session.NextTrack);
        int generation = session.RaceGeneration;

        for (int i = 0; i < 200 * World.TickRate && session.View.Phase != RacePhase.Finished; i++)
        {
            session.Tick(AutoPilot.Drive(session.LocalCar, session.World), resetCar: false);
        }

        Assert.Equal(RacePhase.Finished, session.View.Phase);
        TrackCode announced = session.NextTrack;
        session.RequestRematch();
        Assert.Equal(announced, session.Track.Code);
        Assert.NotEqual(first, session.Track.Code);
        Assert.NotEqual(generation, session.RaceGeneration);
        Assert.Equal(4, session.Cars.Count);
    }

    [Fact]
    public void The_analysis_finds_the_start_straight_and_open_floor_inside()
    {
        Track track = TrackGenerator.Generate(TrackTheme.Playroom, 4242);
        var analysis = TrackAnalysis.Of(track);
        Assert.NotNull(analysis.StraightAt(0f));
        Assert.NotEmpty(analysis.Corners);
        (Vector2 spot, float clearance) = analysis.OpenInfieldSpot();
        Assert.True(analysis.IsInside(spot));
        Assert.True(clearance > 12f, $"Only {clearance:F1} m of room for the podium.");
    }

    /// <summary>A short stable text hash of a track's control points and features.</summary>
    private static string Fingerprint(Track track)
    {
        var sb = new StringBuilder();
        void F(float v) => sb.Append(v.ToString("F2", CultureInfo.InvariantCulture)).Append(',');
        sb.Append(track.Code).Append('|');
        foreach (Vector2 p in track.ControlPoints!)
        {
            F(p.X);
            F(p.Y);
        }

        TrackFeatures f = track.Features;
        foreach (ItemBoxRow r in f.ItemBoxRows) F(r.Distance);
        foreach (BoostPad p in f.BoostPads) { F(p.Distance); F(p.MinLateral); }
        foreach (Ramp p in f.Ramps) { F(p.Distance); F(p.MinLateral); }
        foreach (Narrowing p in f.Narrowings) { F(p.Start); F(p.End); F(p.GapCenter); }
        foreach (Bridge p in f.Bridges) { F(p.Start); F(p.End); }
        foreach (SurfacePatch p in f.Surfaces) { sb.Append((int)p.Kind); F(p.Distance); F(p.Length); F(p.MinLateral); }
        foreach (TrackRange p in f.BallRanges) { F(p.Start); F(p.End); }
        if (f.Crossing is { } c) F(c.Distance);

        uint hash = 2166136261;
        foreach (char ch in sb.ToString()) hash = (hash ^ ch) * 16777619;
        return hash.ToString("X8");
    }
}
