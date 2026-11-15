using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>Hats for the cars, built from primitive meshes. The car faces +X; the hat sits on the roof.</summary>
public static class CarHats
{
    /// <summary>Where the hat sits on the car (top of the cabin).</summary>
    public static readonly Vector3 RoofSpot = new(-0.3f, 1.42f, 0f);

    /// <summary>The name in the menu (Norwegian key for <see cref="Loc"/>).</summary>
    public static string NameOf(HatKind hat) => hat switch
    {
        HatKind.Cap => "Caps",
        HatKind.TopHat => "Flosshatt",
        HatKind.ChefHat => "Kokkelue",
        HatKind.CowboyHat => "Cowboyhatt",
        HatKind.Crown => "Krone",
        HatKind.PropellerCap => "Propellcaps",
        HatKind.VikingHelmet => "Vikinghjelm",
        HatKind.PartyHat => "Bursdagshatt",
        _ => "Ingen lue",
    };

    /// <summary>
    /// Builds <paramref name="hat"/> under a new node at the roof. <paramref name="spinner"/> is a part that
    /// should turn while driving (the propeller), or null.
    /// </summary>
    public static Node3D? Build(HatKind hat, Color carColor, out Node3D? spinner)
    {
        spinner = null;
        if (hat == HatKind.None) return null;

        var root = new Node3D { Name = "Hat", Position = RoofSpot, Scale = Vector3.One * 1.3f };
        var ink = Toon.Material(new Color(0.13f, 0.11f, 0.16f), 0.8f);
        var white = Toon.Paint(new Color(0.98f, 0.97f, 0.93f));
        var gold = Toon.Material(new Color(1f, 0.8f, 0.2f), 0.25f);
        Color contrast = carColor.Inverted().Lerp(new Color(1f, 0.3f, 0.3f), 0.35f);

        switch (hat)
        {
            case HatKind.Cap:
            {
                var paint = Toon.Paint(contrast);
                root.AddChild(Part(new SphereMesh { Radius = 0.42f, Height = 0.84f, IsHemisphere = true }, paint, Vector3.Zero, scale: new Vector3(1f, 0.75f, 1f)));
                root.AddChild(Part(new BoxMesh { Size = new Vector3(0.5f, 0.05f, 0.62f) }, paint, new Vector3(0.48f, 0.04f, 0f), new Vector3(0, 0, -8)));
                root.AddChild(Part(new SphereMesh { Radius = 0.07f, Height = 0.14f }, white, new Vector3(0, 0.32f, 0)));
                break;
            }
            case HatKind.TopHat:
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.6f, Height = 0.06f }, ink, new Vector3(0, 0.03f, 0)));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.33f, Height = 0.8f }, ink, new Vector3(0, 0.44f, 0)));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.345f, BottomRadius = 0.34f, Height = 0.14f }, Toon.Paint(new Color(0.9f, 0.15f, 0.2f)), new Vector3(0, 0.14f, 0)));
                break;
            case HatKind.ChefHat:
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.34f, Height = 0.42f }, white, new Vector3(0, 0.2f, 0)));
                foreach ((float x, float z) in new[] { (0f, 0f), (0.2f, 0.15f), (-0.2f, 0.15f), (0.2f, -0.15f), (-0.2f, -0.15f) })
                {
                    root.AddChild(Part(new SphereMesh { Radius = 0.3f, Height = 0.6f }, white, new Vector3(x, 0.58f, z)));
                }

                break;
            case HatKind.CowboyHat:
            {
                var leather = Toon.Paint(new Color(0.62f, 0.4f, 0.22f));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.85f, BottomRadius = 0.85f, Height = 0.05f }, leather, new Vector3(0, 0.05f, 0), scale: new Vector3(1f, 1f, 0.8f)));
                foreach (float z in new[] { -1f, 1f })
                {
                    root.AddChild(Part(new BoxMesh { Size = new Vector3(1.1f, 0.05f, 0.3f) }, leather, new Vector3(0, 0.16f, z * 0.62f), new Vector3(z * 30f, 0, 0)));
                }

                root.AddChild(Part(new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.36f, Height = 0.45f }, leather, new Vector3(0, 0.27f, 0)));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.37f, BottomRadius = 0.37f, Height = 0.08f }, ink, new Vector3(0, 0.1f, 0)));
                break;
            }
            case HatKind.Crown:
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.38f, Height = 0.26f }, gold, new Vector3(0, 0.13f, 0)));
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.Tau / 6f;
                    var at = new Vector3(Mathf.Cos(a) * 0.38f, 0.36f, Mathf.Sin(a) * 0.38f);
                    root.AddChild(Part(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.11f, Height = 0.24f }, gold, at));
                    root.AddChild(Part(new SphereMesh { Radius = 0.05f, Height = 0.1f }, gold, at + new Vector3(0, 0.14f, 0)));
                    Color gem = i % 2 == 0 ? new Color(0.9f, 0.15f, 0.3f) : new Color(0.2f, 0.5f, 1f);
                    root.AddChild(Part(new SphereMesh { Radius = 0.06f, Height = 0.12f }, Toon.Paint(gem), new Vector3(Mathf.Cos(a) * 0.41f, 0.13f, Mathf.Sin(a) * 0.41f)));
                }

                break;
            case HatKind.PropellerCap:
            {
                var stripes = new[] { Toon.Paint(new Color(1f, 0.3f, 0.25f)), Toon.Paint(new Color(1f, 0.85f, 0.2f)), Toon.Paint(new Color(0.25f, 0.55f, 1f)) };
                root.AddChild(Part(new SphereMesh { Radius = 0.42f, Height = 0.84f, IsHemisphere = true }, stripes[0], Vector3.Zero, scale: new Vector3(1f, 0.75f, 1f)));
                root.AddChild(Part(new SphereMesh { Radius = 0.425f, Height = 0.85f, IsHemisphere = true }, stripes[1], Vector3.Zero, new Vector3(0, 0, 0), new Vector3(0.35f, 0.76f, 1.0f)));
                root.AddChild(Part(new BoxMesh { Size = new Vector3(0.45f, 0.05f, 0.6f) }, stripes[2], new Vector3(0.46f, 0.04f, 0f), new Vector3(0, 0, -8)));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 0.22f }, ink, new Vector3(0, 0.4f, 0)));
                var propeller = new Node3D { Position = new Vector3(0, 0.52f, 0) };
                propeller.AddChild(Part(new BoxMesh { Size = new Vector3(0.9f, 0.03f, 0.16f) }, stripes[2], Vector3.Zero, new Vector3(12, 0, 0)));
                propeller.AddChild(Part(new BoxMesh { Size = new Vector3(0.16f, 0.03f, 0.9f) }, stripes[0], Vector3.Zero, new Vector3(0, 0, 12)));
                propeller.AddChild(Part(new SphereMesh { Radius = 0.06f, Height = 0.12f }, gold, Vector3.Zero));
                root.AddChild(propeller);
                spinner = propeller;
                break;
            }
            case HatKind.VikingHelmet:
            {
                var steel = Toon.Material(new Color(0.7f, 0.72f, 0.78f), 0.3f);
                var horn = Toon.Paint(new Color(0.98f, 0.93f, 0.8f));
                root.AddChild(Part(new SphereMesh { Radius = 0.44f, Height = 0.88f, IsHemisphere = true }, steel, Vector3.Zero, scale: new Vector3(1f, 0.85f, 1f)));
                root.AddChild(Part(new CylinderMesh { TopRadius = 0.45f, BottomRadius = 0.45f, Height = 0.08f }, gold, new Vector3(0, 0.04f, 0)));
                root.AddChild(Part(new BoxMesh { Size = new Vector3(0.9f, 0.06f, 0.08f) }, gold, new Vector3(0, 0.2f, 0), new Vector3(0, 0, 0), new Vector3(1f, 1f, 1f)));
                foreach (float z in new[] { -1f, 1f })
                {
                    root.AddChild(Part(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.1f, Height = 0.55f }, horn, new Vector3(0, 0.3f, z * 0.48f), new Vector3(z * 55f, 0, 0)));
                }

                break;
            }
            case HatKind.PartyHat:
            {
                root.AddChild(Part(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.32f, Height = 0.8f }, Toon.Paint(new Color(1f, 0.45f, 0.75f)), new Vector3(0, 0.4f, 0)));
                foreach ((float y, float r) in new[] { (0.18f, 0.25f), (0.44f, 0.15f) })
                {
                    root.AddChild(Part(new CylinderMesh { TopRadius = r - 0.02f, BottomRadius = r + 0.01f, Height = 0.08f }, Toon.Paint(new Color(1f, 0.9f, 0.3f)), new Vector3(0, y, 0)));
                }

                root.AddChild(Part(new SphereMesh { Radius = 0.12f, Height = 0.24f }, white, new Vector3(0, 0.84f, 0)));
                break;
            }
        }

        return root;
    }

    private static MeshInstance3D Part(Mesh mesh, Material material, Vector3 position, Vector3? rotationDegrees = null, Vector3? scale = null) => new()
    {
        Mesh = mesh,
        MaterialOverride = material,
        Position = position,
        RotationDegrees = rotationDegrees ?? Vector3.Zero,
        Scale = scale ?? Vector3.One,
    };
}
