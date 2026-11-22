using CrashCade.Net;
using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Keeps one <see cref="CarVisual"/> per car in the current session and moves them every frame. Also drives
/// what reacts to the cars: comic shouts on impacts, skid marks, cheering spectators, and the podium.
/// </summary>
public partial class RaceVisuals : Node3D
{
    private readonly List<CarVisual> _visuals = [];
    private readonly List<bool> _sunk = [];
    private readonly List<bool> _bubbled = [];
    private IRaceSession? _session;
    private int _generation = -1;
    private Effects _effects = null!;
    private SkidMarks _skids = null!;
    private Playroom _playroom = null!;

    /// <summary>Any car took a knock (position, strength, kind). Used for sound.</summary>
    public event Action<Vector3, float, HitKind>? Impact;

    /// <summary>A car started boosting. Used for sound and camera.</summary>
    public event Action<CarVisual>? BoostStarted;

    /// <summary>A car fell into the food (where). Used for sound.</summary>
    public event Action<Vector3>? Splashed;

    /// <summary>A car's soap bubble burst here.</summary>
    public event Action<Vector3>? BubblePopped;

    public IReadOnlyList<CarVisual> Visuals => _visuals;

    /// <summary>On the results screen: no comic shouts, impact sounds or boost cues from cars still rolling around.</summary>
    public bool Quiet { get; set; }

    public void Setup(Effects effects, SkidMarks skids, Playroom playroom)
    {
        _effects = effects;
        _skids = skids;
        _playroom = playroom;
    }

    /// <summary>The scenery was rebuilt for another track.</summary>
    public void SetPlayroom(Playroom playroom) => _playroom = playroom;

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
            visual.Build(Palette.Car(car.Look.Color), car.Name, car.Look.Hat);
            visual.Impact += (position, strength, kind) =>
            {
                if (Quiet) return;
                _effects.Shout(position, strength, kind);
                Impact?.Invoke(position, strength, kind);
            };
            visual.BoostStarted += v =>
            {
                if (!Quiet) BoostStarted?.Invoke(v);
            };
            AddChild(visual);
            _visuals.Add(visual);
            _sunk.Add(false);
            _bubbled.Add(false);
        }

        return true;
    }

    /// <summary>Moves every car. When <paramref name="podium"/> is set, the top three stand on the podium instead.</summary>
    public void UpdateCars(IRaceSession session, float alpha, float delta, IReadOnlyList<RaceStanding>? podium)
    {
        IReadOnlyList<RaceCar> cars = session.Cars;
        for (int i = 0; i < cars.Count && i < _visuals.Count; i++)
        {
            RaceCar car = cars[i];
            CarVisual visual = _visuals[i];

            visual.SetRottenEgg(car.RottenEgg && podium == null);
            int place = podium?.FirstOrDefault(s => s.Car == car)?.Position ?? 0;
            if (podium != null && place is >= 1 and <= 3)
            {
                visual.ShowAt(Playroom.PodiumSpot(place), -Mathf.Pi / 2f, celebrate: true, delta);
                continue;
            }

            CarState state = session.GetRenderState(car, alpha);
            visual.UpdateFrom(state, car.Input.Steer, car.Params, delta);
            bool sunk = state.Height < -0.1f;
            if (sunk && !_sunk[i] && !Quiet)
            {
                Vector3 at = state.Position.ToGodot(0.4f);
                _effects.Splash(at);
                Splashed?.Invoke(at);
            }

            _sunk[i] = sunk;

            // Bubbles burst on a hit or when they run out; remote cars only show the flag, so watch for it going.
            bool bubble = state.BubbleTime > 0f;
            if (!bubble && _bubbled[i] && !Quiet)
            {
                Vector3 at = visual.Position + new Vector3(0, 0.9f, 0);
                _effects.BubblePop(at);
                BubblePopped?.Invoke(at);
            }

            _bubbled[i] = bubble;
            // Marks go on the road the car is on (an overpass is above the floor), not where a hop or jump has lifted it.
            Vector3 leftWheel = visual.ToGlobal(new Vector3(-0.92f, 0, 0.8f)) with { Y = state.Ground };
            Vector3 rightWheel = visual.ToGlobal(new Vector3(-0.92f, 0, -0.8f)) with { Y = state.Ground };
            _skids.Track(visual, leftWheel, rightWheel, visual.Skidding && !sunk && state.Height < 0.3f);
            _playroom.CheerNear(visual.Position, visual.Speed);
        }
    }

    public Vector3 PositionOf(RaceCar car) => car.Id < _visuals.Count ? _visuals[car.Id].Position : Vector3.Zero;

    public CarVisual? VisualOf(RaceCar car) => car.Id < _visuals.Count ? _visuals[car.Id] : null;

    public void Clear()
    {
        foreach (CarVisual visual in _visuals) visual.QueueFree();
        _visuals.Clear();
        _sunk.Clear();
        _bubbled.Clear();
        _skids?.Clear();
        _session = null;
        _generation = -1;
    }
}
