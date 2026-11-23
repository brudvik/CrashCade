using Godot;

namespace CrashCade.Game;

/// <summary>The race camera the player chose (<see cref="ClientSettings.Camera"/>; only append).</summary>
public enum CameraView
{
    /// <summary>High up with a fixed orientation (the original view).</summary>
    Above,

    /// <summary>Behind the car, turning with it.</summary>
    Behind,

    /// <summary>From the driver's seat (the own car is hidden).</summary>
    Driver,
}

/// <summary>
/// Race camera: by default top-down with a fixed orientation (looks ahead in the direction of travel, zooms out
/// with speed); the player can choose a view from behind or from the driver's seat (<see cref="CameraView"/>).
/// Punches the field of view on boosts and shakes on impacts. Can also frame a fixed spot
/// (podium, menu showcase) and fly along the track for the intro.
/// </summary>
public partial class FollowCamera : Camera3D
{
    private static readonly Vector3 ChaseOffset = new(0, 25, 17.5f);
    private const float BaseFov = 40f;
    private const float BehindFov = 58f;
    private const float DriverFov = 72f;

    /// <summary>Names of the <see cref="CameraView"/>s, in order (Norwegian keys for <see cref="Loc"/>).</summary>
    public static readonly string[] ViewNames = ["Ovenfra", "Bakfra", "Førerperspektiv"];

    private Vector3 _focus;
    private Vector3 _offset = ChaseOffset;
    private float _shake;
    private float _fovKick;
    private float _fov = BaseFov;
    private Vector3 _heading = Vector3.Right;
    private readonly RandomNumberGenerator _rng = new();

    /// <summary>The point the camera looks at.</summary>
    public Vector3 Focus => _focus;

    /// <summary>
    /// Miniature look from above (off on low graphics): the far top and the near bottom of the picture go soft, so
    /// the table of toys looks photographed up close.
    /// </summary>
    public static bool TiltShiftEnabled { get; set; } = true;

    private float _tilt;
    private float _tiltWanted = 1f;
    private readonly CameraAttributesPractical _attributes = new();

    public override void _Ready()
    {
        Fov = BaseFov;
        Far = 1200f;
        Attributes = _attributes;
        // The mirrored twins of floating text are only for the rear-view mirror.
        CullMask &= ~RearMirror.MirrorTextLayer & ~Toon.MirrorOutlineLayer;
    }

    public void Snap(Vector3 target)
    {
        _focus = target;
        _offset = ChaseOffset;
        Apply(Vector3.Zero);
    }

    /// <summary>Off in the settings for those who get dizzy.</summary>
    public static bool ShakeEnabled { get; set; } = true;

    public void AddShake(float amount)
    {
        if (ShakeEnabled) _shake = Mathf.Min(1.2f, _shake + amount);
    }

    /// <summary>A quick widening of the view, e.g. when a boost kicks in.</summary>
    public void Punch(float degrees) => _fovKick = Mathf.Max(_fovKick, degrees);

    /// <summary>Low behind the car, for tunnels: this far back and this high, looking ahead of it.</summary>
    private const float BehindDistance = 10.5f;
    private const float BehindHeight = 3.3f;

    /// <summary>The chosen view from behind, outside tunnels: a little higher, to see over the car.</summary>
    private const float ChaseDistance = 10.5f;
    private const float ChaseHeight = 5.2f;

    /// <summary>The driver's eye: this high over the road and this far forward of the car's middle.</summary>
    private const float EyeHeight = 1.25f;
    private const float EyeForward = 0.5f;

