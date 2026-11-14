using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>The simulation is a 2D plane (X, Y-down); Godot is 3D with Y up. Sim Y maps to Godot Z.</summary>
public static class Convert
{
    public static Vector3 ToGodot(this SVector2 v, float height = 0f) => new(v.X, height, v.Y);

    /// <summary>Car models face +X, so a sim heading becomes a negative rotation around Y.</summary>
    public static float HeadingToYaw(float heading) => -heading;
}
