using System.Reflection;

namespace CrashCade.Sim;

/// <summary>Marks a <see cref="CarParams"/> field as live-tunable, with slider range and display text.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class TunableAttribute(float min, float max, string group, string label) : Attribute
{
    public float Min { get; } = min;
    public float Max { get; } = max;
    public string Group { get; } = group;
    public string Label { get; } = label;
}

/// <summary>
/// Every number that shapes how a car drives. Units are metres, seconds and radians.
/// Fields are public and mutable so the in-game tuning panel can edit them live.
/// </summary>
public sealed class CarParams
{
    [Tunable(5, 60, "Fart", "Toppfart (m/s)")] public float MaxSpeed = 30f;
    [Tunable(5, 80, "Fart", "Akselerasjon")] public float Acceleration = 26f;
    [Tunable(5, 120, "Fart", "Bremsekraft")] public float BrakeDeceleration = 50f;
    [Tunable(1, 40, "Fart", "Rygge-akselerasjon")] public float ReverseAcceleration = 14f;
    [Tunable(1, 20, "Fart", "Maks ryggefart")] public float MaxReverseSpeed = 9f;
    [Tunable(0, 3, "Fart", "Rullemotstand")] public float RollingDrag = 0.6f;
    [Tunable(0.5f, 10, "Fart", "Overfart-demping")] public float OverspeedDamping = 3f;

    [Tunable(0.5f, 8, "Styring", "Svingrate (rad/s)")] public float TurnRate = 2.6f;
    [Tunable(1, 30, "Styring", "Fart for full sving")] public float FullTurnSpeed = 8f;
    [Tunable(0, 1, "Styring", "Svingtap ved toppfart")] public float HighSpeedTurnFalloff = 0.25f;
    [Tunable(1, 40, "Styring", "Grep")] public float Grip = 14f;

    [Tunable(0.1f, 10, "Drift", "Grep i drift")] public float DriftGrip = 3f;
    [Tunable(0, 40, "Drift", "Minstefart for drift")] public float DriftMinSpeed = 10f;
    [Tunable(0.5f, 3, "Drift", "Svingfaktor i drift")] public float DriftTurnMultiplier = 1.1f;
    [Tunable(0, 1, "Drift", "Drift-selvstyring")] public float DriftSteerBias = 0.55f;
    [Tunable(0, 40, "Drift", "Fartstap i drift")] public float DriftDeceleration = 6f;
    [Tunable(0.1f, 3, "Drift", "Tid til boost nivå 1")] public float DriftTier1Time = 0.7f;
    [Tunable(0.1f, 5, "Drift", "Tid til boost nivå 2")] public float DriftTier2Time = 1.6f;

    [Tunable(0, 3, "Boost", "Boost-lengde nivå 1")] public float BoostDurationTier1 = 0.6f;
    [Tunable(0, 3, "Boost", "Boost-lengde nivå 2")] public float BoostDurationTier2 = 1.2f;
    [Tunable(0, 30, "Boost", "Ekstra toppfart")] public float BoostExtraSpeed = 10f;
    [Tunable(0, 150, "Boost", "Boost-akselerasjon")] public float BoostAcceleration = 60f;

    [Tunable(0, 1, "Kollisjon", "Sprett mot vegg")] public float WallBounce = 0.35f;
    [Tunable(0, 1, "Kollisjon", "Fartstap mot vegg")] public float WallFriction = 0.25f;
    [Tunable(0, 1, "Kollisjon", "Sprett mot bil")] public float CarBounce = 0.6f;
    [Tunable(0.5f, 3, "Kollisjon", "Kollisjonsradius")] public float Radius = 1.25f;

    public CarParams Clone() => (CarParams)MemberwiseClone();

    /// <summary>Copies every value from <paramref name="other"/> while keeping this instance (cars hold a reference to it).</summary>
    public void CopyFrom(CarParams other)
    {
        foreach (FieldInfo field in typeof(CarParams).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            field.SetValue(this, field.GetValue(other));
        }
    }
}
