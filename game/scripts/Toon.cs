using Godot;

namespace CrashCade.Game;

/// <summary>
/// The cartoon look in one place: toon-shaded materials and a screen-space outline pass that draws dark ink
/// lines along silhouettes and creases. The toon light (<see cref="LightCode"/>) gives depth with colour
/// rather than just darkness: lit sides go warm, shadow sides and cast shadows go cool violet, a cool rim
/// lifts edges on the shadow side, and surfaces darken towards the floor so objects sit on the ground.
/// </summary>
public static class Toon
{
    private static readonly Dictionary<(Color, float, bool), ShaderMaterial> Cache = [];
    private static readonly Shader ToonShader = new() { Code = ToonShaderCode };

    /// <summary>A toon-shaded material. Materials are shared between identical requests.</summary>
    public static ShaderMaterial Material(Color color, float roughness = 0.75f, bool vertexColor = false)
    {
        if (Cache.TryGetValue((color, roughness, vertexColor), out ShaderMaterial? cached)) return cached;

        var material = new ShaderMaterial { Shader = ToonShader };
        material.SetShaderParameter("albedo", color);
        material.SetShaderParameter("roughness", roughness);
        material.SetShaderParameter("use_vertex_color", vertexColor);
        Cache[(color, roughness, vertexColor)] = material;
        return material;
    }

    /// <summary>Shiny car paint: a crisp toon highlight and a stronger cool rim.</summary>
    public static ShaderMaterial Paint(Color color)
    {
        var paint = (ShaderMaterial)Material(color, 0.3f).Duplicate();
        paint.SetShaderParameter("rim", 0.55f);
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
        // Far away (the room, the garden) the lines fade, so the haze isn't drawn over in ink.
        uniform float fade_begin = 160.0;
        uniform float fade_end = 700.0;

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
            ALPHA = edge * ink.a * (1.0 - 0.8 * smoothstep(fade_begin, fade_end, d));
        }
        """;

    /// <summary>
    /// Toon lighting shared by every lit shader in the game (the toon materials and the wooden floor), so cast
    /// shadows on the floor get the same tint as the shadow sides of objects. Insert right after
    /// <c>shader_type</c>. The fragment shader should add <c>EMISSION = ALBEDO * toon_ambient(...)</c>.
    /// </summary>
    public const string LightCode = """

        // Height-based ambient on top of the environment's flat ambient: bright neutral from above, cool violet
        // from the sides, warm bounce from the wooden floor below. Tops read lighter than sides.
        uniform vec3 ambient_top : source_color = vec3(1.0, 0.97, 0.92);
        uniform vec3 ambient_side : source_color = vec3(0.55, 0.48, 0.95);
        uniform vec3 ambient_bottom : source_color = vec3(0.95, 0.66, 0.45);
        uniform float ambient_energy = 0.14;

        vec3 toon_ambient(vec3 world_normal) {
            float y = world_normal.y;
            vec3 c = y > 0.0
                ? mix(ambient_side, ambient_top, smoothstep(0.1, 0.9, y))
                : mix(ambient_side, ambient_bottom, smoothstep(0.0, 0.6, -y));
            return c * ambient_energy;
        }

        uniform float rim : hint_range(0.0, 1.0) = 0.22;
        uniform vec3 shadow_fill : source_color = vec3(0.34, 0.28, 0.72);
        uniform vec3 rim_tint : source_color = vec3(0.80, 0.88, 1.00);
        uniform float band_softness = 0.06;

        void light() {
            float ndl = dot(NORMAL, LIGHT);
            // A crisp toon terminator, with a gentle gradient across the lit side so round shapes keep volume.
            float lit = smoothstep(-band_softness, band_softness, ndl) * ATTENUATION;
            float form = mix(0.6, 1.0, smoothstep(0.0, 0.9, ndl));
            vec3 light_color = LIGHT_COLOR / PI;
            DIFFUSE_LIGHT += light_color * lit * form;
            // Shadow is a cool colour, not just less light.
            DIFFUSE_LIGHT += light_color * shadow_fill * 0.38 * (1.0 - lit);

            float ndv = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
            float rim_band = smoothstep(0.62, 0.72, 1.0 - ndv);
            DIFFUSE_LIGHT += light_color * rim_tint * rim * rim_band * (0.35 + 0.65 * (1.0 - lit));

            // Only glossy materials (paint, glass) get a highlight; on matte ones it would just wash out.
            float gloss = clamp((0.55 - ROUGHNESS) / 0.55, 0.0, 1.0);
            if (gloss > 0.01) {
                vec3 h = normalize(LIGHT + VIEW);
                float shine = pow(clamp(dot(NORMAL, h), 0.0, 1.0), exp2(gloss * 6.0 + 4.0));
                SPECULAR_LIGHT += light_color * smoothstep(0.45, 0.55, shine) * gloss * 0.6 * ATTENUATION;
            }
        }
        """;

    private const string ToonShaderCode = """
        shader_type spatial;
        """ + LightCode + """

        uniform vec4 albedo : source_color = vec4(1.0);
        uniform float roughness : hint_range(0.0, 1.0) = 0.75;
        uniform bool use_vertex_color = false;
        // Surfaces darken and cool towards the floor: cheap ambient occlusion that grounds objects.
        uniform vec3 ground_tint : source_color = vec3(0.62, 0.56, 0.80);
        uniform float ground_height = 1.1;

        varying float world_y;

        void vertex() {
            world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
        }

        void fragment() {
            vec3 c = albedo.rgb;
            if (use_vertex_color) c *= COLOR.rgb;
            vec3 world_normal = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz;
            // Flat ground pieces (rug, road) are not occluded, only sides and undersides near the floor.
            float side = 1.0 - smoothstep(0.6, 0.9, world_normal.y);
            float low = 1.0 - smoothstep(0.0, ground_height, world_y);
            c *= mix(vec3(1.0), ground_tint, low * low * side);
            ALBEDO = c;
            ROUGHNESS = roughness;
            EMISSION = c * toon_ambient(world_normal);
        }
        """;
}
