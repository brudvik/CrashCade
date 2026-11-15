using System.Numerics;

namespace CrashCade.Sim;

/// <summary>The tracks there are. The number is sent over the network, so only add to the end.</summary>
public enum TrackId : byte
{
    /// <summary>"Lekerommet": the road mat on the playroom floor.</summary>
    Toybox,

    /// <summary>"Kjøkkenet": on the kitchen floor, with a bridge over a dish of spaghetti.</summary>
    Kitchen,
}

public static class TrackLayouts
{
    public static readonly TrackId[] All = [TrackId.Toybox, TrackId.Kitchen];

    public static Track Create(TrackId id) => id switch
    {
        TrackId.Kitchen => Kitchen(),
        _ => Toybox(),
    };

    /// <summary>The world a classic track is set in.</summary>
    public static TrackTheme ThemeOf(TrackId id) => id == TrackId.Kitchen ? TrackTheme.Kitchen : TrackTheme.Playroom;

    /// <summary>A valid track id from a byte off the network (unknown numbers fall back to the first track).</summary>
    public static TrackId FromByte(byte value) => value < All.Length ? (TrackId)value : TrackId.Toybox;

    /// <summary>
    /// The first test circuit: a long start straight, a hairpin, a chicane and a fast sweeper.
    /// Coordinates in metres, X right and Y down the screen; driven clockwise.
    /// Keep every curve radius well above the distance out to the rails (half width + rail, ~9 m), or the
    /// inner edge of the track mesh folds into a spike. The tightest curve here is ~15 m.
    /// </summary>
    public static Track Toybox()
    {
        Track track = ToyboxCircuit();
        track.Code = TrackCode.Classic(TrackId.Toybox);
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

    /// <summary>
    /// "Kjøkkenet": a long top straight, a fast right-hander onto the bridge straight down the right side, a
    /// chicane along the bottom and a twisty climb up the left side. Driven clockwise.
    /// </summary>
    public static Track Kitchen()
    {
        Track track = KitchenCircuit();
        track.Code = TrackCode.Classic(TrackId.Kitchen);
        track.Features = new TrackFeatures
        {
            ItemBoxRows =
            [
                new ItemBoxRow(30f, [-5.4f, -1.8f, 1.8f, 5.4f]),
                new ItemBoxRow(452f, [-5.4f, -1.8f, 1.8f, 5.4f]),
            ],
            BoostPads =
            [
                // Start straight, right-hand lane.
                new BoostPad(70f, 7f, 1.5f, 6.5f),
                // Lined up with the bridge: brave drivers cross it at full speed.
                new BoostPad(158f, 7f, -2.5f, 2.5f),
            ],
            // Down the right side, over the spaghetti dish. No rails: off the edge and you're in the sauce.
            Bridges = [new Bridge(184f, 232f, 0f, 6.5f)],
            Surfaces =
            [
                // Butter on the inside of the corner after the bridge: the short way round is slippery.
                new SurfacePatch(SurfaceKind.Butter, 262f, 18f, 0.5f, 8f),
                // More butter just past the cutting board: jump it and you sail over.
                new SurfacePatch(SurfaceKind.Butter, 333f, 12f, 0f, 8f),
                // Syrup on the outside of the chicane exit and on the inside up the left side.
                new SurfacePatch(SurfaceKind.Syrup, 393f, 14f, -8f, -1.5f),
                new SurfacePatch(SurfaceKind.Syrup, 640f, 14f, 1.5f, 8f),
                new SurfacePatch(SurfaceKind.Butter, 505f, 14f, -1f, 8f),
                // Two cheese graters on the left straight: the clean line between them is one car wide, and
                // missing it rattles you and slows you down instead of stopping you dead.
                new SurfacePatch(SurfaceKind.Grater, 594f, 16f, -8f, -1.6f),
                new SurfacePatch(SurfaceKind.Grater, 594f, 16f, 3.6f, 8f),
            ],
            Ramps =
            [
                // A cutting board on the right-hand lane of the bottom straight.
                new Ramp(328f, 3f, 1f, 7f),
            ],
            // A rolling orange instead of the beach ball.
            BallRanges =
            [
                new TrackRange(60f, 100f),
                new TrackRange(296f, 318f),
                new TrackRange(440f, 470f),
                new TrackRange(538f, 560f),
                new TrackRange(698f, 715f),
            ],
        };
        return track;
    }

    private static Track KitchenCircuit() => Track.FromControlPoints(
        [
            new(-30, -85),
            new(40, -85),
            new(85, -72),
            new(105, -40),
            new(108, 0),
            new(108, 40),
            new(98, 75),
            new(65, 92),
            new(30, 82),
            new(5, 65),
            new(-22, 72),
            new(-45, 95),
            new(-80, 98),
            new(-108, 75),
            new(-110, 40),
            new(-90, 20),
            new(-62, 10),
            new(-48, -14),
            new(-62, -48),
            new(-55, -76),
        ],
        width: 16f);
}
