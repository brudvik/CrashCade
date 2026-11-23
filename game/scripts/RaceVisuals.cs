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

    /// <summary>Seconds since the results came up: drives the podium ceremony.</summary>
    public float PodiumTime { get; set; }

    /// <summary>A car landed on its podium step (place, where, the car).</summary>
    public event Action<int, Vector3, RaceCar>? PodiumLanded;

    /// <summary>The rotten egg hit the last car (where).</summary>
    public event Action<Vector3>? EggSplat;

    private readonly bool[] _landed = new bool[4];
    private Node3D? _egg;
    private bool _eggHit;

    // The ceremony: third hops up first, then second, then the winner; then the egg flies at the last car.
    private const float FirstHop = 0.5f;
    private const float HopGap = 0.8f;
    private const float HopTime = 0.55f;
    private const float EggAt = 3.2f;
    private const float EggFlight = 0.7f;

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
            visual.Build(Palette.Car(car.Look.Color), car.Name, car.Look.Hat, car.Look, car.Id + 1);
            // Lights on at night, and at dusk in the evening.
            visual.SetNight(session.World?.Light is Daylight.Night or Daylight.Evening);
            visual.EnginePitch = car.Look.Class switch
            {
                CarClass.Light => 1.22f,
                CarClass.Bully => 0.78f,
                CarClass.Drifter => 1.06f,
                _ => 1f,
            };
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
        if (podium == null)
        {
            // Racing: the next results start the ceremony from the beginning.
            _eggHit = false;
            Array.Clear(_landed);
            if (_egg != null) _egg.Visible = false;
        }

        for (int i = 0; i < cars.Count && i < _visuals.Count; i++)
        {
            RaceCar car = cars[i];
            CarVisual visual = _visuals[i];

            visual.SetRottenEgg(car.RottenEgg && podium == null);
            int place = podium?.FirstOrDefault(s => s.Car == car)?.Position ?? 0;
            if (podium != null && place is >= 1 and <= 3)
            {
                PodiumHop(visual, car, place, delta);
                continue;
            }

            // The last car (when not on the podium) waits beside it for the rotten egg.
            if (podium is { Count: >= 4 } && place == podium.Count)
            {
                visual.SetRottenEgg(_eggHit);
                visual.ShowAt(Playroom.PodiumCenter + new Vector3(-1.5f, 0f, 6.5f), -Mathf.Pi / 2f + 0.4f, celebrate: false, delta);
                ThrowEgg(visual.Position + new Vector3(0, 1.4f, 0), delta);
                continue;
            }

            CarState state = session.GetRenderState(car, alpha);
            visual.Revving = session.View?.Phase == RacePhase.Countdown && (car == session.LocalCar ? car.StartThrottleDown : Mathf.PosMod(Time.GetTicksMsec() / 1000f * 0.9f + car.Id * 0.37f, 1f) < 0.45f);
            if (session.World is { } world) visual.Surface = SurfaceUnder(world.Track, state);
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

    /// <summary>Third, second and first hop up onto their steps one after the other, from the floor in front.</summary>
    private void PodiumHop(CarVisual visual, RaceCar car, int place, float delta)
    {
        Vector3 spot = Playroom.PodiumSpot(place);
        var floor = new Vector3(spot.X, 0f, spot.Z + 6.5f);
        float t = (PodiumTime - (FirstHop + (3 - place) * HopGap)) / HopTime;
        if (t <= 0f)
        {
            visual.ShowAt(floor, -Mathf.Pi / 2f, celebrate: false, delta);
        }
        else if (t < 1f)
        {
            Vector3 at = floor.Lerp(spot, t) + Vector3.Up * Mathf.Sin(t * Mathf.Pi) * 3.5f;
            visual.ShowAt(at, -Mathf.Pi / 2f, celebrate: false, delta);
        }
        else
        {
            visual.ShowAt(spot, -Mathf.Pi / 2f, celebrate: true, delta);
            if (!_landed[place])
            {
                _landed[place] = true;
                if (!Quiet) PodiumLanded?.Invoke(place, spot, car);
            }
        }
    }

    /// <summary>The rotten egg arcs in from the side and splats on the last car, which then wears it.</summary>
    private void ThrowEgg(Vector3 target, float delta)
    {
        float t = (PodiumTime - EggAt) / EggFlight;
        if (t < 0f || _eggHit)
        {
            if (_egg != null) _egg.Visible = false;
            return;
        }

        if (_egg == null)
        {
            _egg = new Node3D();
            _egg.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.45f, Height = 1.1f },
                MaterialOverride = Toon.Material(new Color(0.85f, 0.88f, 0.6f), 0.6f),
            });
            AddChild(_egg);
        }

        Vector3 from = target + new Vector3(-16f, 2f, 9f);
        _egg.Visible = true;
        _egg.Position = from.Lerp(target, t) + Vector3.Up * Mathf.Sin(Mathf.Min(t, 1f) * Mathf.Pi) * 6f;
        _egg.Rotation = new Vector3(t * 9f, 0, t * 5f);
        if (t >= 1f)
        {
            _eggHit = true;
            _egg.Visible = false;
            if (!Quiet) EggSplat?.Invoke(target);
        }
    }

    /// <summary>What the car rolls on, from the track features where it is.</summary>
    private static RoadSound SurfaceUnder(Track track, in CarState s)
    {
        if (s.Height > 0.3f) return RoadSound.Road;
        TrackFeatures f = track.Features;
        if (f.TunnelAt(track, s.TrackDistance) != null) return RoadSound.Tunnel;
        if ((s.Events & CarEvents.DeepSand) != 0) return RoadSound.Sand;
        if (s.InChannel || (s.Events & CarEvents.Showered) != 0) return RoadSound.Water;
        switch (f.SurfaceAt(track, s.TrackDistance, s.Lateral))
        {
            case SurfaceKind.Butter or SurfaceKind.Soap:
                return RoadSound.Slick;
            case SurfaceKind.Syrup:
                return RoadSound.Sticky;
        }

        if ((s.Events & CarEvents.Butter) != 0) return RoadSound.Slick;
        if (f.BridgeAt(track, s.TrackDistance) != null || s.Ground > 0.5f) return RoadSound.Deck;
        return RoadSound.Road;
    }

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
