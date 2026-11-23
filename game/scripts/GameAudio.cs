using Godot;

namespace CrashCade.Game;

/// <summary>
/// All audio: music, one-shot effects and an engine + tyre squeal per car. With <see cref="Recorded"/> (the
/// default) engines play recorded loops (<c>assets/sfx/engine</c>, six steps from idle to high revs) and
/// knocks and clicks are recorded sounds (Kenney, <c>assets/sfx</c>); otherwise everything is synthesised
/// (<see cref="Synth"/>), which is also the fallback if the files are missing.
/// Uses two buses ("Music" and "Sfx") so music can be muted on its own.
/// </summary>
public partial class GameAudio : Node
{
    private const string MusicBus = "Music";
    private const string SfxBus = "Sfx";

    private readonly Dictionary<CarVisual, CarSound> _cars = [];
    private readonly List<AudioStreamPlayer3D> _pool3D = [];
    private readonly List<AudioStreamPlayer> _pool2D = [];
    private readonly Random _rng = new();

    private AudioStreamWav _bonk = null!, _boing = null!, _crash = null!, _whoosh = null!, _skid = null!;
    private AudioStreamWav _click = null!, _ding = null!, _fanfare = null!, _cheer = null!, _beep = null!, _go = null!;
    private AudioStreamWav _bell = null!, _horn = null!, _rattle = null!, _pickup = null!, _splash = null!, _pop = null!;
    private AudioStreamWav _zap = null!, _magnet = null!;
    private AudioStreamWav[] _carHorns = [];
    private AudioStreamPlayer _music = null!;
    private bool _musicMuted;
    private float _musicVolume = -15f;

    public static GameAudio? Instance { get; private set; }

    /// <summary>Recorded engines, knocks and clicks (settings → Lyd); false = the synthesised ones.</summary>
    public static bool Recorded { get; set; } = true;

    // Recorded knocks and clicks, a few variants of each (empty if the files are missing).
    private AudioStream[] _punchHeavy = [], _punchMedium = [], _plateHeavy = [], _plateMedium = [], _plateLight = [];
    private AudioStream[] _softMedium = [], _softHeavy = [], _clicks = [];

    private AudioStream Pick(AudioStream[] variants) => variants[_rng.Next(variants.Length)];

    private static AudioStream[] LoadVariants(string folder, string name, int count, int first = 0) =>
        Enumerable.Range(first, count)
            .Select(i => $"res://assets/sfx/{folder}/{name}_{i:000}.ogg")
            .Where(path => ResourceLoader.Exists(path))
            .Select(path => GD.Load<AudioStream>(path))
            .ToArray();

    public bool MusicMuted => _musicMuted;

