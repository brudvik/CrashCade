using Godot;

namespace CrashCade.Game;

/// <summary>
/// A colour tint and a soft vignette multiplied over the 3D picture, under the HUD (canvas layer 0): a warm
/// playroom, a fresh bathroom, deep orange evenings. Set from <c>Playroom.Grade</c> per theme and light.
/// </summary>
public partial class ScreenGrade : CanvasLayer
{
    private ShaderMaterial _material = null!;

    public override void _Ready()
    {
        Layer = 0;
        _material = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type canvas_item;
                    render_mode blend_mul;

                    uniform vec3 tint : source_color = vec3(1.0);
                    uniform float vignette = 0.24;

                    void fragment() {
                        vec2 p = (UV - 0.5) * vec2(1.0, 0.85);
                        float v = 1.0 - vignette * smoothstep(0.3, 0.75, length(p) * 1.414);
                        COLOR = vec4(tint * v, 1.0);
                    }
                    """,
            },
        };
        AddChild(new ColorRect
        {
            Name = "Grade",
            Material = _material,
            AnchorRight = 1,
            AnchorBottom = 1,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
    }

    public void Set(Color tint, float vignette)
    {
        _material.SetShaderParameter("tint", new Vector3(tint.R, tint.G, tint.B));
        _material.SetShaderParameter("vignette", vignette);
    }
}
