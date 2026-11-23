using System.Buffers.Binary;
using System.Numerics;
using System.Reflection;
using System.Text;
using CrashCade.Sim;

namespace CrashCade.Net;

public static class Protocol
{
    /// <summary>Bump whenever a message layout changes; mismatched clients are turned away with a clear message.</summary>
    public const ushort Version = 15;
    public const int DefaultPort = 7777;
    public const int MaxPlayers = 8;
    public const int MaxNameLength = 16;

    /// <summary>
    /// The host sends snapshots, and players send their car, every this many ticks. 1 = 60 Hz: a few kB/s per
    /// player, and it keeps remote cars and race positions smooth.
    /// </summary>
    public const int SendInterval = 1;
}

public enum MessageType : byte
{
    // Player → host
    Hello = 1,
    SetReady = 2,
    SetFillBots = 3,
    CarUpdate = 4,
    HitOn = 5,

    // Both ways: marbles dropped (player → host → everyone else).
    ItemDrop = 6,

    // Player → host: style points earned in the player's own game.
    ScoreEvent = 7,

    // Both ways: a rubber ball thrown (player → host → everyone else).
    BallThrown = 8,

    // Host → player
    Welcome = 10,
    Reject = 11,
    Lobby = 12,
    RaceStart = 13,
    Snapshot = 14,
}

/// <summary>Little-endian binary writer that reuses its buffer between messages.</summary>
public sealed class ByteWriter
{
    private byte[] _buffer = new byte[512];

    public byte[] Buffer => _buffer;
    public int Length { get; private set; }

    public ByteWriter Begin(MessageType type)
    {
        Length = 0;
        WriteByte((byte)type);
        return this;
    }

    public void WriteByte(byte value)
    {
        Ensure(1);
        _buffer[Length++] = value;
    }

    public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

    public void WriteUShort(ushort value)
    {
        Ensure(2);
        BinaryPrimitives.WriteUInt16LittleEndian(_buffer.AsSpan(Length), value);
        Length += 2;
    }

    public void WriteInt(int value)
    {
        Ensure(4);
        BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(Length), value);
        Length += 4;
    }

    public void WriteUInt(uint value)
    {
        Ensure(4);
        BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(Length), value);
        Length += 4;
    }

    public void WriteFloat(float value)
    {
        Ensure(4);
        BinaryPrimitives.WriteSingleLittleEndian(_buffer.AsSpan(Length), value);
        Length += 4;
    }

    public void WriteVector2(Vector2 value)
    {
        WriteFloat(value.X);
        WriteFloat(value.Y);
    }

    public void WriteString(string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        WriteUShort((ushort)bytes.Length);
        Ensure(bytes.Length);
        bytes.CopyTo(_buffer, Length);
        Length += bytes.Length;
    }

    private void Ensure(int extra)
    {
        if (Length + extra > _buffer.Length) Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, Length + extra));
    }
}

/// <summary>Reads what <see cref="ByteWriter"/> wrote. Throws on truncated data, which callers treat as a bad packet.</summary>
public sealed class ByteReader(byte[] data)
{
    private int _position;

    public byte ReadByte()
    {
        Require(1);
        return data[_position++];
    }

    public bool ReadBool() => ReadByte() != 0;

    public ushort ReadUShort()
    {
        Require(2);
        ushort v = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(_position));
        _position += 2;
        return v;
    }

    public int ReadInt()
    {
        Require(4);
        int v = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(_position));
        _position += 4;
        return v;
    }

    public uint ReadUInt()
    {
        Require(4);
        uint v = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(_position));
        _position += 4;
        return v;
    }

    public float ReadFloat()
    {
        Require(4);
        float v = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(_position));
        _position += 4;
        return v;
    }

    public Vector2 ReadVector2() => new(ReadFloat(), ReadFloat());

    public string ReadString()
    {
        int length = ReadUShort();
        Require(length);
        string s = Encoding.UTF8.GetString(data, _position, length);
        _position += length;
        return s;
    }

    private void Require(int count)
    {
        if (_position + count > data.Length) throw new InvalidDataException("Truncated packet.");
    }
}

