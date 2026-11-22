using System.Text;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Writes errors to a text file friends can send after a playtest: C# exceptions (Godot catches those thrown in
/// callbacks and reports them as errors), engine and script errors, and anything that would take the game down.
/// One file per session that had an error, in <c>user://crash-logs</c>, with the game version, the computer and
/// the last lines of output before each error. Nothing is written in a session without errors.
/// </summary>
public static partial class CrashLog
{
    private const int MaxEntries = 60;
    private const int MaxFiles = 20;
    private const int ContextLines = 25;

    private static readonly object Gate = new();
    private static readonly Queue<string> Recent = new();
    private static readonly Dictionary<string, int> Seen = [];
    private static string _directory = "";
    private static string _header = "";
    private static string? _file;
    private static int _entries;
    private static bool _installed;

    /// <summary>The folder with the logs (exists once anything was written).</summary>
    public static string Directory => _directory;

    /// <summary>How many logs there are in the folder.</summary>
    public static int Count => System.IO.Directory.Exists(_directory) ? System.IO.Directory.GetFiles(_directory, "crash-*.txt").Length : 0;

    /// <summary>Starts listening. Call once, on the main thread, early in the game's start-up.</summary>
    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        _directory = ProjectSettings.GlobalizePath("user://crash-logs");
        _header = BuildHeader();
        TrimOldFiles();

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("Unhandled exception (the game stopped)", e.ExceptionObject?.ToString() ?? "?", flush: true);
        TaskScheduler.UnobservedTaskException += (_, e) => Write("Unobserved task exception", e.Exception.ToString());
        OS.AddLogger(new ErrorLogger());
    }

    /// <summary>Records an error the game caught itself but wants in the log.</summary>
    public static void Write(string kind, string text, bool flush = false)
    {
        lock (Gate)
        {
            if (_entries >= MaxEntries || string.IsNullOrEmpty(_directory)) return;

            // The same error every frame would fill the file: note repeats once, then count them.
            string key = kind + "|" + (text.Length > 300 ? text[..300] : text);
            Seen[key] = Seen.TryGetValue(key, out int n) ? n + 1 : 1;
            if (Seen[key] > 1)
            {
                if (Seen[key] is 2 or 10 or 100 or 1000) Append($"[{Now()}] (the error above \"{FirstLine(text)}\" has now happened {Seen[key]} times)\n\n");
                return;
            }

            _entries++;
            var entry = new StringBuilder();
            entry.Append('[').Append(Now()).Append("] ").AppendLine(kind);
            entry.AppendLine(text.TrimEnd());
            if (Recent.Count > 0)
            {
                entry.AppendLine("--- last output before this ---");
                foreach (string line in Recent) entry.AppendLine(line);
            }

            entry.AppendLine();
            Append(entry.ToString());
        }
    }

    /// <summary>Opens the folder in the file manager (creating it if needed).</summary>
    public static void OpenFolder()
    {
        System.IO.Directory.CreateDirectory(_directory);
        OS.ShellShowInFileManager(_directory, true);
    }

    private static void Remember(string line)
    {
        lock (Gate)
        {
            Recent.Enqueue(line.TrimEnd());
            while (Recent.Count > ContextLines) Recent.Dequeue();
        }
    }

    private static void Append(string text)
    {
        try
        {
            if (_file == null)
            {
                System.IO.Directory.CreateDirectory(_directory);
                _file = Path.Combine(_directory, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
                File.WriteAllText(_file, _header);
            }

            File.AppendAllText(_file, text);
        }
        catch (IOException)
        {
            // Nowhere to write: give up quietly rather than make things worse.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string BuildHeader()
    {
        var header = new StringBuilder();
        header.AppendLine("CrashCade error log");
        header.AppendLine($"Started:  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        header.AppendLine($"Version:  {ProjectSettings.GetSetting("application/config/version")} (protocol {CrashCade.Net.Protocol.Version})");
        header.AppendLine($"Godot:    {Engine.GetVersionInfo()["string"]}");
        header.AppendLine($"System:   {OS.GetName()} {OS.GetVersion()}, {OS.GetProcessorName()} ({OS.GetProcessorCount()} threads)");
        header.AppendLine($"Graphics: {RenderingServer.GetVideoAdapterName()} ({RenderingServer.GetVideoAdapterVendor()}), {RenderingServer.GetVideoAdapterApiVersion()}");
        header.AppendLine($"Screen:   {DisplayServer.ScreenGetSize()} @ {DisplayServer.ScreenGetRefreshRate():0} Hz");
        header.AppendLine($"Engine log: {ProjectSettings.GlobalizePath("user://logs/godot.log")}");
        header.AppendLine(new string('=', 60));
        header.AppendLine();
        return header.ToString();
    }

    private static void TrimOldFiles()
    {
        try
        {
            if (!System.IO.Directory.Exists(_directory)) return;
            foreach (string old in System.IO.Directory.GetFiles(_directory, "crash-*.txt").OrderByDescending(f => f).Skip(MaxFiles - 1))
            {
                File.Delete(old);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string Now() => DateTime.Now.ToString("HH:mm:ss.fff");

    private static string FirstLine(string text)
    {
        int end = text.IndexOf('\n');
        string line = end < 0 ? text : text[..end];
        return line.Length > 120 ? line[..120] + "…" : line.TrimEnd();
    }

    /// <summary>Godot's hook for everything it prints. Can be called from any thread, so it only queues and writes.</summary>
    private sealed partial class ErrorLogger : Logger
    {
        public override void _LogMessage(string message, bool error)
        {
            // Errors arrive through _LogError; plain output is only kept as context for them.
            Remember(message);
        }

        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType,
            Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            // Warnings only go into the context lines.
            var type = (ErrorType)errorType;
            string what = string.IsNullOrEmpty(rationale) ? code : $"{rationale}\n{code}";
            if (type == ErrorType.Warning)
            {
                Remember($"WARNING: {FirstLine(what)} ({file}:{line})");
                return;
            }

            var text = new StringBuilder(what.Trim());
            text.Append($"\n  at {function} ({file}:{line})");
            foreach (ScriptBacktrace backtrace in scriptBacktraces)
            {
                if (!backtrace.IsEmpty()) text.Append('\n').Append(backtrace.Format());
            }

            Write(type == ErrorType.Shader ? "Shader error" : type == ErrorType.Script ? "Script error" : "Error", text.ToString());
        }
    }
}
