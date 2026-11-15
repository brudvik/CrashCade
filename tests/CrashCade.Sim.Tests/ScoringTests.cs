using CrashCade.Net;

namespace CrashCade.Sim.Tests;

public class ScoringTests
{
    [Fact]
    public void Style_points_are_capped_per_kind()
    {
        var sheet = new ScoreSheet();
        for (int i = 0; i < 10; i++) sheet.Add(ScoreKind.Jump, 1f);
        for (int i = 0; i < 10; i++) sheet.Add(ScoreKind.Spin, 1f);

        Assert.Equal(3, sheet.Points[(int)ScoreKind.Jump]);
        Assert.Equal(6, sheet.Points[(int)ScoreKind.Spin]);
    }

    [Fact]
    public void Points_earned_far_behind_count_less()
    {
        Assert.Equal(1f, ScoreRules.DistanceFactor(10f));
        Assert.Equal(0.5f, ScoreRules.DistanceFactor(400f));
        Assert.InRange(ScoreRules.DistanceFactor(90f), 0.7f, 0.8f);
    }

    [Fact]
    public void Not_finishing_halves_style_points_and_the_joker_doubles_everything()
    {
        var sheet = new ScoreSheet { Placement = 11 };
        sheet.Add(ScoreKind.Spin, 1f);
        sheet.Add(ScoreKind.Jump, 1f);
        Assert.Equal(14f, sheet.Total);

        sheet.Joker = true;
        Assert.Equal(28f, sheet.Total);

        var dnf = new ScoreSheet { DidNotFinish = true };
        dnf.Add(ScoreKind.Spin, 1f);
        dnf.Add(ScoreKind.Spin, 1f);
        Assert.Equal(2f, dnf.Total);
    }

    [Fact]
    public void Championship_adds_up_and_blocks_the_joker_for_two_races()
    {
        var series = new Championship(3);
        var used = new ScoreSheet { Placement = 11, Joker = true };
        var plain = new ScoreSheet { Placement = 8 };

        series.Record([(1, used), (2, plain)]);
        Assert.Equal(22f, series.TotalOf(1));
        Assert.False(series.JokerAllowed(1));
        Assert.True(series.JokerAllowed(2));

        series.Record([(1, new ScoreSheet()), (2, new ScoreSheet())]);
        Assert.False(series.JokerAllowed(1));
        series.Record([(1, new ScoreSheet()), (2, new ScoreSheet())]);
        Assert.True(series.JokerAllowed(1));
        Assert.True(series.Over);
    }

    [Fact]
    public void A_full_offline_championship_gives_points_and_a_champion()
    {
        var session = new OfflineSession("P", new CarParams(), laps: 1, seed: 5, difficulty: BotDifficulty.Normal, seriesLength: 2);
        for (int race = 1; race <= 2; race++)
        {
            Assert.Equal(race, session.Series.Race);
            for (int t = 0; t < 60 * 200 && session.View.Phase != RacePhase.Finished; t++)
            {
                RaceCar me = session.LocalCar;
                session.Tick(AutoPilot.Drive(me.State, session.Track, me.TrackHint), false);
            }

            Assert.Equal(RacePhase.Finished, session.View.Phase);
            Assert.Equal(race, session.Series.Race);
            Assert.All(session.Cars.Where(c => c.Finished), c => Assert.True(c.Score.Placement > 0));
            Assert.Contains(session.Cars, c => c.Score.Style > 0f);
            if (race == 1) session.RequestRematch();
        }

        Assert.True(session.Series.Over);
        Assert.True(session.Cars.Max(c => c.SeriesTotal) >= 20f);
    }
}
