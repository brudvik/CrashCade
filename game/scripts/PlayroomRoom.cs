using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// What lies beyond the play area, for the low cameras (from behind, the driver's seat): the room the floor is in,
/// with walls, a ceiling, a window, a door and big furniture for each theme, or for the sandbox a garden with grass,
/// a fence, trees, a house and sky. The toy cars are tiny, so a real room is huge around them (about ×30).
/// Everything is far from the road and casts no shadows; distance haze (<see cref="ApplyAtmosphere"/>) softens it.
/// </summary>
public partial class Playroom
{
    /// <summary>From the track's bounds to the walls: beyond the furthest toys (they go 125 m out).</summary>
    private const float RoomMargin = 175f;

    private const float WallHeight = 115f;
    private const float WallThickness = 4f;

    /// <summary>The middle of the room on the floor, and half its size along X and Z.</summary>
    private (Vector3 Center, float HalfX, float HalfZ) RoomBox()
    {
        Vector3 c = _analysis.Center.ToGodot();
        return (new Vector3(c.X, 0f, c.Z), _analysis.Size.X / 2f + RoomMargin, _analysis.Size.Y / 2f + RoomMargin);
    }

    private void BuildSurroundings()
    {
        var root = new Node3D { Name = "Surroundings" };
        AddChild(root);
        switch (_theme)
        {
            case TrackTheme.Sandbox:
                Garden(root);
                break;
            case TrackTheme.Kitchen:
                Room(root, Wallpaper(new Color(0.98f, 0.95f, 0.86f), new Color(0.98f, 0.93f, 0.78f), new Color(0.82f, 0.78f, 0.7f), 1, 9f, 72f), new Color(0.62f, 0.42f, 0.28f));
                KitchenFurniture(root);
                break;
            case TrackTheme.Bathroom:
                Room(root, Wallpaper(new Color(0.95f, 0.98f, 0.99f), new Color(0.84f, 0.94f, 0.95f), new Color(0.7f, 0.82f, 0.86f), 1, 8f, 66f), new Color(0.95f, 0.97f, 0.98f));
                BathroomFurniture(root);
                break;
            default:
                Room(root, Wallpaper(new Color(0.99f, 0.9f, 0.72f), new Color(0.96f, 0.84f, 0.62f), Colors.White, 0, 10f, 1e6f), new Color(0.98f, 0.97f, 0.94f));
                PlayroomFurniture(root);
                break;
        }

        NoShadows(root);
    }

