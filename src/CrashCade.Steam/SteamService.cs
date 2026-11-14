using System.Reflection;
using System.Runtime.InteropServices;
using Steamworks;

namespace CrashCade.Steam;

/// <summary>
/// Starts and stops the Steam API. The game works without Steam (offline and direct IP); Steam features
/// are simply unavailable then. Call <see cref="RunCallbacks"/> every frame.
/// </summary>
public static class SteamService
{
    /// <summary>
    /// Valve's public test app ("Spacewar"), free for development. Replace with CrashCade's own AppID once the
    /// Steam page exists. Friends will see "Playing Spacewar" until then.
    /// </summary>
    public const uint DevelopmentAppId = 480;

    private static bool _resolverInstalled;

    public static bool IsAvailable { get; private set; }
    public static string? Error { get; private set; }
    public static string PersonaName { get; private set; } = "";
    public static CSteamID LocalId { get; private set; }

    /// <summary>Extra folders to look for steam_api64.dll in, besides the folder of Steamworks.NET.dll.</summary>
    public static List<string> NativeSearchDirectories { get; } = [];

    public static bool Initialize(uint appId = DevelopmentAppId)
    {
        if (IsAvailable) return true;

        try
        {
            InstallNativeResolver();
            Environment.SetEnvironmentVariable("SteamAppId", appId.ToString());
            Environment.SetEnvironmentVariable("SteamGameId", appId.ToString());

            ESteamAPIInitResult result = SteamAPI.InitEx(out string message);
            if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
            {
                Error = result == ESteamAPIInitResult.k_ESteamAPIInitResult_NoSteamClient
                    ? "Steam kjører ikke. Start Steam for å bruke romkoder og invitasjoner."
                    : $"Steam kunne ikke startes: {message}";
                return false;
            }

            SteamNetworkingUtils.InitRelayNetworkAccess();
            PersonaName = SteamFriends.GetPersonaName();
            LocalId = SteamUser.GetSteamID();
            IsAvailable = true;
            Error = null;
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            Error = $"Fant ikke Steam-biblioteket (steam_api64.dll): {e.Message}";
            return false;
        }
    }

    public static void RunCallbacks()
    {
        if (IsAvailable) SteamAPI.RunCallbacks();
    }

    public static void Shutdown()
    {
        if (!IsAvailable) return;
        IsAvailable = false;
        SteamAPI.Shutdown();
    }

    /// <summary>
    /// Steamworks.NET imports "steam_api64". When the game is hosted by Godot the default search may not look
    /// next to the assembly, so point it there (and at any extra folders) explicitly.
    /// </summary>
    private static void InstallNativeResolver()
    {
        if (_resolverInstalled) return;
        _resolverInstalled = true;

        NativeLibrary.SetDllImportResolver(typeof(SteamAPI).Assembly, (name, assembly, path) =>
        {
            if (!name.Contains("steam_api", StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;

            string file = OperatingSystem.IsWindows() ? "steam_api64.dll" : OperatingSystem.IsMacOS() ? "libsteam_api.dylib" : "libsteam_api.so";
            foreach (string dir in CandidateDirectories(assembly))
            {
                string candidate = Path.Combine(dir, file);
                if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out IntPtr handle)) return handle;
            }

            return NativeLibrary.TryLoad(name, assembly, path, out IntPtr fallback) ? fallback : IntPtr.Zero;
        });
    }

    private static IEnumerable<string> CandidateDirectories(Assembly assembly)
    {
        if (!string.IsNullOrEmpty(assembly.Location)) yield return Path.GetDirectoryName(assembly.Location)!;
        string? ours = typeof(SteamService).Assembly.Location;
        if (!string.IsNullOrEmpty(ours)) yield return Path.GetDirectoryName(ours)!;
        foreach (string dir in NativeSearchDirectories) yield return dir;
        yield return AppContext.BaseDirectory;
    }
}
