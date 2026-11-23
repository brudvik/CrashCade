namespace CrashCade.Sim.Tests;

/// <summary>The rocket start: throttle right on "GO" boosts, holding it through the countdown doesn't.</summary>
public class StartLineTests
{
    /// <summary>Runs a one-car race; the throttle goes down <paramref name="pressBeforeGo"/> seconds before "GO" (negative = after).</summary>
    private static (bool Rocket, float Boost) Start(float pressBeforeGo)
    {
        var race = new Race(TrackCatalog.Create(TrackCode.Classic(TrackId.Toybox)), new RaceSettings { Laps = 1, CountdownSeconds = 2f }, seed: 1);
        RaceCar car = race.AddCar("Me", new CarParams());
        bool rocket = false;
        float boost = 0f;
        for (int i = 0; i < 4 * World.TickRate; i++)
        {
            float toGo = race.Phase == RacePhase.Countdown ? race.CountdownRemaining : -race.RaceTime;
            car.Input = new CarInput(toGo <= pressBeforeGo ? 1f : 0f, 0f, 0f, false, false);
            race.Step();
            rocket |= (car.State.Events & CarEvents.RocketStart) != 0;
            boost = MathF.Max(boost, car.State.BoostTime);
        }

        return (rocket, boost);
    }

    [Theory]
    [InlineData(0.1f)]
    [InlineData(0.02f)]
    [InlineData(-0.2f)]
    public void Throttle_right_on_go_is_a_rocket_start(float press)
    {
        (bool rocket, float boost) = Start(press);
        Assert.True(rocket);
        Assert.True(boost >= StartLine.RocketBoostTime - 0.05f);
    }

    [Theory]
    [InlineData(1.5f)]
    [InlineData(0.4f)]
    [InlineData(-0.6f)]
    public void Too_early_or_too_late_is_a_normal_start(float press)
    {
        Assert.False(Start(press).Rocket);
    }

    [Fact]
    public void Hard_bots_rocket_off_more_often_than_easy_ones()
    {
        int Count(BotDifficulty difficulty)
        {
            int rockets = 0;
            for (int seed = 0; seed < 60; seed++)
            {
                var race = new Race(TrackCatalog.Create(TrackCode.Classic(TrackId.Toybox)), new RaceSettings { Laps = 1, CountdownSeconds = 0.5f }, seed);
                RaceCar bot = race.AddCar("Bot", new CarParams(), isBot: true, skill: BotSkill.For(difficulty));
                for (int i = 0; i < 2 * World.TickRate; i++)
                {
                    bot.Input = AutoPilot.Drive(bot, race.World);
                    race.Step();
                    if ((bot.State.Events & CarEvents.RocketStart) != 0) rockets++;
                }
            }

            return rockets;
        }

        int easy = Count(BotDifficulty.Easy);
        int hard = Count(BotDifficulty.Hard);
        Assert.True(hard > easy, $"hard {hard}, easy {easy}");
        Assert.InRange(easy, 1, 30);
    }
}
