using CrashCade.Sim;
using Godot;
using SVector2 = System.Numerics.Vector2;

namespace CrashCade.Game;

/// <summary>
/// Night races: fairy lights along the rails, lamps at the start and the podium, glow-in-the-dark stars in the
/// playroom, the moon and stars over the garden, and windows that go dark (or warm, in the house). Everything is
/// built with the scene and switched by <see cref="SetNight"/>; the darkness itself is <c>Main.ApplyNight</c>.
/// </summary>
public partial class Playroom
{
    private readonly List<Node3D> _nightOnly = [];
    private readonly List<(MeshInstance3D Mesh, Material Day, Material Night)> _nightSwaps = [];
    private bool _night;

    private void NightOnly(Node3D node)
    {
        node.Visible = _night;
        _nightOnly.Add(node);
    }

    private void NightSwap(MeshInstance3D mesh, Material night) => _nightSwaps.Add((mesh, mesh.MaterialOverride, night));

    public void SetNight(bool night)
    {
        _night = night;
        foreach (Node3D node in _nightOnly) node.Visible = night;
        foreach ((MeshInstance3D mesh, Material day, Material nightMaterial) in _nightSwaps) mesh.MaterialOverride = night ? nightMaterial : day;
    }

    private void BuildNight(Track track)
    {
        var root = new Node3D { Name = "NightLights" };
        AddChild(root);
        FairyLights(root, track);

        // Warm lamps at the start gantry and over the podium.
        (SVector2 start, _) = track.SampleAt(0f);
        var gantry = new OmniLight3D { Position = start.ToGodot(7f), LightColor = new Color(1f, 0.85f, 0.6f), LightEnergy = 1.4f, OmniRange = 26f, ShadowEnabled = false };
        root.AddChild(gantry);
        var podium = new OmniLight3D { Position = PodiumCenter + new Vector3(0, 12f, 6f), LightColor = new Color(1f, 0.9f, 0.7f), LightEnergy = 1.6f, OmniRange = 32f, ShadowEnabled = false };
        root.AddChild(podium);

        if (_theme == TrackTheme.Sandbox) NightSky(root);
        else GlowStars(root);

        foreach (Node child in root.GetChildren()) NightOnly((Node3D)child);
    }

    /// <summary>Bulbs in four colours on top of the rails, every few metres (one multimesh per colour).</summary>
    private void FairyLights(Node3D root, Track track)
    {
        Color[] colors = [new(1f, 0.35f, 0.3f), new(1f, 0.85f, 0.25f), new(0.35f, 1f, 0.45f), new(0.35f, 0.6f, 1f)];
        var spots = new List<Vector3>[colors.Length];
        for (int c = 0; c < colors.Length; c++) spots[c] = [];
        const float step = 5f;
        int index = 0;
        float lateral = track.HalfWidth + TrackBuilder.RailThickness / 2f;
        for (float d = 0f; d < track.Length; d += step, index++)
        {
            if (track.Features.BridgeAt(track, d) != null || track.Features.TunnelAt(track, d) != null) continue;
            (SVector2 p, SVector2 t) = track.SampleAt(d);
            var normal = new SVector2(-t.Y, t.X);
            float ground = track.Features.RoadHeightAt(track, d);
            foreach (float side in new[] { -1f, 1f }) spots[(index + (side > 0 ? 2 : 0)) % colors.Length].Add((p + normal * (lateral * side)).ToGodot(ground + 1.15f));
        }

        var bulb = new SphereMesh { Radius = 0.26f, Height = 0.52f, RadialSegments = 8, Rings = 4 };
        for (int c = 0; c < colors.Length; c++)
        {
            var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = bulb, InstanceCount = spots[c].Count };
            for (int i = 0; i < spots[c].Count; i++) multi.SetInstanceTransform(i, new Transform3D(Basis.Identity, spots[c][i]));
            root.AddChild(new MultiMeshInstance3D { Multimesh = multi, MaterialOverride = Toon.Glow(colors[c], 3.2f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    /// <summary>Glow-in-the-dark stars stuck on the walls and ceiling, like in a child's room.</summary>
    private void GlowStars(Node3D root)
    {
        (Vector3 c, float hx, float hz) = RoomBox();
        var colors = new[] { new Color(0.75f, 1f, 0.6f), new Color(1f, 0.95f, 0.6f) };
        for (int i = 0; i < 70; i++)
        {
            bool ceiling = i % 2 == 0;
            Vector3 at;
            Vector3 rotation;
            if (ceiling)
            {
                at = c + new Vector3((_rng.NextSingle() * 2f - 1f) * hx * 0.95f, WallHeight - 0.5f, (_rng.NextSingle() * 2f - 1f) * hz * 0.95f);
                rotation = new Vector3(90, _rng.NextSingle() * 360f, 0);
            }
            else
            {
                int wall = _rng.Next(4);
                float along = _rng.NextSingle() * 2f - 1f;
                float y = 50f + _rng.NextSingle() * 60f;
                (at, rotation) = wall switch
                {
                    0 => (c + new Vector3(along * hx, y, -hz + 0.6f), new Vector3(0, 0, 0)),
                    1 => (c + new Vector3(along * hx, y, hz - 0.6f), new Vector3(0, 180, 0)),
                    2 => (c + new Vector3(-hx + 0.6f, y, along * hz), new Vector3(0, 90, 0)),
                    _ => (c + new Vector3(hx - 0.6f, y, along * hz), new Vector3(0, -90, 0)),
                };
            }

            root.AddChild(new Label3D
            {
                Text = "★",
                FontSize = 128,
                PixelSize = 0.1f + _rng.NextSingle() * 0.08f,
                Modulate = colors[i % 2] * 1.6f,
                OutlineSize = 0,
                Shaded = false,
                DoubleSided = true,
                Position = at,
                RotationDegrees = rotation,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    /// <summary>The garden's night sky: a big moon and stars all round.</summary>
    private void NightSky(Node3D root)
    {
        Vector3 c = _analysis.Center.ToGodot();
        root.AddChild(Mesh(new SphereMesh { Radius = 90f, Height = 180f }, Toon.Glow(new Color(1f, 0.97f, 0.85f), 2.2f), c + new Vector3(-900f, 650f, -1400f)));
        var star = new SphereMesh { Radius = 3.5f, Height = 7f, RadialSegments = 6, Rings = 3 };
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = star, InstanceCount = 260 };
        for (int i = 0; i < 260; i++)
        {
            float yaw = _rng.NextSingle() * Mathf.Tau;
            float pitch = Mathf.DegToRad(12f + _rng.NextSingle() * 70f);
            var direction = new Vector3(Mathf.Cos(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Sin(yaw) * Mathf.Cos(pitch));
            multi.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * (0.6f + _rng.NextSingle())), c + direction * 2600f));
        }

        root.AddChild(new MultiMeshInstance3D { Multimesh = multi, MaterialOverride = Toon.Glow(new Color(1f, 1f, 0.92f), 2f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}
