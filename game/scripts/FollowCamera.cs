using Godot;

namespace CrashCade.Game;

/// <summary>
/// Top-down chase camera with a fixed orientation: looks ahead in the direction of travel, zooms out with
/// speed, punches the field of view on boosts and shakes on impacts. Can also frame a fixed spot
/// (podium, menu showcase) and fly along the track for the intro.
/// </summary>
public partial class FollowCamera : Camera3D
{
    private static readonly Vector3 ChaseOffset = new(0, 25, 17.5f);
    private const float BaseFov = 40f;

    private Vector3 _focus;
    private Vector3 _offset = ChaseOffset;
    private float _shake;
    private float _fovKick;
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        Fov = BaseFov;
        Far = 1200f;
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

    public void Follow(Vector3 target, Vector3 velocity, float delta, float zoomBoost = 0f)
    {
        Vector3 lookAhead = velocity * 0.35f;
        if (lookAhead.Length() > 12f) lookAhead = lookAhead.Normalized() * 12f;

        float zoom = 1f + velocity.Length() / 90f + zoomBoost;
        Move(target + lookAhead, ChaseOffset * zoom, 4f, delta);
    }

    /// <summary>Glides to look at <paramref name="focus"/> from <paramref name="offset"/>.</summary>
    public void Frame(Vector3 focus, Vector3 offset, float delta, float speed = 2.5f) => Move(focus, offset, speed, delta);

    private void Move(Vector3 focus, Vector3 offset, float speed, float delta)
    {
        float blend = 1f - Mathf.Exp(-speed * delta);
        _focus = _focus.Lerp(focus, blend);
        _offset = _offset.Lerp(offset, blend);

        var shake = new Vector3(_rng.RandfRange(-1, 1), 0, _rng.RandfRange(-1, 1)) * _shake * 0.6f;
        _shake = Mathf.Max(0f, _shake - delta * 3f);

        _fovKick = Mathf.Max(0f, _fovKick - delta * 14f);
        Fov = BaseFov + _fovKick;

        Apply(shake);
    }

    private void Apply(Vector3 shake)
    {
        Position = _focus + _offset + shake;
        LookAt(_focus + shake, Vector3.Up);
    }
}
