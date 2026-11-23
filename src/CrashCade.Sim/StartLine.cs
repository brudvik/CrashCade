namespace CrashCade.Sim;

/// <summary>
/// The rocket start: put your foot down right as the lights go green (from <see cref="EarlyWindow"/> before "GO"
/// to <see cref="LateWindow"/> after) and the car leaps off with a boost. Holding the throttle through the
/// countdown gets nothing (the car only revs). Bots get one now and then, more often the harder they are.
/// Runs for the cars a game simulates itself (offline: all; online: the own car here, bots on the host).
/// </summary>
public static class StartLine
{
    public const float EarlyWindow = 0.15f;
    public const float LateWindow = 0.3f;
    public const float RocketBoostTime = 0.9f;

    /// <param name="raw">The driver's input before the countdown blanks it.</param>
    /// <param name="timeToGo">Seconds until "GO" (positive in the countdown), minus the race time after it.</param>
    public static void Track(RaceCar car, CarInput raw, float timeToGo, int seed)
    {
        if (car.StartDecided || !car.Simulated) return;
        bool down = raw.Throttle > 0.5f;
        if (down && !car.StartThrottleDown) car.StartPressAt = timeToGo;
        if (!down) car.StartPressAt = null;
        car.StartThrottleDown = down;
        if (timeToGo > 0f) return;

        bool rocket;
        if (car.IsBot)
        {
            float chance = Math.Clamp((car.Skill.SpeedScale - 0.77f) * 2.2f, 0.05f, 0.7f);
            rocket = new Random(seed ^ (car.Id * 7919 + 17)).NextDouble() < chance;
        }
        else if (car.StartPressAt is { } at && at <= EarlyWindow && at >= -LateWindow)
        {
            rocket = true;
        }
        else if (timeToGo > -LateWindow)
        {
            // Still time to hit it.
            return;
        }
        else
        {
            rocket = false;
        }

        car.StartDecided = true;
        car.RocketDue = rocket;
    }
}
