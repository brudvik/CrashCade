namespace CrashCade.Sim;

/// <summary>
/// The car classes: each is the host's car (<see cref="CarParams"/>, with its catch-up and tuning) with a few values
/// scaled. They are balanced to give about the same lap times (<c>CarClassTests</c>); what differs is the feel.
/// Every game in a race works out the same params from each car's <see cref="CarLook.Class"/>.
/// </summary>
public static class CarClasses
{
    /// <summary>
    /// The params a car of this class drives with. Allround gets <paramref name="shared"/> itself (so the tuning panel
    /// still changes the car live); the others get a scaled copy.
    /// </summary>
    public static CarParams Apply(CarParams shared, CarClass carClass)
    {
        if (carClass == CarClass.Allround) return shared;
        CarParams p = shared.Clone();
        switch (carClass)
        {
            case CarClass.Light:
                p.Acceleration *= 1.3f;
                p.TurnRate *= 1.1f;
                p.Grip *= 1.08f;
                p.MaxSpeed *= 0.985f;
                p.Mass *= 0.75f;
                p.BumpSkidTime *= 1.15f;
                break;
            case CarClass.Bully:
                p.Mass *= 1.45f;
                p.Acceleration *= 0.82f;
                p.TurnRate *= 0.93f;
                p.MaxSpeed *= 1.015f;
                p.BumpSkidTime *= 0.7f;
                break;
            case CarClass.Drifter:
                p.Grip *= 0.88f;
                p.DriftGrip *= 1.2f;
                p.DriftTier1Time *= 0.75f;
                p.DriftTier2Time *= 0.75f;
                p.BoostChargeTime *= 1.1f;
                p.MaxSpeed *= 1.0f;
                break;
        }

        return p;
    }

    /// <summary>How the class compares with Allround, 1–5 per trait, for the garage cards: speed, acceleration, turning, weight, drift.</summary>
    public static (int Speed, int Acceleration, int Turning, int Weight, int Drift) Ratings(CarClass carClass) => carClass switch
    {
        CarClass.Light => (2, 5, 4, 1, 3),
        CarClass.Bully => (4, 2, 2, 5, 2),
        CarClass.Drifter => (3, 3, 3, 3, 5),
        _ => (3, 3, 3, 3, 3),
    };
}
