using Godot;

namespace CrashCade.Game;

/// <summary>
/// The cartoon look in one place: toon-shaded materials (hard light bands instead of smooth shading)
/// and a screen-space outline pass that draws dark ink lines along silhouettes and creases.
/// </summary>
public static class Toon
{
    private static readonly Dictionary<(Color, float, bool), StandardMaterial3D> Cache = [];

    /// <summary>A toon-shaded material. Materials are shared between identical requests.</summary>
    public static StandardMaterial3D Material(Color color, float roughness = 0.75f, bool vertexColor = false)
    {
        if (Cache.TryGetValue((color, roughness, vertexColor), out StandardMaterial3D? cached)) return cached;

        var material = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = roughness,
            DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Toon,
            VertexColorUseAsAlbedo = vertexColor,
        };
        Cache[(color, roughness, vertexColor)] = material;
        return material;
    }

    /// <summary>Shiny car paint: a crisp toon highlight.</summary>
    public static StandardMaterial3D Paint(Color color)
    {
        var paint = (StandardMaterial3D)Material(color, 0.3f).Duplicate();
        paint.RimEnabled = true;
        paint.Rim = 0.3f;
        paint.RimTint = 0.8f;
        return paint;
    }

    public static StandardMaterial3D Glow(Color color, float energy = 2.5f) => new()
    {
        AlbedoColor = color,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        EmissionEnabled = true,
        Emission = color,
        EmissionEnergyMultiplier = energy,
    };

    public static StandardMaterial3D Unshaded(Color color, bool transparent = false) => new()
    {
        AlbedoColor = color,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = transparent ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
    };

    /// <summary>
    /// A full-screen quad that draws ink lines where depth jumps (silhouettes) or surface direction changes
    /// sharply (creases). Attach it to the camera. It is drawn before particles so smoke stays on top.
    /// </summary>
    public static MeshInstance3D CreateOutlinePass()
    {
        var shader = new Shader { Code = OutlineShader };
        var material = new ShaderMaterial { Shader = shader, RenderPriority = -10 };
        return new MeshInstance3D
        {
            Name = "OutlinePass",
            Mesh = new QuadMesh { Size = new Vector2(2, 2) },
            MaterialOverride = material,
            ExtraCullMargin = 16384f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    private const string OutlineShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled, shadows_disabled, fog_disabled;

        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
        uniform sampler2D normal_texture : hint_normal_roughness_texture, filter_nearest, repeat_disable;
        uniform vec4 ink : source_color = vec4(0.07, 0.05, 0.12, 0.92);
        uniform float thickness = 1.6;
        uniform float depth_threshold = 0.014;
        uniform float normal_threshold = 0.55;

        void vertex() {
            POSITION = vec4(VERTEX.xy, 1.0, 1.0);
        }

        float linear_depth(vec2 uv, mat4 inv_proj) {
            float d = texture(depth_texture, uv).r;
            vec4 v = inv_proj * vec4(uv * 2.0 - 1.0, d, 1.0);
            return -v.z / v.w;
        }

        vec3 normal_at(vec2 uv) {
            return texture(normal_texture, uv).xyz * 2.0 - 1.0;
        }

        void fragment() {
            vec2 px = thickness / VIEWPORT_SIZE;
            float d = linear_depth(SCREEN_UV, INV_PROJECTION_MATRIX);
            vec3 n = normal_at(SCREEN_UV);
            float depth_edge = 0.0;
            float normal_edge = 0.0;
            vec2 offsets[8] = vec2[](
                vec2(px.x, 0.0), vec2(-px.x, 0.0), vec2(0.0, px.y), vec2(0.0, -px.y),
                vec2(px.x, px.y) * 0.7071, vec2(-px.x, px.y) * 0.7071, vec2(px.x, -px.y) * 0.7071, vec2(-px.x, -px.y) * 0.7071);
            for (int i = 0; i < 8; i++) {
                vec2 uv = SCREEN_UV + offsets[i];
                float dn = linear_depth(uv, INV_PROJECTION_MATRIX);
                depth_edge = max(depth_edge, (dn - d) / max(d, 0.001));
                normal_edge = max(normal_edge, 1.0 - dot(n, normal_at(uv)));
            }
            // Soft ramps instead of hard steps, so lines are smooth rather than jagged and dotted.
            float edge = max(
                smoothstep(depth_threshold * 0.6, depth_threshold, depth_edge),
                smoothstep(normal_threshold * 0.75, normal_threshold, normal_edge));
            ALBEDO = ink.rgb;
            ALPHA = edge * ink.a;
        }
        """;
}
