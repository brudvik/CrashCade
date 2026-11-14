using System.Text.Json;
using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Saves tuning values as JSON. When running from the editor they go to game/tuning.json so they can be
/// committed; an exported build reads and writes user://tuning.json instead.
/// </summary>
public static class TuningStore
{
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true, WriteIndented = true };

    public static string FilePath => ProjectSettings.GlobalizePath(OS.HasFeature("editor") ? "res://tuning.json" : "user://tuning.json");

    public static CarParams Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<CarParams>(File.ReadAllText(FilePath), Options) ?? new CarParams();
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"Kunne ikke lese {FilePath}: {e.Message}. Bruker standardverdier.");
        }

        return new CarParams();
    }

    public static void Save(CarParams parameters) =>
        File.WriteAllText(FilePath, JsonSerializer.Serialize(parameters, Options));
}
