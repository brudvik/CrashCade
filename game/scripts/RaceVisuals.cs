using CrashCade.Net;
using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>Keeps one <see cref="CarVisual"/> per car in the current session and moves them every frame.</summary>
public partial class RaceVisuals : Node3D
{
    private readonly List<CarVisual> _visuals = [];
    private IRaceSession? _session;
    private int _generation = -1;

    /// <summary>Rebuilds the car models when the session or its set of cars changed. Returns true if it did.</summary>
    public bool Sync(IRaceSession session)
    {
        if (session == _session && session.RaceGeneration == _generation) return false;

        Clear();
        _session = session;
        _generation = session.RaceGeneration;
        foreach (RaceCar car in session.Cars)
        {
            var visual = new CarVisual { Name = $"Car{car.Id}" };
            visual.Build(Palette.Car(session.ColorIndexOf(car)), car.Name);
            AddChild(visual);
            _visuals.Add(visual);
        }

        return true;
    }

    public void UpdateCars(IRaceSession session, float alpha, float delta)
    {
        IReadOnlyList<RaceCar> cars = session.Cars;
        for (int i = 0; i < cars.Count && i < _visuals.Count; i++)
        {
            RaceCar car = cars[i];
            _visuals[i].UpdateFrom(session.GetRenderState(car, alpha), car.Input.Steer, car.Params, delta);
        }
    }

    public Vector3 PositionOf(RaceCar car) => car.Id < _visuals.Count ? _visuals[car.Id].Position : Vector3.Zero;

    public void Clear()
    {
        foreach (CarVisual visual in _visuals) visual.QueueFree();
        _visuals.Clear();
        _session = null;
        _generation = -1;
    }
}
