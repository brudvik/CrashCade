using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using CrashCade.Sim;

// Draws many generated tracks on one HTML page (one SVG each), to eyeball the generator quickly.
// Usage: dotnet run --project tools/TrackGallery -- [--theme playroom|kitchen|bathroom|sandbox|all] [--count 48] [--start 1] [--out tracks.html] [CODE ...]
var theme = "both";
int count = 48;
uint start = 1;
string output = "tracks.html";
var codes = new List<TrackCode>();
if (args.Contains("--stats"))
{
    const uint statSeeds = 40;
    foreach (TrackTheme t in new[] { TrackTheme.Playroom, TrackTheme.Kitchen, TrackTheme.Bathroom, TrackTheme.Sandbox })
    {
        var reasons = new Dictionary<string, int>();
        int tries = 0;
        var clockStats = Stopwatch.StartNew();
        for (uint s = 1; s <= statSeeds; s++)
        {
            for (int a = 0; a < 400; a++)
            {
                tries++;
                if (TrackGenerator.TryGenerate(t, s * 7919u, a, why => reasons[why] = reasons.GetValueOrDefault(why) + 1) != null) break;
            }
        }

        int crossing = 0, curls = 0;
        for (uint s = 1; s <= statSeeds; s++)
        {
            Track built = TrackGenerator.Generate(t, s * 7919u);
            if (built.Features.Overpasses.Count == 0) continue;
            crossing++;
            if (Turns(built) > 1.5f) curls++;
        }

        Console.WriteLine($"{t}: {tries / (float)statSeeds:F1} attempts per track, {clockStats.ElapsedMilliseconds / (float)statSeeds:F0} ms per track, {crossing} of {statSeeds} cross ({curls} loops in loops)");
        foreach ((string why, int c) in reasons.OrderByDescending(r => r.Value).Take(12)) Console.WriteLine($"  {c,6}  {why}");
    }

    return 0;
}

for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--theme" when i + 1 < args.Length: theme = args[++i].ToLowerInvariant(); break;
        case "--count" when i + 1 < args.Length: count = int.Parse(args[++i]); break;
        case "--start" when i + 1 < args.Length: start = uint.Parse(args[++i]); break;
        case "--out" when i + 1 < args.Length: output = args[++i]; break;
        default:
            if (TrackCode.TryParse(args[i], out TrackCode? code)) codes.Add(code.Value);
            else
            {
                Console.Error.WriteLine($"Unknown argument: {args[i]}");
                return 1;
            }

            break;
    }
}

if (codes.Count == 0)
{
    codes.Add(TrackCode.Classic(TrackId.Toybox));
    codes.Add(TrackCode.Classic(TrackId.Kitchen));
    TrackTheme[] themes = theme switch
    {
        "playroom" => [TrackTheme.Playroom],
        "kitchen" => [TrackTheme.Kitchen],
        "bathroom" => [TrackTheme.Bathroom],
        "sandbox" => [TrackTheme.Sandbox],
        _ => [TrackTheme.Playroom, TrackTheme.Kitchen, TrackTheme.Bathroom, TrackTheme.Sandbox],
    };
    for (uint s = start; s < start + count; s++)
    {
        foreach (TrackTheme t in themes) codes.Add(TrackCode.Generated(t, s * 7919u));
    }
}

var html = new StringBuilder();
html.Append("<!doctype html><meta charset=utf-8><title>Track gallery</title><style>body{font:13px system-ui;background:#222;color:#ddd;margin:16px}"
    + ".g{display:flex;flex-wrap:wrap;gap:12px}.c{background:#2d2d2d;padding:8px;border-radius:6px}.c b{font-size:15px}</style><div class=g>");
