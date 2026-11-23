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

    [Tunable(0, 3, "Boost", "Lagret boost: lengde (s)")] public float BoostChargeTime = 0.8f;
    [Tunable(0, 30, "Boost", "Ekstra toppfart")] public float BoostExtraSpeed = 10f;
    [Tunable(0, 150, "Boost", "Boost-akselerasjon")] public float BoostAcceleration = 60f;

    [Tunable(0, 1, "Kollisjon", "Sprett mot vegg")] public float WallBounce = 0.35f;
    [Tunable(0, 1, "Kollisjon", "Fartstap mot vegg")] public float WallFriction = 0.25f;
    [Tunable(0, 1, "Kollisjon", "Sprett mot bil")] public float CarBounce = 0.6f;
    [Tunable(0.5f, 3, "Kollisjon", "Kollisjonsradius")] public float Radius = 1.25f;
    [Tunable(5, 30, "Kollisjon", "Fart for vegg-smell")] public float WallSlamSpeed = 13f;
    [Tunable(0, 1, "Kollisjon", "Fart igjen etter vegg-smell")] public float WallSlamKeep = 0.3f;

    [Tunable(0.3f, 3, "Dulting", "Vekt (bilklasse)")] public float Mass = 1f;
    [Tunable(0, 3, "Dulting", "Ekstra vekt ved boost")] public float BoostMassBonus = 1f;
    [Tunable(0, 0.5f, "Dulting", "Fartstap ved streif")] public float GlanceSpeedLoss = 0.05f;
    [Tunable(0, 0.9f, "Dulting", "Fartstap ved rett treff")] public float DirectSpeedLoss = 0.3f;
    [Tunable(0, 0.9f, "Dulting", "Fartstap front mot front")] public float HeadOnSpeedLoss = 0.5f;
    [Tunable(0, 1.5f, "Dulting", "Maks skrens etter dult (s)")] public float BumpSkidTime = 0.5f;
    [Tunable(0, 0.2f, "Dulting", "Skrens per m/s treff")] public float BumpSkidPerSpeed = 0.045f;
    [Tunable(0, 1, "Dulting", "Vridning ved dult")] public float BumpYawKick = 0.3f;
    [Tunable(2, 30, "Dulting", "Treff-fart for spinn i siden")] public float SpinImpactSpeed = 11f;
    [Tunable(1, 20, "Dulting", "Sidefart for PIT")] public float PitMinSpeed = 5f;
    [Tunable(0.2f, 2.5f, "Dulting", "Spinn-lengde (s)")] public float SpinDuration = 0.85f;
    [Tunable(2, 20, "Dulting", "Spinn-fart (rad/s)")] public float SpinRate = 9f;
    [Tunable(0.2f, 6, "Dulting", "Grep under spinn")] public float SpinGrip = 1.2f;
    [Tunable(0, 3, "Dulting", "Beskyttelse etter spinn (s)")] public float ProtectionTime = 1.2f;
    [Tunable(0, 2, "Dulting", "Svimmel etter smell (s)")] public float DizzyTime = 0.9f;

    [Tunable(0, 0.5f, "Innhenting", "Maks medvind (andel)")] public float CatchUpMaxBonus = 0.32f;
    [Tunable(10, 300, "Innhenting", "Avstand for full medvind (m)")] public float CatchUpFullGap = 70f;
    [Tunable(0, 0.2f, "Innhenting", "Grunn-medvind for alle bak lederen")] public float CatchUpMinBonus = 0.04f;
    [Tunable(0, 0.3f, "Innhenting", "Maks motvind for leder (andel)")] public float LeaderHeadwindMax = 0.10f;
    [Tunable(30, 400, "Innhenting", "Forsprang for full motvind (m)")] public float LeaderHeadwindLead = 80f;
    [Tunable(0, 1, "Innhenting", "Andel medvind for sikker turbo")] public float TurboGuaranteeShare = 0.75f;
    [Tunable(0.2f, 4, "Innhenting", "Tid i slipstrøm til boost (s)")] public float SlipstreamTime = 1.3f;
    [Tunable(5, 30, "Innhenting", "Slipstrøm-rekkevidde (m)")] public float SlipstreamRange = 16f;

    [Tunable(0, 3, "Bane", "Boostfelt (s)")] public float PadBoostTime = 1.0f;
    [Tunable(0, 1, "Bane", "Hopp per m/s")] public float JumpSpeedFactor = 0.32f;
    [Tunable(5, 80, "Bane", "Tyngdekraft")] public float Gravity = 32f;
    [Tunable(0, 1, "Bane", "Styring i lufta")] public float AirSteer = 0.45f;
    [Tunable(0.3f, 4, "Bane", "Plask: tid i maten (s)")] public float FallDuration = 1.3f;
    [Tunable(0, 6, "Bane", "Sirup: brems per sekund")] public float SyrupDrag = 2.2f;
    [Tunable(0, 1, "Bane", "Sirup: toppfart (andel)")] public float SyrupMaxSpeed = 0.45f;
    [Tunable(0, 6, "Bane", "Rivjern: brems per sekund")] public float GraterDrag = 1.6f;
    [Tunable(0, 1, "Bane", "Rivjern: toppfart (andel)")] public float GraterMaxSpeed = 0.62f;

    [Tunable(0, 4, "Gjenstander", "Turbo (s)")] public float TurboTime = 1.8f;
    [Tunable(2, 20, "Gjenstander", "Fjærsprett-fart opp")] public float SpringJumpSpeed = 11f;
    [Tunable(2, 30, "Gjenstander", "Klinkekuler varer (s)")] public float MarbleLifetime = 10f;
    [Tunable(0.5f, 5, "Gjenstander", "Klinkekuler radius (m)")] public float MarbleRadius = 2.2f;
    [Tunable(2, 30, "Gjenstander", "Såpeboble varer (s)")] public float BubbleTime = 10f;
    [Tunable(2, 30, "Gjenstander", "Smørklatt varer (s)")] public float ButterLifetime = 12f;
    [Tunable(0.5f, 5, "Gjenstander", "Smørklatt radius (m)")] public float ButterRadius = 1.9f;
    [Tunable(5, 60, "Gjenstander", "Falsk gave varer (s)")] public float FakeBoxLifetime = 30f;
    [Tunable(0, 60, "Bane", "Sluk: sug inn")] public float DrainPull = 18f;
    [Tunable(0, 60, "Bane", "Sluk: virvel rundt")] public float DrainSwirl = 14f;
    [Tunable(0, 6, "Bane", "Dusj: brems per sekund")] public float ShowerDrag = 1.4f;
    [Tunable(0, 1, "Bane", "Dusj: toppfart (andel)")] public float ShowerMaxSpeed = 0.72f;
    [Tunable(2, 60, "Bane", "Sandslott bygges opp igjen (s)")] public float CastleRebuild = 15f;
    [Tunable(0.2f, 1, "Bane", "Sandslott: fart igjen")] public float CastleKeep = 0.7f;
    [Tunable(0.1f, 1, "Bane", "Vannkanal: fart igjen")] public float ChannelKeep = 0.5f;
    [Tunable(0, 1, "Bane", "Sandhaug: toppfart (andel)")] public float DeepSandMaxSpeed = 0.45f;
    [Tunable(0, 8, "Bane", "Sandhaug: brems per sekund")] public float DeepSandDrag = 3f;
    [Tunable(0, 120, "Bane", "Tunnel: rund vegg skyver")] public float TunnelWallPush = 45f;
    [Tunable(5, 60, "Gjenstander", "Sandbøtte-slott varer (s)")] public float BucketCastleLifetime = 30f;
    [Tunable(2, 30, "Bane", "Eggeplomme varer (s)")] public float YolkLifetime = 14f;
    [Tunable(0.5f, 5, "Bane", "Eggeplomme radius (m)")] public float YolkRadius = 2.4f;
    [Tunable(0.3f, 3, "Gjenstander", "Smørklatt: skli (s)")] public float ButterSlideTime = 1.1f;
    [Tunable(10, 80, "Gjenstander", "Gummiball fart (m/s)")] public float BouncerSpeed = 44f;
    [Tunable(1, 8, "Gjenstander", "Gummiball varer (s)")] public float BouncerLifetime = 3.5f;
    [Tunable(0, 4, "Gjenstander", "Ny gave etter (s)")] public float ItemBoxRespawn = 2.5f;
    [Tunable(0.5f, 8, "Gjenstander", "Magnet varer (s)")] public float MagnetTime = 3f;
    [Tunable(10, 120, "Gjenstander", "Magnet rekkevidde (m)")] public float MagnetRange = 60f;
    [Tunable(0, 60, "Gjenstander", "Magnet trekkraft")] public float MagnetPull = 14f;
    [Tunable(0, 0.5f, "Gjenstander", "Magnet ekstra fart (andel)")] public float MagnetSpeedBonus = 0.18f;
    [Tunable(0.5f, 10, "Gjenstander", "Blekk varer (s)")] public float InkTime = 4f;
    [Tunable(0.5f, 12, "Gjenstander", "Krympet varer (s)")] public float ShrinkTime = 5f;
    [Tunable(0.3f, 1, "Gjenstander", "Krympet toppfart (andel)")] public float ShrinkSpeed = 0.85f;
    [Tunable(0.1f, 1, "Gjenstander", "Krympet vekt (andel)")] public float ShrinkMass = 0.4f;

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