/// <summary>Encodings shared by several messages.</summary>
public static class Codec
{
    private static readonly FieldInfo[] ParamFields = typeof(CarParams)
        .GetFields(BindingFlags.Public | BindingFlags.Instance)
        .Where(f => f.FieldType == typeof(float))
        .OrderBy(f => f.Name, StringComparer.Ordinal)
        .ToArray();

    // Fixed-point scales for the car state. A car state is 21 bytes on the wire instead of 50 as plain floats.
    private const float PositionScale = 32f;   // 3 cm steps, ±1024 m
    private const float VelocityScale = 256f;  // ±128 m/s
    private const float YawRateScale = 1000f;  // ±32 rad/s
    private const float TimerScale = 40f;      // 25 ms steps, up to 6.4 s
    private const float HeightScale = 200f;    // 5 mm steps
    private const float HeadingScale = 65536f / MathF.Tau;

    /// <summary>Position, motion and drift/boost state: everything another player needs to draw the car.</summary>
    public static void WriteCarState(this ByteWriter w, in CarState s, float steer)
    {
        w.WriteFixed(s.Position.X, PositionScale);
        w.WriteFixed(s.Position.Y, PositionScale);
        w.WriteFixed(s.Velocity.X, VelocityScale);
        w.WriteFixed(s.Velocity.Y, VelocityScale);
        float heading = s.Heading % MathF.Tau;
        if (heading < 0f) heading += MathF.Tau;
        w.WriteUShort((ushort)((int)MathF.Round(heading * HeadingScale) & 0xFFFF));
        w.WriteFixed(s.YawRate, YawRateScale);
        w.WriteByte((byte)((s.Drifting ? 1 : 0) | (s.DriftDirection < 0 ? 2 : 0)
            | (s.SkidTime > 0f ? 4 : 0) | (s.SpinTime > 0f ? 8 : 0) | (s.ProtectedTime > 0f ? 16 : 0)
            | (s.BubbleTime > 0f ? 32 : 0)));
        w.WriteByte((byte)((s.HornTime > 0f ? 1 : 0) | (s.MagnetTime > 0f ? 2 : 0)
            | (s.InkTime > 0f ? 4 : 0) | (s.ShrinkTime > 0f ? 8 : 0)));
        w.WriteTimer(s.DriftTime);
        w.WriteTimer(s.BoostTime);
        w.WriteByte((byte)(sbyte)Math.Clamp((int)MathF.Round(steer * 127f), -127, 127));
        w.WriteTimer(s.DizzyTime);
        w.WriteByte((byte)s.LastHit);
        w.WriteFixed(s.Height, HeightScale);
    }

    public static CarState ReadCarState(this ByteReader r, out float steer)
    {
        var s = new CarState
        {
            Position = new Vector2(r.ReadFixed(PositionScale), r.ReadFixed(PositionScale)),
            Velocity = new Vector2(r.ReadFixed(VelocityScale), r.ReadFixed(VelocityScale)),
            Heading = r.ReadUShort() / HeadingScale,
            YawRate = r.ReadFixed(YawRateScale),
        };
        byte flags = r.ReadByte();
        byte flags2 = r.ReadByte();
        s.Drifting = (flags & 1) != 0;
        s.DriftDirection = s.Drifting ? ((flags & 2) != 0 ? -1 : 1) : 0;
        s.DriftTime = r.ReadTimer();
        s.BoostTime = r.ReadTimer();
        steer = (sbyte)r.ReadByte() / 127f;
        s.DizzyTime = r.ReadTimer();
        s.LastHit = (HitKind)r.ReadByte();
        s.Height = Math.Clamp(r.ReadFixed(HeightScale), -5f, 20f);

        // Timers for other players' cars are only needed for show, so a flag is enough.
        s.SkidTime = (flags & 4) != 0 ? 0.1f : 0f;
        s.SpinTime = (flags & 8) != 0 ? 0.1f : 0f;
        s.ProtectedTime = (flags & 16) != 0 ? 0.1f : 0f;
        s.BubbleTime = (flags & 32) != 0 ? 0.1f : 0f;
        s.HornTime = (flags2 & 1) != 0 ? 0.1f : 0f;
        s.MagnetTime = (flags2 & 2) != 0 ? 0.1f : 0f;
        s.InkTime = (flags2 & 4) != 0 ? 0.1f : 0f;
        s.ShrinkTime = (flags2 & 8) != 0 ? 0.1f : 0f;
        return s;
    }

