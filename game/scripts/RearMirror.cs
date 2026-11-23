using Godot;

namespace CrashCade.Game;

/// <summary>
/// The rear-view mirror in the driver's view: a second camera in the car looking back, drawn into a small
/// viewport and shown mirrored at the top of the screen, so you can see who is coming and try to block them.
/// It only renders while shown.
/// </summary>
public partial class RearMirror : CanvasLayer
{
    /// <summary>Render layer of floating text (comic words, names): seen by the main camera, not by the mirror.</summary>
    public const uint TextLayer = 1u << 1;

    /// <summary>Render layer of the mirrored twins of that text: seen only by the mirror, which flips them back to readable.</summary>
    public const uint MirrorTextLayer = 1u << 2;

    /// <summary>
    /// Adds a label and its mirror twin (flipped left to right, on <see cref="MirrorTextLayer"/>) under
    /// <paramref name="parent"/>; returns both (the normal one first).
    /// </summary>
    public static Label3D[] WithTwin(Node3D parent, Func<Label3D> make)
    {
        Label3D normal = make();
        normal.Layers = TextLayer;
        Label3D twin = make();
        twin.Layers = MirrorTextLayer;
        // A billboard would undo a mirrored scale, so the mirror turns its twins itself (FaceTwins).
        twin.Billboard = BaseMaterial3D.BillboardModeEnum.Disabled;
        parent.AddChild(normal);
        parent.AddChild(twin);
        Twins.Add(twin);
        twin.TreeExiting += () => Twins.Remove(twin);
        return [normal, twin];
    }

    private static readonly HashSet<Label3D> Twins = [];

    /// <summary>Turns every mirror twin to face the mirror camera, flipped left to right (the mirror flips it back).</summary>
    private void FaceTwins()
    {
        Vector3 eye = _camera.GlobalPosition;
        foreach (Label3D twin in Twins)
        {
            if (!twin.IsInsideTree()) continue;
            Vector3 at = twin.GlobalPosition;
            Vector3 z = eye - at;
            if (z.LengthSquared() < 0.0001f) continue;
            z = z.Normalized();
            Vector3 x = Vector3.Up.Cross(z);
            if (x.LengthSquared() < 0.0001f) continue;
            x = x.Normalized();
            Vector3 y = z.Cross(x);
            // Words right behind the car would fill the mirror: smaller the closer they are.
            float near = Mathf.Clamp((at.DistanceTo(eye) - 2f) / 14f, 0.2f, 1f);
            float scale = twin.GetParentNode3D().GlobalBasis.Scale.X * near;
            twin.GlobalTransform = new Transform3D(new Basis(-x * scale, y * scale, z * scale), at);
        }
    }

    private const int Width = 480;
    private const int Height = 120;

    private SubViewport _viewport = null!;
    private Camera3D _camera = null!;
    private Control _frame = null!;
    private Vector3 _heading = Vector3.Right;
    private MeshInstance3D _outline = null!;

    /// <summary>Ink outlines in the mirror too (off on low graphics quality, like the main view).</summary>
    public static bool Outline { get; set; } = true;

    public override void _Ready()
    {
        Layer = 4;
        _viewport = new SubViewport
        {
            Size = new Vector2I(Width, Height),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            Msaa3D = Viewport.Msaa.Disabled,
        };
        AddChild(_viewport);
        _camera = new Camera3D { Fov = 42f, Near = 0.3f, Far = 900f, Current = true, CullMask = 0xFFFFF & ~TextLayer & ~Toon.MainOutlineLayer };
        _viewport.AddChild(_camera);
        _outline = Toon.CreateOutlinePass(Toon.MirrorOutlineLayer);
        _camera.AddChild(_outline);

        _frame = new Panel
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f,
            OffsetLeft = -Width / 2f - 6f, OffsetRight = Width / 2f + 6f, OffsetTop = 50f, OffsetBottom = 50f + Height + 12f,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var style = new StyleBoxFlat
        {
            BgColor = UiTheme.Ink,
            CornerRadiusTopLeft = 18, CornerRadiusTopRight = 18, CornerRadiusBottomLeft = 18, CornerRadiusBottomRight = 18,
            BorderColor = new Color(0.75f, 0.78f, 0.85f),
            BorderWidthLeft = 3, BorderWidthRight = 3, BorderWidthTop = 3, BorderWidthBottom = 3,
        };
        _frame.AddThemeStyleboxOverride("panel", style);
        AddChild(_frame);
        _frame.AddChild(new TextureRect
        {
            Texture = _viewport.GetTexture(),
            // A mirror shows the world flipped left to right.
            FlipH = true,
            Position = new Vector2(6f, 6f),
            Size = new Vector2(Width, Height),
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
    }

    /// <summary>Follows the car (position on the road and the way it faces); off hides it and stops its rendering.</summary>
    public void Show(bool on, Vector3 carPosition, Vector3 forward, float delta)
    {
        _frame.Visible = on;
        _viewport.RenderTargetUpdateMode = on ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (!on) return;
        _outline.Visible = Outline;

        Vector3 flat = new(forward.X, 0, forward.Z);
        if (flat.LengthSquared() > 0.0001f) _heading = _heading.Lerp(flat.Normalized(), 1f - Mathf.Exp(-14f * delta)).Normalized();
        Vector3 eye = carPosition + Vector3.Up * 1.55f;
        _camera.GlobalPosition = eye;
        _camera.LookAt(eye - _heading * 20f - Vector3.Up * 1.4f, Vector3.Up);
        FaceTwins();
    }
}