    /// <param name="tunnel">0 = the usual view from above, 1 = low behind the car (in a tunnel), in between while going down or up.</param>
    /// <param name="forward">Which way the car faces (for the views from behind and from the driver's seat).</param>
    /// <param name="view">The camera the player chose; tunnels only change the view from above (and bring the one from behind lower).</param>
    public void Follow(Vector3 target, Vector3 velocity, float delta, float zoomBoost = 0f, float tunnel = 0f, Vector3 forward = default, CameraView view = CameraView.Above)
    {
        Vector3 flat = new(forward.X, 0, forward.Z);
        flat = flat.LengthSquared() > 0.0001f ? flat.Normalized() : _heading;

        _tiltWanted = view == CameraView.Above ? 1f - tunnel : 0f;
        if (view == CameraView.Driver)
        {
            // Turn with the car, a touch smoothed so bumps don't jerk the view; through a spin it swings round.
            _heading = Smooth(_heading, flat, 14f, delta);
            Vector3 eye = target + Vector3.Up * EyeHeight + flat * EyeForward;
            _focus = eye + _heading * 20f - Vector3.Up * 1.2f;
            _offset = eye - _focus;
            Settle(DriverFov, delta);
            return;
        }

        if (view == CameraView.Behind)
        {
            // Along the way the car moves when it moves, so a spin doesn't whirl the camera round with the car.
            Vector3 travel = new(velocity.X, 0, velocity.Z);
            Vector3 way = travel.Length() > 4f ? travel.Normalized() : flat;
            _heading = Smooth(_heading, way, 5f, delta);
            float chase = 1f + velocity.Length() / 150f + zoomBoost * 0.5f;
            Vector3 behindOffset = -_heading * Mathf.Lerp(ChaseDistance * chase, BehindDistance, tunnel) + Vector3.Up * Mathf.Lerp(ChaseHeight, BehindHeight, tunnel);
            // Not far ahead: the car then sits a third up the screen, clear of the driving cluster at the bottom.
            Move(target + _heading * Mathf.Lerp(6f, 9f, tunnel) + Vector3.Up * Mathf.Lerp(1.6f, 0.8f, tunnel), behindOffset, 9f, delta, BehindFov);
            return;
        }

        Vector3 lookAhead = velocity * 0.35f;
        if (lookAhead.Length() > 12f) lookAhead = lookAhead.Normalized() * 12f;

        float zoom = 1f + velocity.Length() / 90f + zoomBoost;
        Vector3 offset = ChaseOffset * zoom;
        if (tunnel > 0f && forward.LengthSquared() > 0.01f)
        {
            Vector3 behind = -flat * BehindDistance + Vector3.Up * BehindHeight;
            offset = offset.Lerp(behind, tunnel);
            lookAhead = lookAhead.Lerp(flat * 9f + Vector3.Up * 0.8f, tunnel);
        }

        _heading = flat;
        // Faster while going down into a tunnel or up out of it, so the view never lags inside the hill.
        Move(target + lookAhead, offset, tunnel > 0f && tunnel < 1f ? 7f : 4f, delta);
    }

    /// <summary>Turns a flat direction towards another (round the short way, never through zero).</summary>
    private static Vector3 Smooth(Vector3 from, Vector3 to, float speed, float delta)
    {
        float blend = 1f - Mathf.Exp(-speed * delta);
        float a = Mathf.Atan2(from.Z, from.X);
        float b = Mathf.Atan2(to.Z, to.X);
        float angle = a + Mathf.Wrap(b - a, -Mathf.Pi, Mathf.Pi) * blend;
        return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
    }

    /// <summary>The driver's view: no gliding (the eye is in the car), only the field of view, kick and a little shake.</summary>
    private void Settle(float fov, float delta)
    {
        var shake = new Vector3(_rng.RandfRange(-1, 1), _rng.RandfRange(-1, 1) * 0.5f, _rng.RandfRange(-1, 1)) * _shake * 0.15f;
        _shake = Mathf.Max(0f, _shake - delta * 3f);
        _fovKick = Mathf.Max(0f, _fovKick - delta * 14f);
        _fov = Mathf.Lerp(_fov, fov, 1f - Mathf.Exp(-6f * delta));
        Fov = _fov + _fovKick;
        Apply(shake);
    }

    /// <summary>Glides to look at <paramref name="focus"/> from <paramref name="offset"/>.</summary>
    public void Frame(Vector3 focus, Vector3 offset, float delta, float speed = 2.5f)
    {
        // No tilt-shift on the menu and podium: name labels (no depth of their own) would blur with what is behind them.
        _tiltWanted = 0f;
        Move(focus, offset, speed, delta);
    }

    private void Move(Vector3 focus, Vector3 offset, float speed, float delta, float fov = BaseFov)
    {
        float blend = 1f - Mathf.Exp(-speed * delta);
        _focus = _focus.Lerp(focus, blend);
        _offset = _offset.Lerp(offset, blend);

        var shake = new Vector3(_rng.RandfRange(-1, 1), 0, _rng.RandfRange(-1, 1)) * _shake * 0.6f;
        _shake = Mathf.Max(0f, _shake - delta * 3f);

        _fovKick = Mathf.Max(0f, _fovKick - delta * 14f);
        _fov = Mathf.Lerp(_fov, fov, 1f - Mathf.Exp(-6f * delta));
        Fov = _fov + _fovKick;

        Apply(shake);
    }

    private void Apply(Vector3 shake)
    {
        Position = _focus + _offset + shake;
        LookAt(_focus + shake, Vector3.Up);
        TiltShift();
    }

    private void TiltShift()
    {
        _tilt = Mathf.MoveToward(_tilt, TiltShiftEnabled ? _tiltWanted : 0f, 0.05f);
        bool on = _tilt > 0.01f;
        _attributes.DofBlurFarEnabled = on;
        _attributes.DofBlurNearEnabled = on;
        if (!on) return;
        // Sharp around what the camera looks at; softer towards the top (further) and the bottom (nearer).
        float focus = _offset.Length();
        float scale = focus / ChaseOffset.Length();
        _attributes.DofBlurFarDistance = focus + 9f * scale;
        _attributes.DofBlurFarTransition = 16f * scale;
        _attributes.DofBlurNearDistance = focus - 4f * scale;
        _attributes.DofBlurNearTransition = 4f * scale;
        _attributes.DofBlurAmount = 0.055f * _tilt;
    }
}
