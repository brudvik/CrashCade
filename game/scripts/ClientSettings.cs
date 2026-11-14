using System.Text.Json;
using Godot;

namespace CrashCade.Game;

/// <summary>Remembers the player's name and the last address they joined.</summary>
public sealed class ClientSettings
{
    private static readonly string FilePath = ProjectSettings.GlobalizePath("user://client.json");

    public string Name { get; set; } = "";
    public string Address { get; set; } = "127.0.0.1";

    public static ClientSettings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(FilePath)) ?? new ClientSettings();
        }
        catch (Exception e)
        {
            GD.PushWarning($"Kunne ikke lese {FilePath}: {e.Message}");
        }

        return new ClientSettings();
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e)
        {
            GD.PushWarning($"Kunne ikke lagre {FilePath}: {e.Message}");
        }
    }
}
