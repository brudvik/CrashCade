namespace CrashCade.Sim;

public enum LapEvent
{
    None,
    StartLineCrossed,
    LapCompleted,
}

/// <summary>
/// Turns track distance into continuous race distance. Because it only accumulates small steps along the
/// centreline, driving backwards over the line and forwards again never counts as a lap.
/// Race distance is also what ranks cars in a race.
/// </summary>
public sealed class LapTracker
{
    private readonly float _trackLength;
    private float _lastDistance;
    private bool _crossedStart;

    public LapTracker(float trackLength, float startDistance)
    {
        _trackLength = trackLength;
        _lastDistance = startDistance;

        // A car on the grid sits just behind the line, i.e. near the end of the lap.
        RaceDistance = startDistance > trackLength / 2f ? startDistance - trackLength : startDistance;
        _crossedStart = RaceDistance >= 0f;
    }

    public float RaceDistance { get; private set; }
    public int LapsCompleted { get; private set; }

    public LapEvent Update(float trackDistance)
    {
        float delta = trackDistance - _lastDistance;
        if (delta < -_trackLength / 2f) delta += _trackLength;
        else if (delta > _trackLength / 2f) delta -= _trackLength;

        _lastDistance = trackDistance;
        float before = RaceDistance;
        RaceDistance += delta;

        if (!_crossedStart && before < 0f && RaceDistance >= 0f)
        {
            _crossedStart = true;
            return LapEvent.StartLineCrossed;
        }

        int laps = (int)MathF.Floor(RaceDistance / _trackLength);
        if (laps > LapsCompleted)
        {
            LapsCompleted = laps;
            return LapEvent.LapCompleted;
        }

        return LapEvent.None;
    }
}
