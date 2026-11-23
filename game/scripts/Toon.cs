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
        paint.SetShaderParameter("sheen", 0.45f);
        return paint;
    }

    private static readonly Shader BlobShader = new()
    {
        Code = """
            shader_type spatial;
            render_mode unshaded, blend_mix, depth_draw_never, shadows_disabled, fog_disabled, cull_disabled;

            uniform vec4 tint : source_color = vec4(0.14, 0.08, 0.28, 0.5);

            void fragment() {
                float d = length(UV * 2.0 - 1.0);
                ALBEDO = tint.rgb;
                ALPHA = tint.a * (1.0 - smoothstep(0.35, 1.0, d));
            }
            """,
    };

    private static readonly Dictionary<float, ShaderMaterial> BlobCache = [];

    /// <summary>
    /// A soft dark patch for under a thing standing on the floor (lying flat, <paramref name="size"/> across in X and Z):
    /// grounds it where the sun's shadow falls elsewhere or is switched off.
    /// </summary>
    public static MeshInstance3D Blob(Vector2 size, float strength = 0.45f)
    {
        if (!BlobCache.TryGetValue(strength, out ShaderMaterial? material))
        {
            material = new ShaderMaterial { Shader = BlobShader };
            material.SetShaderParameter("tint", new Color(0.14f, 0.08f, 0.28f, strength));
            BlobCache[strength] = material;
        }

        return new MeshInstance3D
        {
            Name = "Blob",
            Mesh = new PlaneMesh { Size = size },
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>The footprint of everything under <paramref name="node"/>, in its own space (X and Z only matter here).</summary>
    public static Aabb Bounds(Node3D node)
    {
        Aabb? total = null;
        void Visit(Node n, Transform3D toRoot)
        {
            foreach (Node child in n.GetChildren())
            {
                if (child is not Node3D c) continue;
                Transform3D t = toRoot * c.Transform;
                if (c is MeshInstance3D { Mesh: { } mesh })
                {
                    Aabb box = t * mesh.GetAabb();
                    total = total is { } sofar ? sofar.Merge(box) : box;
                }

                Visit(c, t);
            }
        }

        Visit(node, Transform3D.Identity);
        return total ?? new Aabb(Vector3.Zero, Vector3.Zero);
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
    /// <param name="layer">Render layer of the pass: each camera must see only its own (the quad covers whatever camera draws it, so a second camera's pass would ink the main view twice).</param>
    public static MeshInstance3D CreateOutlinePass(uint layer = MainOutlineLayer)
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
            Layers = layer,
        };
    }

    /// <summary>Render layers of the main camera's outline pass and the rear-view mirror's.</summary>
    public const uint MainOutlineLayer = 1u << 3;
    public const uint MirrorOutlineLayer = 1u << 4;

    private const string OutlineShader = """
        shader_type spatial;
        render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled, shadows_disabled, fog_disabled;

        uniform sampler2D depth_texture : hint_depth_texture, filter_nearest, repeat_disable;
        uniform sampler2D normal_texture : hint_normal_roughness_texture, filter_nearest, repeat_disable;
        uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;
        uniform vec4 ink : source_color = vec4(0.07, 0.05, 0.12, 0.92);
        uniform float thickness = 1.6;
        uniform float depth_threshold = 0.014;
        uniform float normal_threshold = 0.42;
        // Ink takes a deep shade of what it outlines instead of the same near-black everywhere.
        uniform float ink_color = 0.45;
        // Lines are thicker nearer than this distance and thinner further off (clamped), so near things read
        // bold and the far background does not turn into scribble.
        uniform float width_distance = 40.0;
        // Strong colour changes on one surface (curbs, stickers, a rug's edge) get a lighter inner line.
        uniform float color_threshold = 0.3;
        uniform float inner_strength = 0.55;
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

        float luma(vec3 c) {
            return dot(c, vec3(0.3, 0.55, 0.15));
        }

        void fragment() {
            float d = linear_depth(SCREEN_UV, INV_PROJECTION_MATRIX);
            float width = clamp(pow(width_distance / max(d, 0.001), 0.6), 0.7, 1.8);
            vec2 px = thickness * width * (VIEWPORT_SIZE.y / 1080.0 * 0.5 + 0.5) / VIEWPORT_SIZE;
            vec3 n = normal_at(SCREEN_UV);
            vec3 here = texture(screen_texture, SCREEN_UV).rgb;
            float depth_edge = 0.0;
            float normal_edge = 0.0;
            float color_edge = 0.0;
            vec2 offsets[8] = vec2[](
                vec2(px.x, 0.0), vec2(-px.x, 0.0), vec2(0.0, px.y), vec2(0.0, -px.y),
                vec2(px.x, px.y) * 0.7071, vec2(-px.x, px.y) * 0.7071, vec2(px.x, -px.y) * 0.7071, vec2(-px.x, -px.y) * 0.7071);
            for (int i = 0; i < 8; i++) {
                vec2 uv = SCREEN_UV + offsets[i];
                float dn = linear_depth(uv, INV_PROJECTION_MATRIX);
                depth_edge = max(depth_edge, (dn - d) / max(d, 0.001));
                normal_edge = max(normal_edge, 1.0 - dot(n, normal_at(uv)));
                if (i < 4) color_edge = max(color_edge, abs(luma(texture(screen_texture, uv).rgb) - luma(here)));
            }
            // Soft ramps instead of hard steps, so lines are smooth rather than jagged and dotted.
            float outline = smoothstep(depth_threshold * 0.6, depth_threshold, depth_edge);
            float crease = smoothstep(normal_threshold * 0.75, normal_threshold, normal_edge);
            // Colour edges only near the camera: far off (the room, patterned floors) they would be noise.
            float inner = smoothstep(color_threshold * 0.7, color_threshold, color_edge) * inner_strength * (1.0 - smoothstep(25.0, 70.0, d));
            float edge = max(max(outline, crease * 0.9), inner);
            // A deep, saturated shade of the surface under the line.
            vec3 shade = here * 0.24;
            float m = max(max(shade.r, shade.g), shade.b);
            shade = mix(vec3(m), shade, 1.5) * 0.85;
            ALBEDO = mix(ink.rgb, clamp(shade, 0.0, 1.0), ink_color);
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

        // Dims all ambient at night (1 by day); set by Main.ApplyNight, declared in project.godot.
        global uniform vec3 night_tint;

        vec3 toon_ambient(vec3 world_normal) {
            float y = world_normal.y;
            vec3 c = y > 0.0
                ? mix(ambient_side, ambient_top, smoothstep(0.1, 0.9, y))
                : mix(ambient_side, ambient_bottom, smoothstep(0.0, 0.6, -y));
            return c * ambient_energy * night_tint;
        }

        // Comic print dots in the shadows (0 = off; set per graphics quality, declared in project.godot).
        global uniform float toon_halftone;

        // Toy-plastic shine: a bright streak of reflected sky along the shoulders of glossy round shapes.
        uniform float sheen = 0.0;

        float toon_sheen(vec3 world_reflect) {
            float y = world_reflect.y;
            float band = smoothstep(0.3, 0.36, y) * (1.0 - smoothstep(0.5, 0.56, y));
            // Broken into two streaks, like a window reflection, rather than a ring all round.
            float a = atan(world_reflect.z, world_reflect.x);
            return band * smoothstep(0.1, 0.4, sin(a * 2.0 + 0.6));
        }

        // Shiny floors and water: bright towards grazing angles (seen from behind or the driver's seat), nothing from above.
        float toon_fresnel(vec3 normal, vec3 view) {
            return pow(1.0 - clamp(dot(normal, view), 0.0, 1.0), 4.0);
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
            // Lamps (head-lights, tunnel and night lamps) only light where they reach: their shadow fill and rim
            // must fade with the light, or they tint whole screen tiles of the clustered renderer (blocky patches).
            float reach = LIGHT_IS_DIRECTIONAL ? 1.0 : clamp(ATTENUATION * 4.0, 0.0, 1.0);
            // Shadow is a cool colour, not just less light.
            DIFFUSE_LIGHT += light_color * shadow_fill * 0.38 * (1.0 - lit) * reach;
            if (LIGHT_IS_DIRECTIONAL && toon_halftone > 0.0) {
                // Halftone: a screen-space grid of dots at 45 degrees, darkening the sun's shadow.
                float cell = 6.0 * max(VIEWPORT_SIZE.y / 1080.0, 0.6);
                vec2 g = mat2(vec2(0.7071, 0.7071), vec2(-0.7071, 0.7071)) * FRAGCOORD.xy / cell;
                float dots = 1.0 - smoothstep(0.22, 0.3, length(fract(g) - 0.5));
                DIFFUSE_LIGHT -= light_color * dots * (1.0 - lit) * 0.09 * toon_halftone;
            }

            float ndv = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
            float rim_band = smoothstep(0.62, 0.72, 1.0 - ndv);
            DIFFUSE_LIGHT += light_color * rim_tint * rim * rim_band * (0.35 + 0.65 * (1.0 - lit)) * reach;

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
            if (sheen > 0.0) {
                vec3 wr = (INV_VIEW_MATRIX * vec4(reflect(-VIEW, NORMAL), 0.0)).xyz;
                EMISSION += mix(vec3(1.0), c, 0.25) * toon_sheen(wr) * sheen * night_tint;
            }
        }
        """;
}
