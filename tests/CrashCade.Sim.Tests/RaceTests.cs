using System.Numerics;

namespace CrashCade.Sim.Tests;

public class RaceTests
{
    private static Race BotRace(int cars, int laps)
    {
        var race = new Race(TrackLayouts.Toybox(), new RaceSettings { Laps = laps, CountdownSeconds = 1f, FinishGraceSeconds = 10f });
        var p = new CarParams();
        for (int i = 0; i < cars; i++)
        {
            race.AddCar($"Bot {i}", p, isBot: true, new BotProfile(i % 2 == 0 ? -3f : 3f, 1f - i * 0.04f, 10f, 1.5f));
        }

        return race;
    }

    private static void DriveBots(Race race)
    {
        foreach (RaceCar car in race.Cars)
        {
            car.Input = AutoPilot.Drive(car.State, race.World.Track, car.TrackHint, car.Bot);
        }

        race.Step();
    }

    [Fact]
    public void Cars_are_frozen_during_the_countdown()
    {
        Race race = BotRace(2, 1);
        Vector2 start = race.Cars[0].State.Position;

        for (int i = 0; i < World.TickRate / 2; i++) DriveBots(race);

        Assert.Equal(RacePhase.Countdown, race.Phase);
        Assert.Equal(start, race.Cars[0].State.Position);
    }

    [Fact]
    public void Countdown_turns_into_racing()
    {
        Race race = BotRace(2, 1);
        for (int i = 0; i < World.TickRate * 1.5f; i++) DriveBots(race);

        Assert.Equal(RacePhase.Racing, race.Phase);
        Assert.True(race.RaceTime > 0.4f);
    }

    [Fact]
    public void Four_bots_finish_a_one_lap_race_with_ordered_results()
    {
        Race race = BotRace(4, 1);
        for (int i = 0; i < World.TickRate * 120 && race.Phase != RacePhase.Finished; i++) DriveBots(race);

        Assert.Equal(RacePhase.Finished, race.Phase);

        IReadOnlyList<RaceStanding> standings = race.Standings();
        Assert.Equal([1, 2, 3, 4], standings.Select(s => s.Position));
        Assert.All(standings, s => Assert.NotNull(s.FinishTime));

        float[] times = standings.Select(s => s.FinishTime!.Value).ToArray();
        Assert.Equal(times.OrderBy(t => t), times);
    }

    [Fact]
    public void Race_is_called_after_the_grace_period_even_if_someone_is_stuck()
    {
        Race race = BotRace(2, 1);
        RaceCar stuck = race.Cars[1];

        for (int i = 0; i < World.TickRate * 120 && race.Phase != RacePhase.Finished; i++)
        {
            race.Cars[0].Input = AutoPilot.Drive(race.Cars[0].State, race.World.Track, race.Cars[0].TrackHint);
            stuck.Input = default;
            race.Step();
        }

        Assert.Equal(RacePhase.Finished, race.Phase);
        IReadOnlyList<RaceStanding> standings = race.Standings();
        Assert.Same(race.Cars[0], standings[0].Car);
        Assert.Null(standings[1].FinishTime);
    }

    [Fact]
    public void Restart_puts_everyone_back_on_the_grid_with_no_progress()
    {
        Race race = BotRace(2, 1);
        for (int i = 0; i < World.TickRate * 120 && race.Phase != RacePhase.Finished; i++) DriveBots(race);

        race.Restart();

        Assert.Equal(RacePhase.Countdown, race.Phase);
        Assert.Equal(0f, race.RaceTime);
        foreach (RaceCar car in race.Cars)
        {
            Assert.False(car.Finished);
            Assert.Equal(0, car.Laps.LapsCompleted);
            Assert.Equal(race.World.Track.GridSlot(car.Id).Position, car.State.Position);
        }
    }
}
