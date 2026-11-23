using System.Numerics;
using CrashCade.Net;
using Xunit.Abstractions;

namespace CrashCade.Sim.Tests;

/// <summary>Car classes, the garage look on the wire, and night races.</summary>
public class CarClassTests(ITestOutputHelper output)
{
    private static readonly TrackCode[] BalanceTracks =
    [
        TrackCode.Classic(TrackId.Toybox),
        TrackCode.Classic(TrackId.Kitchen),
        TrackCode.Generated(TrackTheme.Playroom, 7),
        TrackCode.Generated(TrackTheme.Sandbox, 21),
        TrackCode.Generated(TrackTheme.Bathroom, 33),
    ];

    /// <summary>Mean time for one car of the class, alone, driven by the hard autopilot, to do two laps (three hazard seeds, so one unlucky fall doesn't decide).</summary>
    private static float TwoLaps(TrackCode code, CarClass carClass) => new[] { 1, 2, 3 }.Average(seed => TwoLaps(code, carClass, seed));

    private static float TwoLaps(TrackCode code, CarClass carClass, int seed)
    {
        var race = new Race(TrackCatalog.Create(code), new RaceSettings { Laps = 2, CountdownSeconds = 0.1f, FinishGraceSeconds = 120f }, seed);
        RaceCar car = race.AddCar("Solo", CarClasses.Apply(new CarParams(), carClass), isBot: true, BotRoster.Profiles[0], BotSkill.For(BotDifficulty.Hard));
        for (int i = 0; i < 300 * World.TickRate && !car.Finished; i++)
        {
            car.Input = AutoPilot.Drive(car, race.World);
            race.Step();
        }

        Assert.True(car.Finished, $"{code} {carClass} did not finish.");
        return race.Standings().First(s => s.Car == car).FinishTime!.Value;
    }

    /// <summary>
    /// Classes may suit some tracks better (the light car twisty ones, the bully fast ones), but never by much, and
    /// over a mix of tracks they come out even.
    /// </summary>
    [Fact]
    public void Every_class_gets_round_in_about_the_same_time()
    {
        var ratios = new Dictionary<CarClass, List<float>>();
        foreach (TrackCode code in BalanceTracks)
        {
            float allround = TwoLaps(code, CarClass.Allround);
            foreach (CarClass carClass in new[] { CarClass.Light, CarClass.Bully, CarClass.Drifter })
            {
                float time = TwoLaps(code, carClass);
                output.WriteLine($"{code} {carClass}: {time:F2} s vs {allround:F2} s ({(time / allround - 1f) * 100f:+0.0;-0.0} %)");
                (ratios.TryGetValue(carClass, out List<float>? list) ? list : ratios[carClass] = []).Add(time / allround);
            }
        }

        foreach ((CarClass carClass, List<float> list) in ratios)
        {
            output.WriteLine($"{carClass}: mean {(list.Average() - 1f) * 100f:+0.0;-0.0} %");
            Assert.All(list, r => Assert.InRange(r, 0.95f, 1.05f));
            Assert.InRange(list.Average(), 0.98f, 1.02f);
        }
    }

    [Fact]
    public void Allround_keeps_the_shared_params_and_the_others_get_their_own()
    {
        var shared = new CarParams();
        Assert.Same(shared, CarClasses.Apply(shared, CarClass.Allround));
        CarParams bully = CarClasses.Apply(shared, CarClass.Bully);
        Assert.NotSame(shared, bully);
        Assert.True(bully.Mass > shared.Mass);
        Assert.True(CarClasses.Apply(shared, CarClass.Light).Mass < shared.Mass);
        Assert.Equal(1f, shared.Mass);
    }

    [Fact]
    public void A_bully_shoves_a_light_car_further_than_the_other_way_round()
    {
        float Push(CarClass attacker, CarClass victim)
        {
            Track track = TrackCatalog.Create(TrackCode.Classic(TrackId.Toybox));
            var world = new World(track);
            RaceCar a = world.AddCar(CarClasses.Apply(new CarParams(), attacker));
            RaceCar b = world.AddCar(CarClasses.Apply(new CarParams(), victim));
            float at = 60f;
            (Vector2 p, Vector2 t) = track.SampleAt(at);
            var right = new Vector2(-t.Y, t.X);
            float heading = MathF.Atan2(t.Y, t.X);
            a.ResetTo(track, p - t * 2.6f, heading, at);
            b.ResetTo(track, p + right * 0.3f, heading, at);
            a.State.Velocity = t * 20f;
            b.State.Velocity = t * 8f;
            a.PreviousState = a.State;
            b.PreviousState = b.State;
            for (int i = 0; i < 6; i++)
            {
                a.Input = default;
                b.Input = default;
                world.Step();
            }

            return Vector2.Dot(b.State.Velocity, t);
        }

        Assert.True(Push(CarClass.Bully, CarClass.Light) > Push(CarClass.Light, CarClass.Bully) + 1f);
    }