var clock = Stopwatch.StartNew();
int fallbacks = 0;
int totalAttempts = 0;
int generated = 0;
foreach (TrackCode code in codes)
{
    var sw = Stopwatch.StartNew();
    Track track = TrackCatalog.Create(code);
    sw.Stop();
    int attempt = 0;
    if (!code.IsClassic)
    {
        while (attempt < 400 && TrackGenerator.TryGenerate(code.Theme, code.Seed, attempt) == null) attempt++;
        totalAttempts += attempt + 1;
        generated++;
    }
    if (track.Code != code) fallbacks++;
    List<string> problems = TrackValidator.Problems(track, requireStartStraight: !code.IsClassic);
    html.Append("<div class=c>").Append(Svg(track)).Append("<br><b>").Append(code).Append("</b> ")
        .Append(F(track.Length)).Append(" m, ").Append(Turns(track) > 1.5f ? "loop in loop, " : "").Append(sw.ElapsedMilliseconds).Append(" ms, try ").Append(attempt + 1);
    if (track.Code != code) html.Append(" <span style=color:#f66>FALLBACK</span>");
    foreach (string p in problems) html.Append("<br><span style=color:#f96>").Append(p).Append("</span>");
    html.Append("</div>");
}

html.Append("</div>");
File.WriteAllText(output, html.ToString());
Console.WriteLine($"{codes.Count} tracks in {clock.ElapsedMilliseconds} ms ({fallbacks} fallbacks, {(generated > 0 ? totalAttempts / (float)generated : 0):F1} attempts per track) → {Path.GetFullPath(output)}");
return 0;

// Whole turns the track makes in a lap: 1 for a loop, 0 for a figure-8, 2 for a loop with a loop inside.
static float Turns(Track track)
{
    float sum = 0f;
    ReadOnlySpan<Vector2> pts = track.Points;
    for (int i = 0; i < pts.Length; i++)
    {
        Vector2 d0 = pts[(i + 1) % pts.Length] - pts[i];
        Vector2 d1 = pts[(i + 2) % pts.Length] - pts[(i + 1) % pts.Length];
        sum += MathF.Atan2(d0.X * d1.Y - d0.Y * d1.X, Vector2.Dot(d0, d1));
    }

    return MathF.Abs(sum) / MathF.Tau;
}

static string F(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);

