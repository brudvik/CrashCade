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
    public static Track Toybox()
    {
        Track track = ToyboxCircuit();
        track.Features = new TrackFeatures
        {
            ItemBoxRows =
            [
                new ItemBoxRow(28f, [-5.4f, -1.8f, 1.8f, 5.4f]),
                new ItemBoxRow(300f, [-5.4f, -1.8f, 1.8f, 5.4f]),
            ],
            BoostPads =
            [
                // Bottom straight: on the right-hand lane, lined up with the ramp's edge.
                new BoostPad(318f, 7f, 1.5f, 6.5f),
                // Out of the long right-hander onto the top straight: on the inside line.
                new BoostPad(598f, 7f, 1.5f, 6.5f),
            ],
            Ramps =
            [
                new Ramp(345f, 3f, -1f, 7f),
            ],
            Narrowings =
            [
                // The left straight pinches down to one car's width, just off centre.
                new Narrowing(518f, 534f, -1f, 4.8f, 8f),
            ],
            // Before the start straight, clear of the spectator stands.
            Crossing = new RailCrossing(626f, 2.2f),
            BallRanges =
            [
                new TrackRange(55f, 100f),
                new TrackRange(150f, 175f),
                new TrackRange(305f, 335f),
                new TrackRange(425f, 460f),
                new TrackRange(565f, 595f),
            ],
        };
        return track;
    }

    private static Track ToyboxCircuit() => Track.FromControlPoints(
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