    /// <summary>A float as a signed 16-bit fixed-point number, clamped to what fits.</summary>
    private static void WriteFixed(this ByteWriter w, float value, float scale)
    {
        float scaled = float.IsFinite(value) ? MathF.Round(value * scale) : 0f;
        w.WriteUShort((ushort)(short)Math.Clamp(scaled, short.MinValue, short.MaxValue));
    }

    private static float ReadFixed(this ByteReader r, float scale) => (short)r.ReadUShort() / scale;

    /// <summary>A non-negative timer in one byte, 25 ms steps, clamped to 6.4 s.</summary>
    private static void WriteTimer(this ByteWriter w, float seconds) =>
        w.WriteByte((byte)Math.Clamp((int)MathF.Ceiling(float.IsFinite(seconds) ? seconds * TimerScale : 0f), 0, 255));

    private static float ReadTimer(this ByteReader r) => r.ReadByte() / TimerScale;

    public static void WriteHitEffect(this ByteWriter w, in HitEffect e)
    {
        w.WriteByte((byte)e.AttackerId);
        w.WriteByte((byte)e.VictimId);
        w.WriteByte((byte)e.Kind);
        w.WriteVector2(e.VelocityChange);
        w.WriteFloat(e.SkidTime);
        w.WriteFloat(e.SpinTime);
        w.WriteFloat(e.SpinRate);
        w.WriteFloat(e.DizzyTime);
        w.WriteFloat(e.StatusTime);
    }

    public static HitEffect ReadHitEffect(this ByteReader r)
    {
        int attacker = r.ReadByte();
        int victim = r.ReadByte();
        var kind = (HitKind)r.ReadByte();
        if (!Enum.IsDefined(kind)) throw new InvalidDataException("Unknown hit kind.");
        Vector2 dv = r.ReadVector2();
        float skid = Math.Clamp(r.ReadFloat(), 0f, 3f);
        float spinTime = Math.Clamp(r.ReadFloat(), 0f, 3f);
        float spinRate = Math.Clamp(r.ReadFloat(), -30f, 30f);
        float dizzy = Math.Clamp(r.ReadFloat(), 0f, 3f);
        float status = Math.Clamp(r.ReadFloat(), 0f, 15f);
        if (dv.Length() > 60f || float.IsNaN(dv.X) || float.IsNaN(dv.Y)) dv = Vector2.Zero;
        return new HitEffect(attacker, victim, kind, dv, skid, spinTime, spinRate, dizzy, float.IsFinite(status) ? status : 0f);
    }

    public static void WriteMarblePatch(this ByteWriter w, in MarblePatch patch, float lifetime)
    {
        w.WriteByte((byte)patch.Kind);
        w.WriteInt(patch.Id);
        w.WriteByte((byte)patch.OwnerId);
        w.WriteVector2(patch.Position);
        w.WriteFloat(patch.Radius);
        w.WriteFloat(lifetime);
        w.WriteFloat(patch.Level);
    }

    public static (DropKind Kind, int Id, int Owner, System.Numerics.Vector2 Position, float Radius, float Lifetime, float Level) ReadMarblePatch(this ByteReader r)
    {
        var kind = (DropKind)r.ReadByte();
        if (!Enum.IsDefined(kind)) throw new InvalidDataException("Unknown drop kind.");
        int id = r.ReadInt();
        int owner = r.ReadByte();
        System.Numerics.Vector2 position = r.ReadVector2();
        float radius = Math.Clamp(r.ReadFloat(), 0.2f, 6f);
        float lifetime = Math.Clamp(r.ReadFloat(), 0f, 30f);
        float level = r.ReadFloat();
        level = float.IsFinite(level) ? Math.Clamp(level, 0f, 20f) : 0f;
        if (float.IsNaN(position.X) || float.IsNaN(position.Y)) throw new InvalidDataException("Bad drop position.");
        return (kind, id, owner, position, radius, lifetime, level);
    }