static string Svg(Track track)
{
    var a = TrackAnalysis.Of(track);
    const float pad = 25f;
    Vector2 min = a.BoundsMin - new Vector2(pad);
    Vector2 size = a.Size + new Vector2(pad * 2f);
    var sb = new StringBuilder();
    sb.Append($"<svg width=320 height={F(320f * size.Y / size.X)} viewBox='{F(min.X)} {F(min.Y)} {F(size.X)} {F(size.Y)}'>");
    sb.Append("<polygon fill=none stroke='#556' stroke-linejoin=round stroke-width='").Append(F(track.HalfWidth * 2f)).Append("' points='");
    foreach (Vector2 p in track.Points) sb.Append(F(p.X)).Append(',').Append(F(p.Y)).Append(' ');
    sb.Append("'/>");

    // The upper pass of each overpass drawn again on top, with a dark edge, so it reads as going over.
    foreach (Overpass o in track.Features.Overpasses)
    {
        Line(sb, track, o.Center - o.HalfLength, o.HalfLength * 2f, 0f, "#111", track.HalfWidth * 2f + 3f);
        Line(sb, track, o.Center - o.HalfLength, o.HalfLength * 2f, 0f, "#778", track.HalfWidth * 2f);
    }

    foreach (Tunnel tu in track.Features.Tunnels) Box(sb, track, tu.Start, tu.End - tu.Start, -track.HalfWidth - 3f, track.HalfWidth + 3f, "#863");

    // Straights in green under the features.
    foreach (TrackStretch s in a.Straights) Line(sb, track, s.Start, s.Length, 0f, "#3a5", 3f);

    TrackFeatures f = track.Features;
    foreach (BoostPad p in f.BoostPads) Box(sb, track, p.Distance, p.Length, p.MinLateral, p.MaxLateral, "#fc3");
    foreach (Ramp r in f.Ramps) Box(sb, track, r.Distance, r.Depth, r.MinLateral, r.MaxLateral, "#c63");
    foreach (Narrowing n in f.Narrowings)
    {
        Box(sb, track, n.Start, n.End - n.Start, -track.HalfWidth, n.GapCenter - n.GapWidth / 2f, "#a4f");
        Box(sb, track, n.Start, n.End - n.Start, n.GapCenter + n.GapWidth / 2f, track.HalfWidth, "#a4f");
    }

    foreach (Bridge b in f.Bridges)
    {
        Box(sb, track, b.Start, b.End - b.Start, -track.HalfWidth - 4f, track.HalfWidth + 4f, "#c33");
        Box(sb, track, b.Start, b.End - b.Start, b.MinLateral, b.MaxLateral, "#db8");
    }

    foreach (SurfacePatch s in f.Surfaces) Box(sb, track, s.Distance, s.Length, s.MinLateral, s.MaxLateral, s.Kind switch
    {
        SurfaceKind.Butter => "#ff8",
        SurfaceKind.Soap => "#bef",
        SurfaceKind.Grater => "#999",
        _ => "#a52",
    });
    foreach (ItemBoxRow row in f.ItemBoxRows) Box(sb, track, row.Distance - 1f, 2f, -track.HalfWidth, track.HalfWidth, "#3cf");
    foreach (TrackRange r in f.BallRanges) Line(sb, track, r.Start, r.End - r.Start, track.HalfWidth + 3f, "#f8c", 2f);
    foreach (WaterChannel ch in f.Channels) Box(sb, track, ch.Distance - ch.Width / 2f, ch.Width, -track.HalfWidth, track.HalfWidth, "#39f");
    foreach (DiggerSpot dg in f.Diggers) Box(sb, track, dg.Distance - dg.Length / 2f, dg.Length, -track.HalfWidth, track.HalfWidth, "#fa0");
    foreach (SandCastle sc in f.Castles)
    {
        (Vector2 cp, Vector2 ct) = track.SampleAt(sc.Distance);
        Vector2 cq = cp + new Vector2(-ct.Y, ct.X) * sc.Lateral;
        sb.Append($"<circle cx={F(cq.X)} cy={F(cq.Y)} r=2.5 fill='#eda'/>");
    }

    if (f.Crossing is { } c)
    {
        (Vector2 p, Vector2 t) = track.SampleAt(c.Distance);
        var n = new Vector2(-t.Y, t.X) * TrackValidator.RailReach;
        sb.Append($"<line x1={F(p.X - n.X)} y1={F(p.Y - n.Y)} x2={F(p.X + n.X)} y2={F(p.Y + n.Y)} stroke='#999' stroke-width=2 stroke-dasharray='3 2'/>");
    }

    (Vector2 s0, Vector2 t0) = track.SampleAt(0f);
    var n0 = new Vector2(-t0.Y, t0.X) * track.HalfWidth;
    sb.Append($"<line x1={F(s0.X - n0.X)} y1={F(s0.Y - n0.Y)} x2={F(s0.X + n0.X)} y2={F(s0.Y + n0.Y)} stroke='#fff' stroke-width=3/>");
    (Vector2 podium, _) = a.OpenInfieldSpot();
    sb.Append($"<circle cx={F(podium.X)} cy={F(podium.Y)} r=6 fill='#fd4'/>");
    sb.Append("</svg>");
    return sb.ToString();
}

static void Box(StringBuilder sb, Track track, float d, float length, float min, float max, string color)
{
    sb.Append("<polygon fill='").Append(color).Append("' points='");
    for (float s = 0f; s <= length; s += MathF.Max(1f, length / 8f)) Pt(sb, track, d + s, min);
    Pt(sb, track, d + length, min);
    Pt(sb, track, d + length, max);
    for (float s = length; s >= 0f; s -= MathF.Max(1f, length / 8f)) Pt(sb, track, d + s, max);
    sb.Append("'/>");
}

static void Line(StringBuilder sb, Track track, float d, float length, float lateral, string color, float width)
{
    sb.Append("<polyline fill=none stroke='").Append(color).Append("' stroke-width='").Append(F(width)).Append("' points='");
    for (float s = 0f; s <= length; s += 3f) Pt(sb, track, d + s, lateral);
    sb.Append("'/>");
}

static void Pt(StringBuilder sb, Track track, float d, float lateral)
{
    (Vector2 p, Vector2 t) = track.SampleAt(d);
    Vector2 q = p + new Vector2(-t.Y, t.X) * lateral;
    sb.Append(F(q.X)).Append(',').Append(F(q.Y)).Append(' ');
}
