using System.Numerics;

namespace CrashCade.Sim;

public static class TrackLayouts
{
    /// <summary>
    /// The first test circuit: a long start straight, a hairpin, a chicane and a fast sweeper.
    /// Coordinates in metres, X right and Y down the screen; driven clockwise.
    /// </summary>
    public static Track Toybox() => Track.FromControlPoints(
        [
            new(0, -72),
            new(60, -70),
            new(95, -50),
            new(105, -15),
            new(85, 10),
            new(55, 15),
            new(40, 35),
            new(55, 60),
            new(90, 70),
            new(95, 95),
            new(70, 112),
            new(20, 110),
            new(-20, 95),
            new(-45, 60),
            new(-80, 70),
            new(-105, 45),
            new(-100, 0),
            new(-95, -45),
            new(-60, -70),
        ],
        width: 16f);
}