    public override void _Ready()
    {
        Instance = this;
        EnsureBus(MusicBus);
        EnsureBus(SfxBus);
        // Eight engines and a pile-up at once used to clip: a limiter on the master keeps the peaks clean.
        if (AudioServer.GetBusEffectCount(0) == 0) AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = -0.8f, PreGainDb = 0f, Release = 0.12f });

        _bonk = Synth.ToWav(Synth.Bonk());
        _boing = Synth.ToWav(Synth.Boing());
        _crash = Synth.ToWav(Synth.Crash());
        _whoosh = Synth.ToWav(Synth.Whoosh());
        _skid = Synth.ToWav(Synth.SkidLoop(), loop: true);
        _click = Synth.ToWav(Synth.Click());
        _ding = Synth.ToWav(Synth.Ding());
        _fanfare = Synth.ToWav(Synth.Fanfare());
        _cheer = Synth.ToWav(Synth.Cheer());
        _beep = Synth.ToWav(Synth.Beep(587f, 0.18f));
        _go = Synth.ToWav(Synth.Go());
        _bell = Synth.ToWav(Synth.Bell());
        _horn = Synth.ToWav(Synth.Horn());
        _rattle = Synth.ToWav(Synth.Rattle());
        _splash = Synth.ToWav(Synth.Splash());
        _pickup = Synth.ToWav(Synth.Pickup());
        _pop = Synth.ToWav(Synth.Pop());
        _zap = Synth.ToWav(Synth.Zap());
        _magnet = Synth.ToWav(Synth.Magnet());
        _carHorns = Enumerable.Range(0, Synth.CarHornCount).Select(i => Synth.ToWav(Synth.CarHorn(i))).ToArray();

        _punchHeavy = LoadVariants("impact", "impactPunch_heavy", 5);
        _punchMedium = LoadVariants("impact", "impactPunch_medium", 5);
        _plateHeavy = LoadVariants("impact", "impactPlate_heavy", 5);
        _plateMedium = LoadVariants("impact", "impactPlate_medium", 5);
        _plateLight = LoadVariants("impact", "impactPlate_light", 5);
        _softMedium = LoadVariants("impact", "impactSoft_medium", 5);
        _softHeavy = LoadVariants("impact", "impactSoft_heavy", 5);
        _clicks = LoadVariants("ui", "click", 5, first: 1);
        EngineLoops.Load();

        _music = new AudioStreamPlayer { Stream = LoadTheme() ?? Synth.ToWav(Synth.Music(), loop: true), Bus = MusicBus, VolumeDb = _musicVolume };
        AddChild(_music);
        // Not started here: the logo intro starts it on the impact (Main starts it when there is no intro),
        // or it would play while the game loads and then start over.
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Writes every synthesised sound to WAV files, for listening to them outside the game.</summary>
    public void DumpTo(string directory)
    {
        Directory.CreateDirectory(directory);
        var sounds = new Dictionary<string, AudioStreamWav>
        {
            ["bonk"] = _bonk, ["boing"] = _boing, ["crash"] = _crash, ["whoosh"] = _whoosh, ["skid"] = _skid,
            ["click"] = _click, ["ding"] = _ding, ["fanfare"] = _fanfare, ["cheer"] = _cheer, ["beep"] = _beep, ["go"] = _go,
            ["bell"] = _bell, ["horn"] = _horn, ["rattle"] = _rattle, ["pickup"] = _pickup, ["splash"] = _splash, ["pop"] = _pop,
            ["zap"] = _zap, ["magnet"] = _magnet,
            ["music"] = Synth.ToWav(Synth.Music(), loop: true),
        };
        for (int i = 0; i < _carHorns.Length; i++) sounds[$"car-horn-{i}"] = _carHorns[i];
        foreach ((string name, AudioStreamWav wav) in sounds) wav.SaveToWav(Path.Combine(directory, name + ".wav"));
    }

    /// <summary>The game's theme song, "CrashCade Theme" by Kjell Arne Brudvik. Null if the file is missing.</summary>
    private const string ThemePath = "res://assets/music/ka-brudvik-crashcade-theme.mp3";

    private static AudioStream? LoadTheme()
    {
        if (!ResourceLoader.Exists(ThemePath)) return null;
        var theme = GD.Load<AudioStream>(ThemePath);
        if (theme is AudioStreamMP3 mp3) mp3.Loop = true;
        GD.Print($"[CrashCade] Musikk: {ThemePath.GetFile()} ({theme.GetLength():0} s)");
        return theme;
    }

    public void ToggleMusic() => SetMusicOn(_musicMuted);

    public void SetMusicOn(bool on)
    {
        _musicMuted = !on;
        AudioServer.SetBusMute(AudioServer.GetBusIndex(MusicBus), _musicMuted);
    }

    /// <summary>Volumes from the settings, 0–1 each.</summary>
    public void ApplyVolumes(float master, float music, float sfx, bool musicOn)
    {
        SetBusVolume("Master", master);
        SetBusVolume(MusicBus, music);
        SetBusVolume(SfxBus, sfx);
        SetMusicOn(musicOn);
    }

    private static void SetBusVolume(string bus, float volume)
    {
        int index = AudioServer.GetBusIndex(bus);
        if (index < 0) return;
        AudioServer.SetBusVolumeDb(index, Mathf.LinearToDb(Mathf.Max(volume, 0.0001f)));
        if (bus != MusicBus) AudioServer.SetBusMute(index, volume <= 0.001f);
    }

    /// <summary>A little quieter during races than in menus (but still clearly there over the engines).</summary>
    public void SetMusicForRace(bool racing, float delta)
    {
        float target = racing ? -15.5f : -13.5f;
        _musicVolume = Mathf.Lerp(_musicVolume, target, 1f - Mathf.Exp(-2f * delta));
        _music.VolumeDb = _musicVolume;
    }

    public void Click()
    {
        if (Recorded && _clicks.Length > 0) Play2D(Pick(_clicks), -4f, 1f + (_rng.NextSingle() - 0.5f) * 0.08f);
        else Play2D(_click, -6f, 1f + (_rng.NextSingle() - 0.5f) * 0.1f);
    }
    public void CountdownBeep() => Play2D(_beep, -4f);
    public void Go() => Play2D(_go, -2f);
    public void Lap() => Play2D(_ding, -4f);
    public void Finish() => Play2D(_fanfare, -3f);
    public void Cheer() => Play2D(_cheer, -1f, 0.95f + _rng.NextSingle() * 0.1f);

    public void Impact(Vector3 position, float strength, CrashCade.Sim.HitKind kind)
    {
        if (Recorded && _punchHeavy.Length > 0 && _plateMedium.Length > 0 && _softMedium.Length > 0)
        {
            RecordedImpact(position, strength, kind);
            return;
        }

        float pitch = 0.9f + _rng.NextSingle() * 0.25f;
        float volume = Mathf.Lerp(-10f, 0f, Mathf.Clamp(strength / 15f, 0f, 1f));
        switch (kind)
        {
            case CrashCade.Sim.HitKind.Spin:
            case CrashCade.Sim.HitKind.Pit:
                PlayAt(_boing, position, -1f, 0.8f + _rng.NextSingle() * 0.2f);
                PlayAt(_whoosh, position, -4f, 1.3f);
                break;
            case CrashCade.Sim.HitKind.HeadOn:
            case CrashCade.Sim.HitKind.WallSlam:
                PlayAt(_crash, position, 0f, pitch * 0.9f);
                break;
            case CrashCade.Sim.HitKind.Bump:
            case CrashCade.Sim.HitKind.RearPush:
                PlayAt(_bonk, position, -5f, pitch);
                break;
            default:
                PlayAt(strength > 9f ? _crash : _rng.NextSingle() < 0.5f ? _bonk : _boing, position, volume, pitch);
                break;
        }
    }

    /// <summary>
    /// Knocks from recordings: a body thump and a plastic clatter layered (toy cars), a little higher pitched than
    /// real life, with the cartoon boing kept for spins.
    /// </summary>
    private void RecordedImpact(Vector3 position, float strength, CrashCade.Sim.HitKind kind)
    {
        float pitch = 1.05f + _rng.NextSingle() * 0.2f;
        float volume = Mathf.Lerp(-10f, 0f, Mathf.Clamp(strength / 15f, 0f, 1f));
        switch (kind)
        {
            case CrashCade.Sim.HitKind.Spin:
            case CrashCade.Sim.HitKind.Pit:
                PlayAt(Pick(_softHeavy.Length > 0 ? _softHeavy : _softMedium), position, -2f, pitch);
                PlayAt(_boing, position, -5f, 0.8f + _rng.NextSingle() * 0.2f);
                PlayAt(_whoosh, position, -6f, 1.3f);
                break;
            case CrashCade.Sim.HitKind.HeadOn:
            case CrashCade.Sim.HitKind.WallSlam:
                PlayAt(Pick(_punchHeavy), position, 0f, pitch * 0.95f);
                PlayAt(Pick(_plateHeavy.Length > 0 ? _plateHeavy : _plateMedium), position, -3f, pitch);
                break;
            case CrashCade.Sim.HitKind.Bump:
            case CrashCade.Sim.HitKind.RearPush:
                PlayAt(Pick(_softMedium), position, -3f, pitch);
                PlayAt(Pick(_plateLight.Length > 0 ? _plateLight : _plateMedium), position, -8f, pitch);
                break;
            default:
                PlayAt(Pick(strength > 9f ? _punchHeavy : _punchMedium.Length > 0 ? _punchMedium : _softMedium), position, volume, pitch);
                PlayAt(Pick(_plateMedium), position, volume - 4f, pitch);
                break;
        }
    }

    public void CrossingBell(Vector3 position) => PlayAt(_bell, position, -3f);
    public void TrainHorn(Vector3 position) => PlayAt(_horn, position, -2f);
    /// <summary>A boost went into the store: a short bright ding.</summary>
    public void BoostStored() => Play2D(_ding, -7f, 1.35f);

    public void Splash(Vector3 position) => PlayAt(_splash, position, -1f, 0.9f + _rng.NextSingle() * 0.2f);

    /// <summary>A soap bubble bursting (or being blown, at a lower pitch).</summary>
    public void Pop(Vector3 position, float pitch = 1f) => PlayAt(_pop, position, -2f, pitch * (0.92f + _rng.NextSingle() * 0.16f));

    /// <summary>A lump of butter dropped on the road.</summary>
    public void Splat(Vector3 position) => PlayAt(_splash, position, -8f, 1.6f);
    public void Marbles(Vector3 position) => PlayAt(_rattle, position, -3f, 0.9f + _rng.NextSingle() * 0.2f);
    public void Spring(Vector3 position) => PlayAt(_boing, position, -4f, 0.75f);
    /// <summary>The logo slamming in: a crash and a springy boing.</summary>
    public void IntroHit()
    {
        Play2D(_crash, -3f, 1.05f);
        Play2D(_boing, -6f, 0.85f);
    }

    /// <summary>The rush before the logo lands.</summary>
    public void IntroWhoosh() => Play2D(_whoosh, -4f, 1.25f);

    /// <summary>The toy car bonking into the logo.</summary>
    public void IntroBonk()
    {
        Play2D(_bonk, -2f, 1.2f);
        Play2D(_boing, -8f, 1.3f);
    }

    /// <summary>A sparkle as the shine sweeps over the logo.</summary>
    public void IntroShine() => Play2D(_ding, -9f, 1.5f);

    /// <summary>Holds the music back (the intro starts it on the impact).</summary>
    public void StopMusic() => _music.Stop();

    public void StartMusic()
    {
        if (!_music.Playing) _music.Play();
    }

    public void Pickup() => Play2D(_pickup, 0f);
    public void BallHit(Vector3 position) => PlayAt(_boing, position, -3f, 0.55f);

    /// <summary>A car's horn: which one depends on its hat. The local car's is heard at full volume.</summary>
    public void CarHorn(Vector3 position, int variant, bool local)
    {
        AudioStreamWav horn = _carHorns[Math.Clamp(variant, 0, _carHorns.Length - 1)];
        if (local) Play2D(horn, -4f);
        else PlayAt(horn, position, -1f);
    }

    public void Zap(Vector3 position) => PlayAt(_zap, position, -2f);
    public void Magnet(Vector3 position) => PlayAt(_magnet, position, -3f);

    public void Boost(Vector3 position) => PlayAt(_whoosh, position, -2f, 0.95f + _rng.NextSingle() * 0.1f);

    /// <summary>Gives every car on screen its own engine and squeal; the local car is heard without distance falloff.</summary>
    public void SyncCars(IReadOnlyList<CarVisual> visuals, CarVisual? local)
    {
        foreach (CarVisual gone in _cars.Keys.Where(v => !visuals.Contains(v)).ToList())
        {
            _cars[gone].Dispose();
            _cars.Remove(gone);
        }

        foreach (CarVisual visual in visuals)
        {
            if (!_cars.ContainsKey(visual)) _cars[visual] = new CarSound(visual, visual == local, _skid, SfxBus);
        }
    }

    public void UpdateCars(float delta)
    {
        foreach (CarSound sound in _cars.Values) sound.Update(delta);
    }

    public void StopCars() => SyncCars([], null);

    private void PlayAt(AudioStream stream, Vector3 position, float volumeDb, float pitch = 1f)
    {
        AudioStreamPlayer3D player = _pool3D.FirstOrDefault(p => !p.Playing) ?? NewPlayer3D();
        player.Stream = stream;
        player.GlobalPosition = position;
        player.VolumeDb = volumeDb;
        player.PitchScale = pitch;
        player.Play();
    }

    private void Play2D(AudioStream stream, float volumeDb, float pitch = 1f)
    {
        AudioStreamPlayer player = _pool2D.FirstOrDefault(p => !p.Playing) ?? NewPlayer2D();
        player.Stream = stream;
        player.VolumeDb = volumeDb;
        player.PitchScale = pitch;
        player.Play();
    }

    private AudioStreamPlayer3D NewPlayer3D()
    {
        var player = new AudioStreamPlayer3D { Bus = SfxBus, UnitSize = 25f, MaxDistance = 150f };
        AddChild(player);
        _pool3D.Add(player);
        return player;
    }

    private AudioStreamPlayer NewPlayer2D()
    {
        var player = new AudioStreamPlayer { Bus = SfxBus };
        AddChild(player);
        _pool2D.Add(player);
        return player;
    }

    private static void EnsureBus(string name)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        AudioServer.AddBus();
        int index = AudioServer.BusCount - 1;
        AudioServer.SetBusName(index, name);
        AudioServer.SetBusSend(index, "Master");
    }

    /// <summary>
    /// The recorded engine: six loops from idle to high revs (16-bit PCM, so the import keeps them uncompressed),
    /// with the pitch of each (its fundamental, measured) so neighbouring loops can be played in tune and blended.
    /// </summary>
    private static class EngineLoops
    {
        /// <summary>The loops as samples, or null if they could not be read (then the engine is synthesised).</summary>
        public static float[][]? Samples { get; private set; }

        /// <summary>Their sample rate.</summary>
        public static int Rate { get; private set; } = 44100;

        /// <summary>The fundamental of each loop in Hz (measured by autocorrelation).</summary>
        public static readonly float[] Pitch = [43.4f, 58.3f, 66.1f, 68.9f, 71.7f, 75.1f];

        public static void Load()
        {
            var loops = new float[Pitch.Length][];
            for (int i = 0; i < loops.Length; i++)
            {
                string path = $"res://assets/sfx/engine/engine_{i}.wav";
                if (!ResourceLoader.Exists(path) || GD.Load<AudioStreamWav>(path) is not { Format: AudioStreamWav.FormatEnum.Format16Bits } wav)
                {
                    GD.PushWarning($"Engine loop {path} missing or compressed: using the synthesised engine.");
                    return;
                }

                byte[] data = wav.Data;
                int channels = wav.Stereo ? 2 : 1;
                int frames = data.Length / (2 * channels);
                var samples = new float[frames];
                for (int f = 0; f < frames; f++) samples[f] = BitConverter.ToInt16(data, f * 2 * channels) / 32768f;
                loops[i] = samples;
                Rate = wav.MixRate;
            }

            Samples = loops;
        }
    }

    /// <summary>A car's engine (recorded loops or synthesised live; pitch follows speed) and its tyre squeal.</summary>
    private sealed class CarSound : IDisposable
    {
        private const int MixRate = 32000;

        // Where each recorded loop is playing (in its own samples).
        private readonly float[] _loopAt = new float[6];

        // Each car a touch higher or lower than the others, so a field of engines doesn't blur into one.
        private readonly float _detune;
        private float _buzzPhase, _buzzLow;

        private readonly CarVisual _car;
        private readonly AudioStreamPlayer3D _engine;
        private readonly AudioStreamPlayer3D _squeal;
        private readonly Random _rng = new();
        /// <summary>How loud the rolling sound on each surface is next to the engine (kept low so the music carries).</summary>
        private const float SurfaceLevel = 0.6f;

        private float _frequency = 55f;
        private float _phase, _phase2, _lowPass;
        private float _noise, _rumble, _click, _clickAt, _wobble;
        private readonly float[] _echo = new float[MixRate / 9];
        private int _echoIndex;
        private float _revTime;
        private float _squealVolume = -60f;

        public CarSound(CarVisual car, bool local, AudioStream skid, string bus)
        {
            _car = car;
            _detune = local ? 1f : 0.93f + (float)_rng.NextDouble() * 0.14f;
            var model = local ? AudioStreamPlayer3D.AttenuationModelEnum.Disabled : AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
            _engine = new AudioStreamPlayer3D
            {
                Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.12f },
                Bus = bus,
                AttenuationModel = model,
                UnitSize = 20f,
                MaxDistance = 140f,
                VolumeDb = local ? -9f : -6f,
            };
            _squeal = new AudioStreamPlayer3D
            {
                Stream = skid,
                Bus = bus,
                AttenuationModel = model,
                UnitSize = 20f,
                MaxDistance = 140f,
                VolumeDb = -60f,
            };
            car.AddChild(_engine);
            car.AddChild(_squeal);
            _engine.Play();
        }

        public void Update(float delta)
        {
            if (!IsInstanceValid(_car) || !IsInstanceValid(_engine)) return;
            float target = (55f + _car.Speed * 3.2f) * (_car.Boosting ? 1.18f : 1f);
            if (_car.Revving)
            {
                // Blipping the throttle on the grid.
                _revTime += delta;
                target = 95f + 45f * (0.5f + 0.5f * MathF.Sin(_revTime * 9f));
            }

            target *= _car.EnginePitch;
            _frequency = Mathf.Lerp(_frequency, target, 1f - Mathf.Exp(-8f * delta));
            FillEngine();

            float squealTarget = _car.Skidding && _car.Speed > 6f ? -10f : -60f;
            _squealVolume = Mathf.Lerp(_squealVolume, squealTarget, 1f - Mathf.Exp(-10f * delta));
            _squeal.VolumeDb = _squealVolume;
            _squeal.PitchScale = 0.9f + _car.Speed / 120f;
            if (_squealVolume > -50f && !_squeal.Playing) _squeal.Play();
            else if (_squealVolume <= -55f && _squeal.Playing) _squeal.Stop();
        }

        private void FillEngine()
        {
            if (_engine.GetStreamPlayback() is not AudioStreamGeneratorPlayback playback) return;
            int frames = playback.GetFramesAvailable();
            if (frames <= 0) return;

            float speedFactor = Mathf.Clamp(_car.Speed / 30f, 0f, 1.3f);
            float cutoff = 0.08f + speedFactor * 0.22f;
            float amplitude = (0.22f + speedFactor * 0.22f) * (_car.Revving ? 1.25f : 1f);
            RoadSound surface = _car.Surface;
            float roll = Mathf.Clamp(_car.Speed / 25f, 0f, 1.2f);
            // Deck planks pass under the wheels about every 1.3 m.
            float clickEvery = _car.Speed > 1f ? MixRate * 1.3f / _car.Speed : float.MaxValue;
            // The recorded engine: how far up the revs (0 idle … 1 flat out) picks the two loops to blend, and both
            // are played at the pitch that rev level should have, so the blend never goes out of tune.
            float[][]? loops = Recorded ? EngineLoops.Samples : null;
            int lower = 0;
            float blend = 0f;
            float rateLower = 1f, rateUpper = 1f;
            float gain = 0f;
            if (loops != null)
            {
                float revs = Mathf.Clamp((_frequency / _car.EnginePitch - 55f) / 140f, 0f, 1f);
                float step = revs * (loops.Length - 1);
                lower = Math.Min((int)step, loops.Length - 2);
                blend = step - lower;
                float natural = Mathf.Lerp(EngineLoops.Pitch[lower], EngineLoops.Pitch[lower + 1], blend);
                // A little higher than the real car (these are toys), rising further with speed, and per class.
                // The loops are recorded low (43–75 Hz), which on their own is a rumble: play them at the pitch the
                // synthesised engine has (≈55 Hz idle to 170+ Hz flat out, class and boost included), so the note
                // climbs clearly with speed. Blending by rev level keeps the loop's character right for that pitch.
                float pitch = MathF.Max(_frequency, natural) * _detune;
                float toSource = (float)EngineLoops.Rate / MixRate;
                rateLower = pitch / EngineLoops.Pitch[lower] * toSource;
                rateUpper = pitch / EngineLoops.Pitch[lower + 1] * toSource;
                gain = (0.38f + speedFactor * 0.25f) * (_car.Revving ? 1.2f : 1f);
            }

            var buffer = new Vector2[frames];
            for (int i = 0; i < frames; i++)
            {
                if (loops != null)
                {
                    float a = SampleLoop(loops[lower], ref _loopAt[lower], rateLower);
                    float b = SampleLoop(loops[lower + 1], ref _loopAt[lower + 1], rateUpper);
                    float engine = (a * (1f - blend) + b * blend) * gain;
                    // A thin layer of the synth's buzz on top for bite (the recordings are dull up high).
                    _buzzPhase += _frequency * _detune * 2f / MixRate;
                    if (_buzzPhase > 1000f) _buzzPhase -= 1000f;
                    float buzzSaw = 2f * (_buzzPhase - MathF.Floor(_buzzPhase)) - 1f;
                    _buzzLow += (buzzSaw - _buzzLow) * (0.25f + speedFactor * 0.25f);
                    engine += _buzzLow * (0.05f + speedFactor * 0.07f);
                    buffer[i] = Surface(engine, surface, roll, clickEvery);
                    continue;
                }

                _phase += _frequency / MixRate;
                _phase2 += _frequency * 0.5f / MixRate;
                if (_phase > 1000f) _phase -= 1000f;
                if (_phase2 > 1000f) _phase2 -= 1000f;
                float saw = 2f * (_phase - MathF.Floor(_phase)) - 1f;
                float sub = (_phase2 - MathF.Floor(_phase2)) < 0.5f ? 1f : -1f;
                float buzz = 2f * (_phase * 2.01f - MathF.Floor(_phase * 2.01f)) - 1f;
                float raw = saw * 0.45f + sub * 0.3f + buzz * 0.12f + (_rng.NextSingle() - 0.5f) * 0.06f;
                _lowPass += (raw - _lowPass) * cutoff;
                buffer[i] = Surface(_lowPass * amplitude, surface, roll, clickEvery);
            }

            playback.PushBuffer(buffer);
        }

        /// <summary>The next sample of a loop played at <paramref name="rate"/> source samples per output sample (linear interpolation, wrapping round).</summary>
        private static float SampleLoop(float[] loop, ref float at, float rate)
        {
            int n = loop.Length;
            int i = (int)at;
            float f = at - i;
            float v = loop[i % n] * (1f - f) + loop[(i + 1) % n] * f;
            at += rate;
            if (at >= n) at -= n;
            return v;
        }

        /// <summary>Adds the tyres on what they roll on (and the tunnel's echo) to the engine sample.</summary>
        private Vector2 Surface(float v, RoadSound surface, float roll, float clickEvery)
        {
            {
                // The tyres on what they roll on.
                float white = _rng.NextSingle() * 2f - 1f;
                switch (surface)
                {
                    case RoadSound.Deck:
                        _clickAt += 1f;
                        if (_clickAt >= clickEvery)
                        {
                            _clickAt = 0f;
                            _click = 1f;
                        }

                        _click *= 0.985f;
                        _rumble += (white - _rumble) * 0.03f;
                        v += (_click * white * 0.35f + _rumble * 0.6f) * roll * SurfaceLevel;
                        break;
                    case RoadSound.Slick:
                        _wobble += 7f / MixRate;
                        _noise += (white - _noise) * (0.02f + 0.03f * (0.5f + 0.5f * MathF.Sin(_wobble * MathF.Tau)));
                        v += _noise * 0.9f * roll * SurfaceLevel;
                        break;
                    case RoadSound.Sticky:
                        _rumble += (white - _rumble) * 0.008f;
                        v += _rumble * 1.4f * roll * SurfaceLevel;
                        break;
                    case RoadSound.Sand:
                        _noise += (white - _noise) * 0.5f;
                        v += (white - _noise) * 0.22f * roll * SurfaceLevel;
                        break;
                    case RoadSound.Water:
                        _noise += (white - _noise) * 0.25f;
                        v += _noise * 0.3f * roll * SurfaceLevel * (_rng.NextSingle() < 0.002f ? 3f : 1f);
                        break;
                }

                if (surface == RoadSound.Tunnel)
                {
                    // A short echo off the round walls.
                    float echoed = _echo[_echoIndex];
                    _echo[_echoIndex] = v + echoed * 0.35f;
                    _echoIndex = (_echoIndex + 1) % _echo.Length;
                    v = v * 1.15f + echoed * 0.55f;
                }

                return new Vector2(v, v);
            }
        }

        public void Dispose()
        {
            if (IsInstanceValid(_engine)) _engine.QueueFree();
            if (IsInstanceValid(_squeal)) _squeal.QueueFree();
        }
    }
}