    [Fact]
    public void A_look_goes_over_the_wire_and_unknown_parts_fall_back()
    {
        var look = new CarLook(3, HatKind.Crown, PaintPattern.Flames, StickerKind.Heart, WheelStyle.Gold, CarClass.Drifter);
        var w = new ByteWriter();
        w.WriteLook(look);
        Assert.Equal(look, new ByteReader(w.Buffer[..w.Length]).ReadLook());
        Assert.Equal(new CarLook(1, HatKind.None), CarLook.From(9, 200, 99, 99, 99, 99));
    }

    [Fact]
    public void Random_time_of_day_gives_some_nights_and_the_choice_is_kept()
    {
        int nights = Enumerable.Range(0, 400).Count(seed => TimeOfDayRules.IsNight(TimeOfDay.Random, seed));
        Assert.InRange(nights, 60, 140);
        Assert.True(TimeOfDayRules.IsNight(TimeOfDay.Night, 5));
        Assert.False(TimeOfDayRules.IsNight(TimeOfDay.Day, 5));
        int evenings = Enumerable.Range(0, 400).Count(seed => TimeOfDayRules.Resolve(TimeOfDay.Random, seed) == Daylight.Evening);
        Assert.InRange(evenings, 45, 120);
        Assert.Equal(Daylight.Evening, TimeOfDayRules.Resolve(TimeOfDay.Evening, 5));
    }

    [Fact]
    public void Evening_reaches_the_players()
    {
        var transport = new LoopbackServerTransport();
        using var server = new RaceServer(transport, new ServerOptions { FillWithBots = true, BotFillTarget = 2, TimeOfDay = TimeOfDay.Evening });
        var client = new RaceClient(transport.CreateClient(), "A");
        for (int i = 0; i < 600 && client.Players.Count < 1; i++)
        {
            server.Tick();
            client.Tick(default, resetCar: false);
        }

        client.SetReady(true);
        for (int i = 0; i < 600 && client.LocalCar == null; i++)
        {
            server.Tick();
            client.Tick(default, resetCar: false);
        }

        Assert.Equal(TimeOfDay.Evening, client.HostTimeOfDay);
        Assert.Equal(Daylight.Evening, client.World!.Light);
    }

    [Fact]
    public void Online_every_game_builds_each_car_with_its_class_and_sees_the_night()
    {
        var transport = new LoopbackServerTransport();
        using var server = new RaceServer(transport, new ServerOptions { FillWithBots = true, BotFillTarget = 4, TimeOfDay = TimeOfDay.Night });
        RaceClient[] clients =
        [
            new(transport.CreateClient(), "A", new CarLook(0, HatKind.None, PaintPattern.Dots, StickerKind.Star, WheelStyle.Spokes, CarClass.Bully)),
            new(transport.CreateClient(), "B", new CarLook(1, HatKind.Cap, Class: CarClass.Light)),
        ];

        void Tick()
        {
            server.Tick();
            foreach (RaceClient c in clients) c.Tick(default, resetCar: false);
        }

        for (int i = 0; i < 600 && clients.Any(c => c.Players.Count < 2); i++) Tick();
        Assert.Equal(TimeOfDay.Night, clients[1].HostTimeOfDay);
        Assert.Equal(PaintPattern.Dots, clients[1].Players.First(p => p.Name == "A").Look.Pattern);
        foreach (RaceClient c in clients) c.SetReady(true);
        for (int i = 0; i < 600 && clients.Any(c => c.LocalCar == null); i++) Tick();

        foreach (RaceClient c in clients)
        {
            Assert.True(c.World!.Night);
            foreach (RaceCar car in c.Cars)
            {
                Assert.Equal(CarClasses.Apply(new CarParams(), car.Look.Class).Mass, car.Params.Mass);
            }
        }

        RaceCar a = clients[1].Cars.First(c => c.Name == "A");
        Assert.Equal(CarClass.Bully, a.Look.Class);
        Assert.Equal(StickerKind.Star, a.Look.Sticker);
        Assert.Contains(clients[0].Cars, c => c.IsBot && c.Look.Class != CarClass.Allround);
    }

    [Fact]
    public void Offline_races_mix_classes_and_follow_the_time_of_day()
    {
        var session = new OfflineSession("Me", new CarParams(), laps: 1, seed: 3, look: new CarLook(0, HatKind.None, Class: CarClass.Drifter), bots: 7, timeOfDay: TimeOfDay.Night);
        Assert.True(session.World!.Night);
        Assert.Equal(CarClass.Drifter, session.LocalCar!.Look.Class);
        Assert.Equal(4, session.Cars.Select(c => c.Look.Class).Distinct().Count());
    }
}
