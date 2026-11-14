using Godot;

namespace CrashCade.Game;

/// <summary>Fixed-orientation top-down camera: looks ahead in the direction of travel, zooms out with speed, shakes on impacts.</summary>
public partial class FollowCamera : Camera3D
{
    private static readonly Vector3 Offset = new(0, 30, 21);

    private Vector3 _focus;
    private float _shake;
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        Fov = 40f;
        Far = 800f;
    }

    public void Snap(Vector3 target)
    {
        _focus = target;
        Position = _focus + Offset;
        LookAt(_focus, Vector3.Up);
    }

    public void AddShake(float amount) => _shake = Mathf.Min(1.2f, _shake + amount);

    public void Follow(Vector3 target, Vector3 velocity, float delta)
    {
        Vector3 lookAhead = velocity * 0.35f;
        if (lookAhead.Length() > 12f) lookAhead = lookAhead.Normalized() * 12f;

        _focus = _focus.Lerp(target + lookAhead, 1f - Mathf.Exp(-4f * delta));
        float zoom = 1f + velocity.Length() / 90f;

        var shakeOffset = new Vector3(_rng.RandfRange(-1, 1), 0, _rng.RandfRange(-1, 1)) * _shake * 0.6f;
        _shake = Mathf.Max(0f, _shake - delta * 3f);

        Position = _focus + Offset * zoom + shakeOffset;
        LookAt(_focus + shakeOffset, Vector3.Up);
    }
}