    public static void WriteBall(this ByteWriter w, in RollingBall ball, float lifetime)
    {
        w.WriteInt(ball.Id);
        w.WriteByte((byte)ball.OwnerId);
        w.WriteFloat(ball.Distance);
        w.WriteFloat(ball.Lateral);
        w.WriteFloat(ball.Speed);
        w.WriteFloat(lifetime);
    }

    public static RollingBall ReadBall(this ByteReader r, out float lifetime)
    {
        int id = r.ReadInt();
        int owner = r.ReadByte();
        float distance = r.ReadFloat();
        float lateral = Math.Clamp(r.ReadFloat(), -50f, 50f);
        float speed = Math.Clamp(r.ReadFloat(), 0f, 120f);
        lifetime = Math.Clamp(r.ReadFloat(), 0f, 10f);
        if (!float.IsFinite(distance) || !float.IsFinite(lateral) || !float.IsFinite(speed)) throw new InvalidDataException("Bad ball.");
        return new RollingBall(id, owner, distance, lateral, speed, 0f, 0f);
    }

    /// <summary>A car's points this race and in the championship (style points to a quarter point).</summary>
    public static void WriteScore(this ByteWriter w, RaceCar car)
    {
        ScoreSheet s = car.Score;
        foreach (float points in s.Points) w.WriteByte((byte)Math.Clamp((int)MathF.Round(points * 4f), 0, 255));
        w.WriteByte((byte)Math.Clamp(s.Placement, 0, 255));
        w.WriteByte((byte)((s.Joker ? 1 : 0) | (s.DidNotFinish ? 2 : 0)));
        w.WriteFloat(car.SeriesTotal);
    }

    public static void SkipScore(this ByteReader r)
    {
        for (int i = 0; i < ScoreRules.KindCount + 2; i++) r.ReadByte();
        r.ReadFloat();
    }

    public static void ReadScore(this ByteReader r, RaceCar car)
    {
        ScoreSheet s = car.Score;
        for (int i = 0; i < s.Points.Length; i++) s.Points[i] = r.ReadByte() / 4f;
        s.Placement = r.ReadByte();
        byte flags = r.ReadByte();
        s.Joker = (flags & 1) != 0;
        s.DidNotFinish = (flags & 2) != 0;
        car.SeriesTotal = Math.Clamp(r.ReadFloat(), 0f, 10000f);
    }

    /// <summary>A car's look and class: colour, hat, pattern, sticker, wheels, class (one byte each).</summary>
    public static void WriteLook(this ByteWriter w, CarLook look)
    {
        w.WriteByte(look.Color);
        w.WriteByte((byte)look.Hat);
        w.WriteByte((byte)look.Pattern);
        w.WriteByte((byte)look.Sticker);
        w.WriteByte((byte)look.Wheels);
        w.WriteByte((byte)look.Class);
    }

    public static CarLook ReadLook(this ByteReader r) =>
        CarLook.From(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());

    /// <summary>The host's car tuning; each car's class is applied on top of it (<see cref="CarClasses"/>).</summary>
    public static void WriteCarParams(this ByteWriter w, CarParams p)
    {
        w.WriteByte((byte)ParamFields.Length);
        foreach (FieldInfo field in ParamFields) w.WriteFloat((float)field.GetValue(p)!);
    }

    public static CarParams ReadCarParams(this ByteReader r)
    {
        var p = new CarParams();
        int count = r.ReadByte();
        if (count != ParamFields.Length) throw new InvalidDataException("Car parameter layout mismatch.");
        foreach (FieldInfo field in ParamFields) field.SetValue(p, r.ReadFloat());
        return p;
    }
    public static void WriteTrackCode(this ByteWriter w, TrackCode code)
    {
        w.WriteByte((byte)code.Theme);
        w.WriteByte(code.Version);
        w.WriteUInt(code.Seed);
    }

    public static TrackCode ReadTrackCode(this ByteReader r) =>
        new((TrackTheme)Math.Min(r.ReadByte(), (byte)TrackTheme.Sandbox), r.ReadByte(), r.ReadUInt() & TrackCode.SeedMask);

