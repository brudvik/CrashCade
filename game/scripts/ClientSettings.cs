using System.Text.Json;
using Godot;

namespace CrashCade.Game;

/// <summary>The player's own settings: name, last address, language, sound, display and keys. Saved as JSON in user://.</summary>
public sealed class ClientSettings
{
    private static readonly string FilePath = ProjectSettings.GlobalizePath("user://client.json");

    public string Name { get; set; } = "";
    public string Address { get; set; } = "127.0.0.1";

    /// <summary>"no" or "en" when the player has chosen; null = follow the computer's language.</summary>
    public string? Language { get; set; }

    public float MasterVolume { get; set; } = 1f;
    public float MusicVolume { get; set; } = 0.8f;
    public float SfxVolume { get; set; } = 1f;
    public bool MusicOn { get; set; } = true;

    /// <summary>Recorded engines, knocks and clicks (true) or the synthesised ones.</summary>
    public bool RecordedSounds { get; set; } = true;

    public bool Fullscreen { get; set; }
    public string Resolution { get; set; } = "1600x900";
    public bool VSync { get; set; } = true;
    public bool ShowFps { get; set; }
    public bool CameraShake { get; set; } = true;

    /// <summary>Graphics quality: 0 low (no outlines or shadows, lower 3D resolution), 1 medium, 2 high.</summary>
    public int Graphics { get; set; } = 2;

    /// <summary>The race camera: a <see cref="CameraView"/> (0 from above, 1 from behind, 2 driver's view).</summary>
    public int Camera { get; set; }

    /// <summary>"Slik spiller du" has been shown before a first race.</summary>
    public bool SeenHowTo { get; set; }

    /// <summary>Races per championship: 1, 3 or 5.</summary>
    public int SeriesLength { get; set; } = 3;

    /// <summary>How much help those behind get, offline and when hosting: a <see cref="CrashCade.Sim.CatchUpLevel"/> (0 little, 1 normal, 2 a lot, 3 off).</summary>
    public int CatchUp { get; set; } = 1;

    /// <summary>Cars in a race, offline and when hosting (bots fill up to it): 1 (drive alone) to 8.</summary>
    public int CarCount { get; set; } = 4;

    /// <summary>Everything the player has done, for trophies and the hats they unlock.</summary>
    public PlayerStats Stats { get; set; } = new();

    /// <summary>The player's best lap on each track, by track code (e.g. "K1-7KQ2MX" or "L0-000000").</summary>
    public Dictionary<string, float> BestLaps { get; set; } = [];

    /// <summary>The car's colour (palette index) and hat (a <see cref="CrashCade.Sim.HatKind"/>).</summary>
    public int CarColor { get; set; }
    public int Hat { get; set; }

    /// <summary>Garage: a <see cref="CrashCade.Sim.PaintPattern"/>, <see cref="CrashCade.Sim.StickerKind"/>, <see cref="CrashCade.Sim.WheelStyle"/> and <see cref="CrashCade.Sim.CarClass"/>.</summary>
    public int Pattern { get; set; }
    public int Sticker { get; set; }
    public int Wheels { get; set; }
    public int CarClass { get; set; }

    /// <summary>When races are run, offline and when hosting: a <see cref="CrashCade.Sim.TimeOfDay"/> (0 day, 1 night, 2 random).</summary>
    public int TimeOfDay { get; set; }

    /// <summary>The look the player chose, kept inside the palette and the hat list.</summary>
    public CrashCade.Sim.CarLook Look => Unlocks.Allowed(CrashCade.Sim.CarLook.From(
        Byte(CarColor), Byte(Hat), Byte(Pattern), Byte(Sticker), Byte(Wheels), Byte(CarClass)), Stats);

    private static byte Byte(int value) => (byte)Math.Clamp(value, 0, 255);

    /// <summary>Stores a look chosen in the menu or the garage.</summary>
    public void SetLook(CrashCade.Sim.CarLook look)
    {
        CarColor = look.Color;
        Hat = (int)look.Hat;
        Pattern = (int)look.Pattern;
        Sticker = (int)look.Sticker;
        Wheels = (int)look.Wheels;
        CarClass = (int)look.Class;
    }

    /// <summary>
    /// The track choice offline and when hosting, as the menu lists it: 0 Lekerommet, 1 Kjøkkenet (the classics,
    /// same numbers as <see cref="CrashCade.Sim.TrackId"/>), 2 random playroom, 3 random kitchen, 4 a track code,
    /// 5 random bathroom (appended, so saved settings keep their meaning; the menu lists it before the code).
    /// </summary>
    public int Track { get; set; }

    /// <summary>The track code for choice 4 (e.g. "L1-7KQ2MX").</summary>
    public string? TrackCode { get; set; }

    /// <summary>Track codes the player saved to drive again, newest first.</summary>
    public List<string> SavedTracks { get; set; } = [];

    public const int MaxSavedTracks = 30;

    /// <summary>How strong the bots are, offline and when hosting: 0 easy, 1 normal, 2 hard.</summary>
    public int BotDifficulty { get; set; } = 1;

    /// <summary>The player's own names for the bots, by bot index; null or empty = the default in the current language.</summary>
    public string?[]? BotNames { get; set; }

    /// <summary>The player's name for bot <paramref name="index"/>, or null.</summary>
    public string? BotName(int index) =>
        BotNames != null && index < BotNames.Length && !string.IsNullOrWhiteSpace(BotNames[index]) ? BotNames[index]!.Trim() : null;

    /// <summary>Keyboard bindings (action → physical key codes); null = defaults.</summary>
    public Dictionary<string, long[]>? Keys { get; set; }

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
