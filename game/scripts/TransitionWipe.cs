using Godot;

namespace CrashCade.Game;

/// <summary>
/// A comic iris wipe between the menu and a race: the picture closes to a dot on ink, the switch happens behind
/// it, and it opens again. Swallows clicks while it runs.
/// </summary>
public partial class TransitionWipe : CanvasLayer
{
    private ColorRect _rect = null!;
    private ShaderMaterial _material = null!;
    private bool _busy;

    public override void _Ready()
    {
        Layer = 60;
        _material = new ShaderMaterial { Shader = new Shader { Code = Code } };
        _material.SetShaderParameter("ink", UiTheme.Ink);
        _material.SetShaderParameter("progress", 0f);
        _rect = new ColorRect { AnchorRight = 1, AnchorBottom = 1, Material = _material, Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(_rect);
    }

    /// <summary>Closes, runs <paramref name="change"/> behind the ink, opens again. A second call while it runs does nothing.</summary>
    public void Run(Action change)
    {
        if (_busy) return;

        _busy = true;
        _rect.Visible = true;
        _material.SetShaderParameter("aspect", GetViewport().GetVisibleRect().Size.X / Mathf.Max(1f, GetViewport().GetVisibleRect().Size.Y));
        Tween tween = CreateTween();
        tween.TweenMethod(Callable.From<float>(SetProgress), 0f, 1f, 0.28f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(change));
        tween.TweenInterval(0.08f);
        tween.TweenMethod(Callable.From<float>(SetProgress), 1f, 0f, 0.38f).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.TweenCallback(Callable.From(() =>
        {
            _rect.Visible = false;
            _busy = false;
        }));
    }

    private void SetProgress(float progress) => _material.SetShaderParameter("progress", progress);

    private const string Code = """
        shader_type canvas_item;

        uniform vec4 ink : source_color;
        uniform float progress = 0.0;
        uniform float aspect = 1.7778;

        void fragment() {
            vec2 p = (UV - 0.5) * vec2(aspect, 1.0);
            // The open circle shrinks to nothing as progress goes to 1; a gold ring rides its edge.
            float radius = (1.0 - progress) * 1.1 * max(aspect, 1.0);
            float d = length(p);
            float edge = smoothstep(radius - 0.004, radius, d);
            float ring = smoothstep(radius - 0.035, radius - 0.02, d) * (1.0 - edge);
            vec3 c = mix(vec3(1.0, 0.78, 0.2), ink.rgb, edge);
            COLOR = vec4(c, max(edge, ring) * step(0.001, progress));
        }
        """;
}