    /// <summary>
    /// The whole track: code, width, control points and every feature. The host sends this rather than just the
    /// code, so players build exactly the host's track even if their generator differs, and a shared track need
    /// not be one this game could make itself.
    /// </summary>
    public static void WriteTrack(this ByteWriter w, Track track)
    {
        Vector2[] points = track.ControlPoints ?? throw new InvalidOperationException("Only tracks built from control points can be sent.");
        w.WriteTrackCode(track.Code);
        w.WriteFloat(track.HalfWidth * 2f);
        w.WriteUShort((ushort)points.Length);
        foreach (Vector2 p in points) w.WriteVector2(p);

        TrackFeatures f = track.Features;
        w.WriteByte((byte)f.ItemBoxRows.Count);
        foreach (ItemBoxRow row in f.ItemBoxRows)
        {
            w.WriteFloat(row.Distance);
            w.WriteByte((byte)row.Laterals.Length);
            foreach (float l in row.Laterals) w.WriteFloat(l);
        }

        w.WriteByte((byte)f.BoostPads.Count);
        foreach (BoostPad b in f.BoostPads) WriteFloats(w, b.Distance, b.Length, b.MinLateral, b.MaxLateral);
        w.WriteByte((byte)f.Ramps.Count);
        foreach (Ramp b in f.Ramps) WriteFloats(w, b.Distance, b.Depth, b.MinLateral, b.MaxLateral);
        w.WriteByte((byte)f.Narrowings.Count);
        foreach (Narrowing n in f.Narrowings) WriteFloats(w, n.Start, n.End, n.GapCenter, n.GapWidth, n.Taper);
        w.WriteByte((byte)f.Bridges.Count);
        foreach (Bridge b in f.Bridges) WriteFloats(w, b.Start, b.End, b.Center, b.Width);
        w.WriteByte((byte)f.Surfaces.Count);
        foreach (SurfacePatch s in f.Surfaces)
        {
            w.WriteByte((byte)s.Kind);
            WriteFloats(w, s.Distance, s.Length, s.MinLateral, s.MaxLateral);
        }

        w.WriteByte((byte)f.BallRanges.Count);
        foreach (TrackRange b in f.BallRanges) WriteFloats(w, b.Start, b.End);
        w.WriteBool(f.Crossing.HasValue);
        if (f.Crossing is { } c) WriteFloats(w, c.Distance, c.HalfDepth);
        w.WriteByte((byte)f.Drains.Count);
        foreach (Drain d in f.Drains) WriteFloats(w, d.Distance, d.Lateral, d.Radius);
        w.WriteByte((byte)f.Showers.Count);
        foreach (Shower s in f.Showers) WriteFloats(w, s.Start, s.End);
        w.WriteByte((byte)f.Overpasses.Count);
        foreach (Overpass o in f.Overpasses) WriteFloats(w, o.Center, o.LowerCenter, o.HalfLength, o.Ramp, o.Height);
        w.WriteByte((byte)f.Tunnels.Count);
        foreach (Tunnel tn in f.Tunnels) WriteFloats(w, tn.Start, tn.End);
        w.WriteByte((byte)f.Castles.Count);
        foreach (SandCastle sc in f.Castles) WriteFloats(w, sc.Distance, sc.Lateral);
        w.WriteByte((byte)f.Channels.Count);
        foreach (WaterChannel ch in f.Channels) WriteFloats(w, ch.Distance, ch.Width);
        w.WriteByte((byte)f.Diggers.Count);
        foreach (DiggerSpot dg in f.Diggers) WriteFloats(w, dg.Distance, dg.Length);
    }

