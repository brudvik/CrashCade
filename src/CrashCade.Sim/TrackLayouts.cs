using System.Numerics;

namespace CrashCade.Sim;

public static class TrackLayouts
{
    /// <summary>
    /// The first test circuit: a long start straight, a hairpin, a chicane and a fast sweeper.
    /// Coordinates in metres, X right and Y down the screen; driven clockwise.
    /// Keep every curve radius well above the distance out to the rails (half width + rail, ~9 m), or the
    /// inner edge of the track mesh folds into a spike. The tightest curve here is ~15 m.
    /// </summary>
    public static Track Toybox() => Track.FromControlPoints(
        [
            new(0, -72),
            new(60, -70),
            new(95, -50),
            new(105, -15),
            new(85, 9),
            new(62, 20),
            new(52, 37),
            new(57, 59),
            new(69, 75),
            new(70, 92),
            new(58, 106),
            new(20, 110),
            new(-20, 95),
            new(-47, 68),
            new(-79, 65),
            new(-105, 45),
            new(-100, 0),
            new(-95, -45),
            new(-60, -70),
        ],
        width: 16f);
}
