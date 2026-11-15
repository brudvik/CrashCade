using System.Diagnostics;
using CrashCade.Net;
using CrashCade.Sim;

// Dedicated CrashCade server: the same host logic the game runs when you press "Host", without a player.
// Usage: CrashCade.Server [--port 7777] [--laps 3] [--track toybox|kitchen|random-playroom|random-kitchen|KODE] [--cars 4] [--catch-up off|low|normal|high] [--no-bots]
int port = Protocol.DefaultPort;
var options = new ServerOptions();
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--port" when i + 1 < args.Length:
            port = int.Parse(args[++i]);
            break;
        case "--laps" when i + 1 < args.Length:
            options.Laps = int.Parse(args[++i]);
            break;
        case "--track" when i + 1 < args.Length:
            options.Track = TrackSelection.Parse(args[++i]) ?? throw new ArgumentException($"Ukjent bane: {args[i]}");
            break;
        case "--cars" when i + 1 < args.Length:
            options.BotFillTarget = Math.Clamp(int.Parse(args[++i]), 1, Protocol.MaxPlayers);
            break;
        case "--catch-up" when i + 1 < args.Length:
            options.CatchUpLevel = Enum.TryParse(args[++i], ignoreCase: true, out CatchUpLevel level) && Enum.IsDefined(level) ? level : throw new ArgumentException($"Ukjent innhenting: {args[i]}");
            CatchUpPresets.Apply(options.CarParams, options.CatchUpLevel);
            break;
        case "--no-bots":
            options.FillWithBots = false;
            break;
        default:
            Console.Error.WriteLine($"Ukjent argument: {args[i]}");
            Console.Error.WriteLine("Bruk: CrashCade.Server [--port 7777] [--laps 3] [--track toybox|kitchen|random-playroom|random-kitchen|KODE] [--cars 4] [--catch-up off|low|normal|high] [--no-bots]");
            return 1;
    }
}

using var transport = new LiteNetServerTransport(port);
using var server = new RaceServer(transport, options);
string trackText = options.Track.Source == TrackSource.Random ? $"tilfeldig ({options.Track.Theme})" : options.Track.Next.ToString();
Console.WriteLine($"CrashCade-server lytter på UDP {transport.Port} ({options.Laps} runder, bane {trackText}, bots: {(options.FillWithBots ? $"fyller opp til {options.BotFillTarget} biler" : "av")}, innhenting: {options.CatchUpLevel}). Ctrl+C avslutter.");

var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

// Fixed 60 Hz loop; catches up if the machine stalls briefly, but never more than a few ticks at once.
var clock = Stopwatch.StartNew();
double next = 0;
int lastPlayers = -1;
while (!stop.IsCancellationRequested)
{
    double now = clock.Elapsed.TotalSeconds;
    if (now - next > 0.25) next = now;
    while (next <= now)
    {
        server.Tick();
        next += World.TickDelta;
    }

    if (server.PlayerCount != lastPlayers)
    {
        lastPlayers = server.PlayerCount;
        Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {lastPlayers} spiller(e) tilkoblet");
    }

    Thread.Sleep(1);
}

return 0;