    public static Track ReadTrack(this ByteReader r)
    {
        TrackCode code = r.ReadTrackCode();
        float width = r.ReadFloat();
        int count = r.ReadUShort();
        if (count is < 3 or > 512 || width is < 4f or > 40f) throw new InvalidDataException("Bad track.");
        var points = new Vector2[count];
        for (int i = 0; i < count; i++) points[i] = r.ReadVector2();

        var rows = new List<ItemBoxRow>();
        for (int i = r.ReadByte(); i > 0; i--)
        {
            float distance = r.ReadFloat();
            var laterals = new float[r.ReadByte()];
            for (int k = 0; k < laterals.Length; k++) laterals[k] = r.ReadFloat();
            rows.Add(new ItemBoxRow(distance, laterals));
        }

        var pads = new List<BoostPad>();
        for (int i = r.ReadByte(); i > 0; i--) pads.Add(new BoostPad(r.ReadFloat(), r.ReadFloat(), r.ReadFloat(), r.ReadFloat()));
        var ramps = new List<Ramp>();
        for (int i = r.ReadByte(); i > 0; i--) ramps.Add(new Ramp(r.ReadFloat(), r.ReadFloat(), r.ReadFloat(), r.ReadFloat()));
        var narrowings = new List<Narrowing>();
        for (int i = r.ReadByte(); i > 0; i--) narrowings.Add(new Narrowing(r.ReadFloat(), r.ReadFloat(), r.ReadFloat(), r.ReadFloat(), r.ReadFloat()));
        var bridges = new List<Bridge>();
        for (int i = r.ReadByte(); i > 0; i--) bridges.Add(new Bridge(r.ReadFloat(), r.ReadFloat(), r.ReadFloat(), r.ReadFloat()));
        var surfaces = new List<SurfacePatch>();
        for (int i = r.ReadByte(); i > 0; i--)
        {
            var kind = (SurfaceKind)Math.Min(r.ReadByte(), (byte)SurfaceKind.Soap);
            surfaces.Add(new SurfacePatch(kind, r.ReadFloat(), r.ReadFloat(), r.ReadFloat(), r.ReadFloat()));
        }

        var balls = new List<TrackRange>();
        for (int i = r.ReadByte(); i > 0; i--) balls.Add(new TrackRange(r.ReadFloat(), r.ReadFloat()));
        RailCrossing? crossing = r.ReadBool() ? new RailCrossing(r.ReadFloat(), r.ReadFloat()) : null;
        var drains = new List<Drain>();
        for (int i = r.ReadByte(); i > 0; i--) drains.Add(new Drain(r.ReadFloat(), Math.Clamp(r.ReadFloat(), -20f, 20f), Math.Clamp(r.ReadFloat(), 0.5f, 10f)));
        var showers = new List<Shower>();
        for (int i = r.ReadByte(); i > 0; i--) showers.Add(new Shower(r.ReadFloat(), r.ReadFloat()));
        var overpasses = new List<Overpass>();
        for (int i = r.ReadByte(); i > 0; i--)
        {
            overpasses.Add(new Overpass(r.ReadFloat(), r.ReadFloat(), Math.Clamp(r.ReadFloat(), 1f, 100f), Math.Clamp(r.ReadFloat(), 1f, 60f), Math.Clamp(r.ReadFloat(), 0f, 10f)));
        }

        var tunnels = new List<Tunnel>();
        for (int i = r.ReadByte(); i > 0; i--) tunnels.Add(new Tunnel(r.ReadFloat(), r.ReadFloat()));
        var castles = new List<SandCastle>();
        for (int i = r.ReadByte(); i > 0; i--) castles.Add(new SandCastle(r.ReadFloat(), Math.Clamp(r.ReadFloat(), -20f, 20f)));
        var channels = new List<WaterChannel>();
        for (int i = r.ReadByte(); i > 0; i--) channels.Add(new WaterChannel(r.ReadFloat(), Math.Clamp(r.ReadFloat(), 0.5f, 10f)));
        var diggers = new List<DiggerSpot>();
        for (int i = r.ReadByte(); i > 0; i--) diggers.Add(new DiggerSpot(r.ReadFloat(), Math.Clamp(r.ReadFloat(), 2f, 40f)));

        Track track = Track.FromControlPoints(points, width);
        track.Code = code;
        track.Features = new TrackFeatures
        {
            ItemBoxRows = rows,
            BoostPads = pads,
            Ramps = ramps,
            Narrowings = narrowings,
            Bridges = bridges,
            Surfaces = surfaces,
            BallRanges = balls,
            Crossing = crossing,
            Drains = drains,
            Showers = showers,
            Overpasses = overpasses,
            Tunnels = tunnels,
            Castles = castles,
            Channels = channels,
            Diggers = diggers,
        };
        return track;
    }

    private static void WriteFloats(ByteWriter w, params ReadOnlySpan<float> values)
    {
        foreach (float v in values) w.WriteFloat(v);
    }
}