    /// <summary>A window pane with an evening sky: orange low down, pink and violet higher up.</summary>
    private static ShaderMaterial SunsetPane()
    {
        var material = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode unshaded, fog_disabled;

                    void fragment() {
                        float y = 1.0 - UV.y;
                        vec3 c = mix(vec3(1.0, 0.62, 0.28), vec3(0.95, 0.5, 0.55), smoothstep(0.15, 0.6, y));
                        c = mix(c, vec3(0.45, 0.4, 0.75), smoothstep(0.55, 1.0, y));
                        // The sun going down behind the sill.
                        float sun = 1.0 - smoothstep(0.1, 0.13, length((UV - vec2(0.3, 0.88)) * vec2(1.0, 1.3)));
                        ALBEDO = mix(c, vec3(1.0, 0.92, 0.6), sun) * 1.25;
                    }
                    """,
            },
        };
        return material;
    }

    /// <summary>Haze in the distance (nothing near the cars is touched, so the view from above stays crisp) and the sky for the garden.</summary>
    public void ApplyAtmosphere(Godot.Environment environment, Daylight light = Daylight.Day)
    {
        bool outdoors = _theme == TrackTheme.Sandbox;
        bool night = light == Daylight.Night;
        bool evening = light == Daylight.Evening;
        Color haze = night ? (outdoors ? new Color(0.06f, 0.08f, 0.2f) : new Color(0.07f, 0.07f, 0.16f))
            : evening ? (outdoors ? new Color(0.98f, 0.76f, 0.66f) : new Color(0.9f, 0.74f, 0.7f))
            : _theme switch
        {
            TrackTheme.Sandbox => new Color(0.8f, 0.9f, 1f),
            TrackTheme.Kitchen => new Color(0.97f, 0.93f, 0.84f),
            TrackTheme.Bathroom => new Color(0.88f, 0.95f, 0.97f),
            _ => new Color(0.98f, 0.92f, 0.82f),
        };

        environment.FogEnabled = true;
        environment.FogMode = Godot.Environment.FogModeEnum.Depth;
        environment.FogLightColor = haze;
        environment.FogLightEnergy = 1f;
        environment.FogDensity = outdoors ? 0.55f : 0.45f;
        environment.FogDepthBegin = outdoors ? 220f : 150f;
        environment.FogDepthEnd = outdoors ? 2600f : 1300f;
        environment.FogDepthCurve = 1f;
        environment.FogSkyAffect = 0f;
        environment.FogSunScatter = 0f;
        environment.FogAerialPerspective = 0f;
        if (outdoors)
        {
            environment.BackgroundMode = Godot.Environment.BGMode.Sky;
            environment.Sky ??= new Sky { SkyMaterial = new ProceduralSkyMaterial { SkyCurve = 0.12f, SunAngleMax = 12f } };
            if (environment.Sky.SkyMaterial is ProceduralSkyMaterial sky)
            {
                sky.SkyTopColor = night ? new Color(0.02f, 0.03f, 0.1f) : evening ? new Color(0.3f, 0.32f, 0.68f) : new Color(0.3f, 0.56f, 0.95f);
                sky.SkyHorizonColor = night ? new Color(0.08f, 0.1f, 0.24f) : evening ? new Color(1f, 0.6f, 0.4f) : new Color(0.78f, 0.89f, 1f);
                sky.GroundBottomColor = night ? new Color(0.03f, 0.06f, 0.05f) : evening ? new Color(0.3f, 0.4f, 0.22f) : new Color(0.36f, 0.62f, 0.3f);
                sky.GroundHorizonColor = sky.SkyHorizonColor;
                sky.SunAngleMax = night ? 0f : 12f;
            }
        }
        else
        {
            environment.BackgroundMode = Godot.Environment.BGMode.Color;
            environment.BackgroundColor = haze;
        }
    }

    private static void NoShadows(Node node)
    {
        if (node is GeometryInstance3D geometry) geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        foreach (Node child in node.GetChildren()) NoShadows(child);
    }

    private static ShaderMaterial Wallpaper(Color a, Color b, Color line, int pattern, float cell, float tileTop)
    {
        var material = new ShaderMaterial { Shader = WallShader };
        material.SetShaderParameter("color_a", a);
        material.SetShaderParameter("color_b", b);
        material.SetShaderParameter("line_color", line);
        material.SetShaderParameter("pattern", pattern);
        material.SetShaderParameter("cell", cell);
        material.SetShaderParameter("tile_top", tileTop);
        return material;
    }

    /// <summary>Four walls with skirting boards and a ceiling.</summary>
    private void Room(Node3D root, Material wall, Color skirting)
    {
        (Vector3 c, float hx, float hz) = RoomBox();
        const float h = WallHeight;
        const float t = WallThickness;
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(2f * hx + 2f * t, h, t) }, wall, c + new Vector3(0, h / 2f, -hz - t / 2f)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(2f * hx + 2f * t, h, t) }, wall, c + new Vector3(0, h / 2f, hz + t / 2f)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(t, h, 2f * hz) }, wall, c + new Vector3(-hx - t / 2f, h / 2f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(t, h, 2f * hz) }, wall, c + new Vector3(hx + t / 2f, h / 2f, 0)));

        var board = Toon.Material(skirting, 0.6f);
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(2f * hx, 5f, 1.4f) }, board, c + new Vector3(0, 2.5f, -hz + 0.7f)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(2f * hx, 5f, 1.4f) }, board, c + new Vector3(0, 2.5f, hz - 0.7f)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.4f, 5f, 2f * hz) }, board, c + new Vector3(-hx + 0.7f, 2.5f, 0)));
        root.AddChild(Mesh(new BoxMesh { Size = new Vector3(1.4f, 5f, 2f * hz) }, board, c + new Vector3(hx - 0.7f, 2.5f, 0)));

        MeshInstance3D ceiling = Mesh(new PlaneMesh { Size = new Vector2(2f * hx + 2f * t, 2f * hz + 2f * t) }, Toon.Unshaded(new Color(0.93f, 0.9f, 0.86f)), c + new Vector3(0, h, 0), new Vector3(180, 0, 0));
        root.AddChild(ceiling);
        NightSwap(ceiling, Toon.Unshaded(new Color(0.16f, 0.16f, 0.3f)));
        EveningSwap(ceiling, Toon.Unshaded(new Color(0.78f, 0.62f, 0.6f)));
    }

    /// <summary>
    /// A node standing against a wall (0 north, 1 south, 2 west, 3 east): its local X runs along the wall, Z out
    /// into the room, so furniture is built the same way whichever wall it stands at. <paramref name="along"/>
    /// is a share of the wall from its middle (-0.5 … 0.5).
    /// </summary>
    private Node3D OnWall(Node3D root, int wall, float along)
    {
        (Vector3 c, float hx, float hz) = RoomBox();
        (Vector3 middle, float yaw, float length) = wall switch
        {
            0 => (c + new Vector3(0, 0, -hz), 0f, 2f * hx),
            1 => (c + new Vector3(0, 0, hz), 180f, 2f * hx),
            2 => (c + new Vector3(-hx, 0, 0), 90f, 2f * hz),
            _ => (c + new Vector3(hx, 0, 0), -90f, 2f * hz),
        };
        float r = Mathf.DegToRad(yaw);
        var alongAxis = new Vector3(Mathf.Cos(r), 0, -Mathf.Sin(r));
        var node = new Node3D { Position = middle + alongAxis * (along * length), RotationDegrees = new Vector3(0, yaw, 0) };
        root.AddChild(node);
        return node;
    }

    private static MeshInstance3D Box(Node3D parent, Vector3 size, Material material, Vector3 position, Vector3? rotation = null)
    {
        MeshInstance3D box = Mesh(new BoxMesh { Size = size }, material, position, rotation);
        parent.AddChild(box);
        return box;
    }

    private static MeshInstance3D Cylinder(Node3D parent, float radius, float height, Material material, Vector3 position, Vector3? rotation = null)
    {
        MeshInstance3D cylinder = Mesh(new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = height }, material, position, rotation);
        parent.AddChild(cylinder);
        return cylinder;
    }

    /// <summary>A window with daylight in it, a sill and curtains.</summary>
    private void Window(Node3D at, float width, float height, float sill, Color curtain, bool frosted = false)
    {
        var frame = Toon.Material(new Color(0.97f, 0.96f, 0.92f), 0.5f);
        MeshInstance3D pane = Mesh(new QuadMesh { Size = new Vector2(width, height) }, Toon.Glow(frosted ? new Color(0.92f, 0.96f, 0.98f) : new Color(0.72f, 0.88f, 1f), frosted ? 0.9f : 1.15f), new Vector3(0, sill + height / 2f, 0.4f));
        at.AddChild(pane);
        NightSwap(pane, Toon.Glow(new Color(0.1f, 0.14f, 0.35f), 0.8f));
        // Sunset in the window in the evening.
        EveningSwap(pane, frosted ? Toon.Glow(new Color(1f, 0.82f, 0.68f), 0.9f) : SunsetPane());
        AddShaft(at, width, height, sill, frosted);
        if (!frosted)
        {
            // The moon in the window at night.
            MeshInstance3D moon = Mesh(new CylinderMesh { TopRadius = width * 0.13f, BottomRadius = width * 0.13f, Height = 0.2f }, Toon.Glow(new Color(1f, 0.96f, 0.8f), 2f),
                new Vector3(width * 0.22f, sill + height * 0.72f, 0.6f), new Vector3(90, 0, 0));
            at.AddChild(moon);
            NightOnly(moon);
        }
        Box(at, new Vector3(width + 6f, 3f, 3f), frame, new Vector3(0, sill + height + 1.5f, 1.5f));
        Box(at, new Vector3(width + 10f, 2.4f, 7f), frame, new Vector3(0, sill - 1.2f, 3.5f));
        foreach (float side in new[] { -1f, 1f }) Box(at, new Vector3(3f, height, 3f), frame, new Vector3(side * (width / 2f + 1.5f), sill + height / 2f, 1.5f));
        if (!frosted)
        {
            Box(at, new Vector3(1.6f, height, 1.6f), frame, new Vector3(0, sill + height / 2f, 1.2f));
            Box(at, new Vector3(width, 1.6f, 1.6f), frame, new Vector3(0, sill + height * 0.55f, 1.2f));
        }

        if (curtain.A <= 0f) return;
        var cloth = Toon.Material(curtain, 1f);
        Cylinder(at, 0.8f, width + 40f, Toon.Material(new Color(0.55f, 0.4f, 0.28f), 0.5f), new Vector3(0, sill + height + 8f, 5f), new Vector3(0, 0, 90));
        foreach (float side in new[] { -1f, 1f })
        {
            // A few folds side by side read as a hanging curtain.
            for (int k = 0; k < 3; k++)
            {
                Box(at, new Vector3(4.5f, height + 24f, 2.5f), k == 1 ? cloth : Toon.Material(curtain.Darkened(0.08f), 1f),
                    new Vector3(side * (width / 2f + 4f + k * 4.2f), sill + height / 2f - 4f, 5f + (k == 1 ? 1f : 0f)));
            }
        }
    }

    /// <summary>A door standing a little open onto a dim hall.</summary>
    private void Door(Node3D at, Color paint)
    {
        const float width = 30f;
        const float height = 66f;
        var frame = Toon.Material(new Color(0.97f, 0.96f, 0.92f), 0.5f);
        MeshInstance3D gap = Mesh(new QuadMesh { Size = new Vector2(width, height) }, Toon.Material(new Color(0.42f, 0.38f, 0.5f), 1f), new Vector3(0, height / 2f, 0.3f));
        at.AddChild(gap);
        NightSwap(gap, Toon.Glow(new Color(1f, 0.78f, 0.45f), 1.3f));
        Box(at, new Vector3(width + 8f, 4f, 3f), frame, new Vector3(0, height + 2f, 1.5f));
        foreach (float side in new[] { -1f, 1f }) Box(at, new Vector3(4f, height, 3f), frame, new Vector3(side * (width / 2f + 2f), height / 2f, 1.5f));

        // The door on its hinge at the left, swung 35° into the room.
        var hinge = new Node3D { Position = new Vector3(-width / 2f, 0, 1.5f), RotationDegrees = new Vector3(0, -35, 0) };
        at.AddChild(hinge);
        var door = Toon.Material(paint, 0.6f);
        Box(hinge, new Vector3(width, height - 1f, 2f), door, new Vector3(width / 2f, height / 2f, 1f));
        foreach (float y in new[] { 0.28f, 0.7f }) Box(hinge, new Vector3(width - 9f, height * 0.3f, 0.6f), Toon.Material(paint.Lightened(0.12f), 0.6f), new Vector3(width / 2f, height * y, 2.2f));
        hinge.AddChild(Mesh(new SphereMesh { Radius = 1.4f, Height = 2.8f }, Toon.Material(new Color(0.95f, 0.78f, 0.3f), 0.3f), new Vector3(width - 4f, height * 0.48f, 3f)));
    }

    /// <summary>A child's drawing in a frame: a sun, a house or a car, in crayon colours.</summary>
    private void Picture(Node3D at, float x, float y)
    {
        var frame = Toon.Material(ToyColors[_rng.Next(ToyColors.Length)], 0.6f);
        Box(at, new Vector3(20f, 15f, 1f), frame, new Vector3(x, y, 0.5f));
        Box(at, new Vector3(17f, 12f, 0.4f), Toon.Material(new Color(0.99f, 0.98f, 0.94f), 1f), new Vector3(x, y, 1.1f));
        at.AddChild(Mesh(new CylinderMesh { TopRadius = 2.6f, BottomRadius = 2.6f, Height = 0.3f }, Toon.Material(new Color(1f, 0.8f, 0.15f), 1f), new Vector3(x - 4f, y + 2f, 1.4f), new Vector3(90, 0, 0)));
        Box(at, new Vector3(8f, 4f, 0.3f), Toon.Material(ToyColors[_rng.Next(ToyColors.Length)], 1f), new Vector3(x + 3f, y - 3f, 1.4f));
        Box(at, new Vector3(17f, 1.2f, 0.3f), Toon.Material(new Color(0.35f, 0.75f, 0.35f), 1f), new Vector3(x, y - 5.4f, 1.4f));
    }

    private void PlayroomFurniture(Node3D root)
    {
        // Bed against the north wall, a window beside it, a bookshelf and drawings on the east wall, a sofa in
        // the south, the door in the west.
        Node3D bed = OnWall(root, 0, -0.22f);
        var wood = Toon.Material(new Color(0.85f, 0.62f, 0.4f), 0.8f);
        Box(bed, new Vector3(80f, 10f, 40f), wood, new Vector3(0, 9f, 20f));
        foreach (float x in new[] { -38f, 38f })
        {
            foreach (float z in new[] { 3f, 37f }) Box(bed, new Vector3(4f, 5f, 4f), wood, new Vector3(x, 2.5f, z));
        }

        Box(bed, new Vector3(4f, 36f, 40f), wood, new Vector3(-41f, 18f, 20f));
        Box(bed, new Vector3(4f, 24f, 40f), wood, new Vector3(41f, 12f, 20f));
        Box(bed, new Vector3(76f, 6f, 37f), Toon.Material(new Color(0.97f, 0.97f, 1f), 1f), new Vector3(0, 17f, 20f));
        Box(bed, new Vector3(50f, 7f, 39f), Toon.Material(new Color(0.4f, 0.62f, 0.95f), 1f), new Vector3(12f, 18f, 20f));
        Box(bed, new Vector3(18f, 6f, 26f), Toon.Material(Colors.White, 1f), new Vector3(-28f, 22f, 20f), new Vector3(0, 0, -8));
        // A teddy on the pillow.
        var fur = Toon.Material(new Color(0.75f, 0.5f, 0.3f), 1f);
        bed.AddChild(Mesh(new SphereMesh { Radius = 5f, Height = 10f }, fur, new Vector3(-26f, 29f, 20f)));
        bed.AddChild(Mesh(new SphereMesh { Radius = 3.6f, Height = 7.2f }, fur, new Vector3(-26f, 36.5f, 20f)));
        foreach (float z in new[] { -2.6f, 2.6f }) bed.AddChild(Mesh(new SphereMesh { Radius = 1.4f, Height = 2.8f }, fur, new Vector3(-26f, 39.5f, 20f + z)));

        Window(OnWall(root, 0, 0.2f), 60f, 46f, 34f, new Color(0.95f, 0.45f, 0.4f));
        Picture(OnWall(root, 0, -0.22f), 0f, 62f);

        Node3D shelf = OnWall(root, 3, 0.18f);
        var white = Toon.Material(new Color(0.96f, 0.95f, 0.92f), 0.7f);
        Box(shelf, new Vector3(46f, 64f, 1.5f), white, new Vector3(0, 32f, 0.8f));
        foreach (float x in new[] { -23f, 23f }) Box(shelf, new Vector3(2f, 64f, 14f), white, new Vector3(x, 32f, 7f));
        for (int level = 0; level < 5; level++)
        {
            float y = 1f + level * 15.5f;
            Box(shelf, new Vector3(46f, 1.6f, 14f), white, new Vector3(0, y, 7f));
            if (level == 4) break;
            // Books and boxes on the shelf.
            float x = -21.5f;
            while (x < 20f)
            {
                float w = 1.6f + _rng.NextSingle() * 2.2f;
                float bh = 8f + _rng.NextSingle() * 4.5f;
                if (x + w > 21.5f) break;
                Box(shelf, new Vector3(w, bh, 10f), Toon.Material(ToyColors[_rng.Next(ToyColors.Length)].Darkened(_rng.NextSingle() * 0.2f), 0.8f), new Vector3(x + w / 2f, y + 0.8f + bh / 2f, 7f));
                x += w + 0.2f;
            }
        }

        Picture(OnWall(root, 3, -0.15f), 0f, 55f);
        Picture(OnWall(root, 3, -0.3f), 0f, 48f);

        Node3D sofa = OnWall(root, 1, 0.1f);
        Color fabric = new(0.45f, 0.75f, 0.55f);
        var cloth = Toon.Material(fabric, 1f);
        Box(sofa, new Vector3(70f, 12f, 30f), cloth, new Vector3(0, 8f, 16f));
        Box(sofa, new Vector3(70f, 28f, 8f), cloth, new Vector3(0, 16f, 4f));
        foreach (float x in new[] { -38f, 38f }) Box(sofa, new Vector3(8f, 20f, 30f), Toon.Material(fabric.Darkened(0.08f), 1f), new Vector3(x, 10f, 16f));
        foreach (float x in new[] { -17f, 17f }) Box(sofa, new Vector3(33f, 5f, 24f), Toon.Material(fabric.Lightened(0.1f), 1f), new Vector3(x, 16.5f, 18f));
        Box(sofa, new Vector3(12f, 12f, 4f), Toon.Material(new Color(1f, 0.75f, 0.3f), 1f), new Vector3(-26f, 24f, 10f), new Vector3(-12, 0, 10));

        Door(OnWall(root, 2, -0.2f), new Color(0.95f, 0.95f, 0.9f));
        Window(OnWall(root, 2, 0.22f), 50f, 40f, 36f, new Color(0.95f, 0.45f, 0.4f));
    }

    private void KitchenFurniture(Node3D root)
    {
        (_, float hx, _) = RoomBox();
        Color cabinet = new(0.55f, 0.75f, 0.7f);
        var body = Toon.Material(cabinet, 0.7f);
        var front = Toon.Material(cabinet.Lightened(0.1f), 0.6f);
        var knob = Toon.Material(new Color(0.9f, 0.9f, 0.88f), 0.3f);
        var top = Toon.Material(new Color(0.92f, 0.9f, 0.86f), 0.5f);

        // The counter along the north wall: base cabinets, worktop, upper cabinets, a stove in the run, the fridge at the end.
        Node3D run = OnWall(root, 0, 0f);
        float length = 2f * hx - 60f;
        float left = -length / 2f;
        Box(run, new Vector3(length, 26f, 18f), body, new Vector3(left + length / 2f - 15f, 13f, 9f));
        Box(run, new Vector3(length + 2f, 2f, 20f), top, new Vector3(left + length / 2f - 15f, 27f, 10f));
        Box(run, new Vector3(length, 22f, 11f), body, new Vector3(left + length / 2f - 15f, 58f, 5.5f));
        int stove = (int)(length / 16f * 0.4f);
        int index = 0;
        for (float x = left - 15f + 8f; x < left - 15f + length - 8f; x += 16f, index++)
        {
            if (index == stove)
            {
                Box(run, new Vector3(15f, 22f, 0.6f), Toon.Material(new Color(0.85f, 0.85f, 0.84f), 0.4f), new Vector3(x, 12f, 18.3f));
                Box(run, new Vector3(11f, 9f, 0.4f), Toon.Material(new Color(0.12f, 0.1f, 0.15f), 0.2f), new Vector3(x, 12f, 18.7f));
                for (int k = -1; k <= 1; k += 2) run.AddChild(Mesh(new CylinderMesh { TopRadius = 0.9f, BottomRadius = 0.9f, Height = 1.2f }, knob, new Vector3(x + k * 4f, 21.5f, 18.9f), new Vector3(90, 0, 0)));
                foreach (float bx in new[] { -3.5f, 3.5f })
                {
                    foreach (float bz in new[] { 6f, 13f }) Cylinder(run, 2.6f, 0.6f, Toon.Material(new Color(0.15f, 0.13f, 0.17f), 0.4f), new Vector3(x + bx, 28.2f, bz));
                }

                // A pot on the stove, steaming.
                Cylinder(run, 4.6f, 7f, Toon.Paint(new Color(0.9f, 0.3f, 0.25f)), new Vector3(x - 3.5f, 32f, 13f));
                CpuParticles3D steam = Steam(9f);
                steam.Position = new Vector3(x - 3.5f, 36f, 13f);
                run.AddChild(steam);
                continue;
            }

            Box(run, new Vector3(15f, 22f, 0.6f), front, new Vector3(x, 12f, 18.3f));
            Box(run, new Vector3(15f, 19f, 0.6f), front, new Vector3(x, 58f, 11.3f));
            Box(run, new Vector3(0.8f, 4f, 1.2f), knob, new Vector3(x + 5.5f, 18f, 18.8f));
            Box(run, new Vector3(0.8f, 4f, 1.2f), knob, new Vector3(x + 5.5f, 52f, 11.8f));
        }

        // A few things on the worktop: a jar, a bowl of fruit, a toaster.
        Cylinder(run, 3f, 9f, Toon.Material(new Color(0.85f, 0.95f, 1f), 0.2f), new Vector3(left + 30f, 32.5f, 8f));
        Box(run, new Vector3(10f, 7f, 6f), Toon.Paint(new Color(0.75f, 0.78f, 0.82f)), new Vector3(left + 60f, 31.5f, 9f));
        run.AddChild(Mesh(new SphereMesh { Radius = 2.6f, Height = 5.2f }, Toon.Material(new Color(1f, 0.6f, 0.15f), 0.6f), new Vector3(left + 95f, 30.6f, 10f)));
        run.AddChild(Mesh(new SphereMesh { Radius = 2.4f, Height = 4.8f }, Toon.Material(new Color(0.85f, 0.15f, 0.15f), 0.6f), new Vector3(left + 99f, 30.4f, 12f)));

        // The fridge, with magnets and drawings.
        Node3D fridge = OnWall(root, 0, 0.5f);
        var enamel = Toon.Paint(new Color(0.97f, 0.97f, 0.97f));
        Box(fridge, new Vector3(24f, 62f, 22f), enamel, new Vector3(-17f, 31f, 11f));
        Box(fridge, new Vector3(24.2f, 0.8f, 22.2f), Toon.Material(new Color(0.7f, 0.7f, 0.72f), 0.4f), new Vector3(-17f, 40f, 11f));
        foreach (float y in new[] { 30f, 50f }) Box(fridge, new Vector3(1.2f, 9f, 1.6f), knob, new Vector3(-27f, y, 22.6f));
        for (int k = 0; k < 4; k++)
        {
            Color color = ToyColors[_rng.Next(ToyColors.Length)];
            Box(fridge, new Vector3(7f, 9f, 0.3f), Toon.Material(new Color(0.99f, 0.98f, 0.93f), 1f), new Vector3(-22f + (k % 2) * 10f, 52f - (k / 2) * 18f, 22.2f), new Vector3(0, 0, _rng.NextSingle() * 16f - 8f));
            Box(fridge, new Vector3(4f, 3f, 0.3f), Toon.Material(color, 1f), new Vector3(-22f + (k % 2) * 10f, 51f - (k / 2) * 18f, 22.4f));
            fridge.AddChild(Mesh(new SphereMesh { Radius = 0.9f, Height = 1.8f }, Toon.Paint(ToyColors[_rng.Next(ToyColors.Length)]), new Vector3(-22f + (k % 2) * 10f, 56f - (k / 2) * 18f, 22.6f)));
        }

        // Table and chairs in the south, a window in the west with checked curtains, the door in the east.
        Node3D table = OnWall(root, 1, -0.15f);
        var tableWood = Toon.Material(new Color(0.78f, 0.55f, 0.33f), 0.7f);
        Box(table, new Vector3(50f, 2f, 30f), tableWood, new Vector3(0, 23f, 30f));
        foreach (float x in new[] { -22f, 22f })
        {
            foreach (float z in new[] { 18f, 42f }) Cylinder(table, 1.3f, 22f, tableWood, new Vector3(x, 11f, z));
        }

        foreach (float x in new[] { -32f, 32f })
        {
            float s = Mathf.Sign(x);
            Box(table, new Vector3(13f, 1.5f, 13f), tableWood, new Vector3(x, 14f, 30f));
            Box(table, new Vector3(1.5f, 16f, 13f), tableWood, new Vector3(x + s * 6f, 22f, 30f));
            foreach (float dx in new[] { -5.5f, 5.5f })
            {
                foreach (float dz in new[] { -5.5f, 5.5f }) Cylinder(table, 0.7f, 14f, tableWood, new Vector3(x + dx, 7f, 30f + dz));
            }
        }

        Box(table, new Vector3(30f, 0.3f, 18f), Toon.Material(new Color(0.95f, 0.4f, 0.35f), 1f), new Vector3(0, 24.2f, 30f));
        Window(OnWall(root, 2, 0.1f), 56f, 42f, 36f, new Color(0.9f, 0.35f, 0.3f));
        Door(OnWall(root, 3, -0.25f), new Color(0.85f, 0.7f, 0.5f));
        Picture(OnWall(root, 3, 0.15f), 0f, 52f);
    }

    private void BathroomFurniture(Node3D root)
    {
        var porcelain = Toon.Paint(new Color(0.98f, 0.98f, 0.99f));
        var chrome = Toon.Paint(new Color(0.78f, 0.82f, 0.86f));

        // Washbasin on a pedestal with a mirror over it.
        Node3D sink = OnWall(root, 0, -0.12f);
        Cylinder(sink, 3.2f, 24f, porcelain, new Vector3(0, 12f, 10f));
        Box(sink, new Vector3(30f, 6f, 20f), porcelain, new Vector3(0, 26f, 10f));
        Box(sink, new Vector3(24f, 0.6f, 14f), Toon.Material(new Color(0.75f, 0.85f, 0.9f), 0.3f), new Vector3(0, 29.1f, 11f));
        Cylinder(sink, 1f, 6f, chrome, new Vector3(0, 32f, 2.5f));
        Cylinder(sink, 0.8f, 5f, chrome, new Vector3(0, 34.5f, 5f), new Vector3(90, 0, 0));
        Box(sink, new Vector3(36f, 30f, 1.2f), chrome, new Vector3(0, 54f, 0.6f));
        sink.AddChild(Mesh(new QuadMesh { Size = new Vector2(33f, 27f) }, Toon.Glow(new Color(0.78f, 0.9f, 0.96f), 0.7f), new Vector3(0, 54f, 1.3f)));
        // Toothbrush mug and a soap pump on the basin.
        Cylinder(sink, 2.2f, 6f, Toon.Paint(new Color(1f, 0.8f, 0.2f)), new Vector3(-11f, 32f, 6f));
        Box(sink, new Vector3(0.8f, 9f, 0.8f), Toon.Paint(new Color(0.25f, 0.55f, 0.95f)), new Vector3(-11f, 36f, 6f), new Vector3(0, 0, 10));
        Cylinder(sink, 2f, 7f, Toon.Paint(new Color(0.95f, 0.5f, 0.7f)), new Vector3(11f, 32.5f, 6f));

        // The toilet, with a roll of paper beside it.
        Node3D toilet = OnWall(root, 0, 0.22f);
        Box(toilet, new Vector3(22f, 22f, 9f), porcelain, new Vector3(0, 32f, 4.5f));
        Cylinder(toilet, 6f, 16f, porcelain, new Vector3(0, 8f, 18f));
        toilet.AddChild(Mesh(new CylinderMesh { TopRadius = 10f, BottomRadius = 9f, Height = 6f }, porcelain, new Vector3(0, 19f, 19f), null, new Vector3(1f, 1f, 1.25f)));
        toilet.AddChild(Mesh(new CylinderMesh { TopRadius = 10.2f, BottomRadius = 10.2f, Height = 1.4f }, Toon.Material(new Color(0.9f, 0.95f, 1f), 0.5f), new Vector3(0, 22.7f, 19f), null, new Vector3(1f, 1f, 1.25f)));
        Box(toilet, new Vector3(5f, 1.2f, 2.5f), chrome, new Vector3(-8f, 42f, 9.5f));
        Cylinder(toilet, 1.2f, 6f, chrome, new Vector3(22f, 26f, 2f), new Vector3(90, 0, 0));
        Cylinder(toilet, 4.5f, 8f, porcelain, new Vector3(22f, 26f, 5f), new Vector3(0, 0, 90));
        Box(toilet, new Vector3(8f, 10f, 0.3f), porcelain, new Vector3(22f, 18f, 8.5f));

        // A towel on a rail in the east, a frosted window in the west, the door in the south.
        Node3D rail = OnWall(root, 3, 0.05f);
        Cylinder(rail, 0.9f, 44f, chrome, new Vector3(0, 46f, 5f), new Vector3(0, 0, 90));
        foreach (float x in new[] { -22f, 22f }) Cylinder(rail, 0.8f, 5f, chrome, new Vector3(x, 46f, 2.5f), new Vector3(90, 0, 0));
        Color towel = new(0.95f, 0.55f, 0.6f);
        Box(rail, new Vector3(30f, 34f, 2f), Toon.Material(towel, 1f), new Vector3(0, 30f, 6f));
        foreach (float y in new[] { 18f, 22f }) Box(rail, new Vector3(30.2f, 1.4f, 2.2f), Toon.Material(Colors.White, 1f), new Vector3(0, y, 6f));
        Box(rail, new Vector3(22f, 28f, 2f), Toon.Material(new Color(0.45f, 0.75f, 0.85f), 1f), new Vector3(-30f, 33f, 4f));

        Window(OnWall(root, 2, 0f), 40f, 32f, 50f, new Color(0, 0, 0, 0), frosted: true);
        Door(OnWall(root, 1, 0.2f), new Color(0.95f, 0.96f, 0.97f));
    }

    /// <summary>The sandbox is outdoors: a lawn to the horizon, a white picket fence, trees, the house and clouds.</summary>
    private void Garden(Node3D root)
    {
        root.AddChild(new MeshInstance3D
        {
            Name = "Lawn",
            Mesh = new PlaneMesh { Size = new Vector2(9000, 9000) },
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = LawnShader } },
            Position = _analysis.Center.ToGodot(-0.08f),
        });

        (Vector3 c, float hx, float hz) = RoomBox();
        hx += 20f;
        hz += 20f;
        var paint = Toon.Material(new Color(0.97f, 0.96f, 0.92f), 0.6f);

        // Pickets as one multimesh per side (hundreds of them), with two rails.
        var picket = new BoxMesh { Size = new Vector3(4f, 28f, 1.4f) };
        var tip = new PrismMesh { Size = new Vector3(4f, 3f, 1.4f) };
        foreach ((Vector3 from, Vector3 to) in new[]
        {
            (c + new Vector3(-hx, 0, -hz), c + new Vector3(hx, 0, -hz)),
            (c + new Vector3(hx, 0, -hz), c + new Vector3(hx, 0, hz)),
            (c + new Vector3(hx, 0, hz), c + new Vector3(-hx, 0, hz)),
            (c + new Vector3(-hx, 0, hz), c + new Vector3(-hx, 0, -hz)),
        })
        {
            Vector3 dir = (to - from).Normalized();
            float length = from.DistanceTo(to);
            float yaw = Mathf.Atan2(-dir.Z, dir.X);
            int count = (int)(length / 7f);
            foreach ((Mesh mesh, float y) in new (Mesh, float)[] { (picket, 14f), (tip, 29.5f) })
            {
                var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = count };
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = from + dir * ((i + 0.5f) * length / count);
                    multi.SetInstanceTransform(i, new Transform3D(new Basis(Vector3.Up, yaw), p + new Vector3(0, y, 0)));
                }

                root.AddChild(new MultiMeshInstance3D { Multimesh = multi, MaterialOverride = paint });
            }

            foreach (float y in new[] { 9f, 22f })
            {
                root.AddChild(Mesh(new BoxMesh { Size = new Vector3(length, 2.4f, 1.2f) }, paint, (from + to) / 2f + new Vector3(0, y, 0) - new Vector3(dir.Z, 0, -dir.X) * 1.3f, new Vector3(0, Mathf.RadToDeg(yaw), 0)));
            }
        }

        // The house beyond the fence in the north: a wall with windows, a door and a red roof.
        float houseZ = c.Z - hz - 260f;
        var house = new Node3D { Position = new Vector3(c.X, 0, houseZ) };
        root.AddChild(house);
        Box(house, new Vector3(520f, 190f, 120f), Toon.Material(new Color(0.98f, 0.9f, 0.75f), 0.9f), new Vector3(0, 95f, 0));
        var roof = Mesh(new PrismMesh { Size = new Vector3(150f, 110f, 560f) }, Toon.Material(new Color(0.85f, 0.32f, 0.25f), 0.8f), new Vector3(0, 245f, 0), new Vector3(0, 90, 0));
        house.AddChild(roof);
        var frame = Toon.Material(Colors.White, 0.5f);
        foreach (float x in new[] { -180f, -60f, 60f, 180f })
        {
            foreach (float y in new[] { 60f, 140f })
            {
                if (y < 100f && MathF.Abs(x) < 70f && x > 0f) continue;
                Box(house, new Vector3(56f, 50f, 2f), frame, new Vector3(x, y, 61f));
                MeshInstance3D window = Mesh(new QuadMesh { Size = new Vector2(48f, 42f) }, Toon.Glow(new Color(0.6f, 0.78f, 0.95f), 0.9f), new Vector3(x, y, 62.2f));
                house.AddChild(window);
                NightSwap(window, Toon.Glow(new Color(1f, 0.8f, 0.45f), 1.6f));
            }
        }

        Box(house, new Vector3(44f, 84f, 2f), Toon.Material(new Color(0.3f, 0.5f, 0.8f), 0.6f), new Vector3(60f, 42f, 61f));

        // Trees round the garden, outside the fence and in its corners.
        for (int i = 0; i < 18; i++)
        {
            float angle = _rng.NextSingle() * Mathf.Tau;
            float reach = 1.15f + _rng.NextSingle() * 0.9f;
            var spot = new Vector3(c.X + Mathf.Cos(angle) * hx * reach, 0, c.Z + Mathf.Sin(angle) * hz * reach);
            if (MathF.Abs(spot.X - c.X) < hx + 30f && MathF.Abs(spot.Z - c.Z) < hz + 30f) continue;
            if (MathF.Abs(spot.X - c.X) < 330f && spot.Z < c.Z - hz - 150f) continue;
            root.AddChild(Tree(spot, 0.8f + _rng.NextSingle() * 0.6f));
        }

        // Clouds high up, far away.
        var cloud = Toon.Material(new Color(1f, 1f, 1f), 1f);
        for (int i = 0; i < 10; i++)
        {
            float angle = i * Mathf.Tau / 10f + _rng.NextSingle() * 0.4f;
            float distance = 1300f + _rng.NextSingle() * 900f;
            var at = new Vector3(c.X + Mathf.Cos(angle) * distance, 380f + _rng.NextSingle() * 260f, c.Z + Mathf.Sin(angle) * distance);
            var puff = new Node3D { Position = at };
            root.AddChild(puff);
            int blobs = 4 + _rng.Next(3);
            for (int k = 0; k < blobs; k++)
            {
                float r = 50f + _rng.NextSingle() * 50f;
                puff.AddChild(Mesh(new SphereMesh { Radius = r, Height = r * 1.6f }, cloud, new Vector3((k - blobs / 2f) * 60f, _rng.NextSingle() * 30f, _rng.NextSingle() * 40f - 20f)));
            }

            puff.LookAt(new Vector3(c.X, at.Y, c.Z), Vector3.Up);
        }
    }

    private Node3D Tree(Vector3 at, float scale)
    {
        var tree = new Node3D { Position = at, Scale = Vector3.One * scale };
        tree.AddChild(Mesh(new CylinderMesh { TopRadius = 7f, BottomRadius = 10f, Height = 90f }, Toon.Material(new Color(0.55f, 0.38f, 0.25f), 0.9f), new Vector3(0, 45f, 0)));
        for (int k = 0; k < 4; k++)
        {
            float r = 38f + _rng.NextSingle() * 22f;
            Color leaf = new Color(0.3f, 0.65f, 0.3f).Lightened(_rng.NextSingle() * 0.15f);
            tree.AddChild(Mesh(new SphereMesh { Radius = r, Height = r * 2f }, Toon.Material(leaf, 1f), new Vector3(_rng.NextSingle() * 50f - 25f, 110f + _rng.NextSingle() * 40f, _rng.NextSingle() * 50f - 25f)));
        }

        return tree;
    }

    private static readonly Shader WallShader = new() { Code = WallShaderCode };

    /// <summary>Wall paint with a pattern in world space: 0 stripes, 1 tiles up to <c>tile_top</c> (plain above), 2 dots.</summary>
    private const string WallShaderCode = """
        shader_type spatial;
        """ + Toon.LightCode + """

        uniform vec3 color_a : source_color = vec3(1.0);
        uniform vec3 color_b : source_color = vec3(0.9);
        uniform vec3 line_color : source_color = vec3(0.8);
        uniform int pattern = 0;
        uniform float cell = 10.0;
        uniform float tile_top = 1000000.0;

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        void fragment() {
            vec3 world_normal = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz;
            float u = abs(world_normal.x) > abs(world_normal.z) ? world_pos.z : world_pos.x;
            float v = world_pos.y;
            vec3 c = color_a;
            if (pattern == 0) {
                float f = fract(u / (cell * 2.0));
                c = f < 0.5 ? color_a : color_b;
                c = mix(c, line_color, step(abs(f - 0.25), 0.012) * 0.6);
            } else if (pattern == 1) {
                vec2 g = vec2(u, v) / cell;
                vec2 f = fract(g);
                float grout = max(step(f.x, 0.05), step(f.y, 0.05));
                // Far off the grout lines get thinner than a pixel and flicker: blend them into an even tint there.
                float fine = smoothstep(0.012, 0.05, max(fwidth(g.x), fwidth(g.y)));
                c = mix(color_a, line_color, mix(grout, 0.1, fine));
                if (v > tile_top) c = color_b;
            } else {
                vec2 f = fract(vec2(u, v) / cell) - 0.5;
                c = mix(color_a, color_b, 1.0 - smoothstep(0.16, 0.19, length(f)));
            }
            ALBEDO = c;
            ROUGHNESS = 0.9;
            // A room is lit from everywhere (window, lamps, bounce): walls in the sun's shadow stay light.
            EMISSION = c * (toon_ambient(world_normal) + vec3(0.24) * night_tint);
        }
        """;

    /// <summary>A mown lawn: broad light and dark stripes and a little variation.</summary>
    private const string LawnShader = """
        shader_type spatial;
        """ + Toon.LightCode + """

        varying vec3 world_pos;

        void vertex() {
            world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        }

        void fragment() {
            float stripe = step(0.5, fract(world_pos.x / 60.0));
            vec3 c = mix(vec3(0.42, 0.72, 0.34), vec3(0.36, 0.64, 0.3), stripe);
            c *= 0.96 + 0.04 * sin(world_pos.z * 0.05 + sin(world_pos.x * 0.03) * 2.0);
            ALBEDO = c;
            ROUGHNESS = 0.95;
            EMISSION = c * toon_ambient(vec3(0.0, 1.0, 0.0));
        }
        """;
}
