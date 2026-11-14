using Godot;

namespace CrashCade.Game;

/// <summary>Car colours by index. The host hands out indices so every player sees the same colours.</summary>
public static class Palette
{
    private static readonly Color[] Cars =
    [
        new(1f, 0.35f, 0.21f),
        new(0.25f, 0.55f, 1f),
        new(0.3f, 0.85f, 0.35f),
        new(1f, 0.82f, 0.2f),
        new(0.7f, 0.4f, 0.95f),
        new(0.2f, 0.85f, 0.85f),
        new(1f, 0.45f, 0.7f),
        new(0.92f, 0.92f, 0.95f),
    ];

    public static Color Car(int index) => Cars[((index % Cars.Length) + Cars.Length) % Cars.Length];
}
