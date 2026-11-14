using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Step 0 driving sandbox: one car, one track, live tuning. The simulation runs in fixed 60 Hz ticks in
/// <see cref="_PhysicsProcess"/>; rendering interpolates between ticks in <see cref="_Process"/>.
/// Run with <c>-- --autopilot</c> to let the car drive itself.
/// </summary>
public partial class Main : Node3D
{
    private World _world = null!;
    private RaceCar _player = null!;
    private CarVisual _playerVisual = null!;
    private FollowCamera _camera = null!;
    private Hud _hud = null!;
    private TuningPanel _tuning = null!;
    private bool _autopilot;

    public override void _Ready()
    {
        GameInput.RegisterActions();
        _autopilot = OS.GetCmdlineUserArgs().Contains("--autopilot");

        _world = new World(TrackLayouts.Toybox());
        _player = _world.AddCar(TuningStore.Load());

        AddChild(CreateEnvironment());
        AddChild(CreateSun());
        AddChild(TrackBuilder.Build(_world.Track));

        _playerVisual = new CarVisual { Name = "PlayerCar" };
        _playerVisual.Build(new Color(1f, 0.35f, 0.21f));
        AddChild(_playerVisual);

        _camera = new FollowCamera { Name = "Camera" };
        AddChild(_camera);
        _camera.Current = true;
        _camera.Snap(_player.State.Position.ToGodot());

        _hud = new Hud { Name = "Hud" };
        AddChild(_hud);

        _tuning = new TuningPanel { Name = "Tuning" };
        AddChild(_tuning);
        _tuning.Setup(_player.Params);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Input.IsActionJustPressed(GameInput.ResetCar)) _world.ResetCar(_player);

        _player.Input = _autopilot
            ? AutoPilot.Drive(_player.State, _world.Track, _player.TrackHint)
            : GameInput.Read();

        _world.Step();

        CarState s = _player.State;
        if ((s.Events & (CarEvents.WallHit | CarEvents.CarHit)) != 0 && s.ImpactSpeed > 4f)
        {
            _camera.AddShake(s.ImpactSpeed / 25f);
        }
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed(GameInput.ToggleTuning)) _tuning.Toggle();
        if (Input.IsActionJustPressed("ui_cancel")) GetTree().Quit();

        float alpha = (float)Engine.GetPhysicsInterpolationFraction();
        _playerVisual.UpdateFrom(_player.PreviousState, _player.State, alpha, _player.Input, _player.Params, (float)delta);
        _camera.Follow(_playerVisual.Position, _player.State.Velocity.ToGodot(), (float)delta);
        _hud.UpdateFrom(_player);
    }

    private static WorldEnvironment CreateEnvironment() => new()
    {
        Name = "Environment",
        Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.55f, 0.75f, 0.95f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.75f, 0.8f, 0.95f),
            AmbientLightEnergy = 0.35f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            SsaoEnabled = true,
            GlowEnabled = true,
            GlowIntensity = 0.6f,
        },
    };

    private static DirectionalLight3D CreateSun() => new()
    {
        Name = "Sun",
        RotationDegrees = new Vector3(-55, -35, 0),
        LightEnergy = 1.1f,
        ShadowEnabled = true,
        DirectionalShadowMaxDistance = 140f,
    };
}
