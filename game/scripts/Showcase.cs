using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Cars on display by the podium: in the menu your car turns slowly on the top step; in the lobby every
/// player's car lines up in front of it and bounces once that player is ready.
/// </summary>
public partial class Showcase : Node3D
{
    private readonly List<(string Key, CarVisual Visual)> _cars = [];
    private float _spin;

    public void ShowMenuCar(string name, CarLook look, float delta)
    {
        Sync([(name, look)]);
        _spin += delta * 0.8f;
        _cars[0].Visual.ShowAt(Playroom.PodiumSpot(1), _spin, celebrate: false, delta);
    }

    public void ShowLobby(IReadOnlyList<(string Name, CarLook Look, bool Ready)> players, float delta)
    {
        Sync(players.Select(p => (p.Name, p.Look)).ToList());
        float spacing = 3.4f;
        float first = -(players.Count - 1) * spacing / 2f;
        for (int i = 0; i < _cars.Count; i++)
        {
            Vector3 spot = Playroom.PodiumCenter + new Vector3(first + i * spacing, 0, 6.5f);
            _cars[i].Visual.ShowAt(spot, -Mathf.Pi / 2f, celebrate: players[i].Ready, delta);
        }
    }

    public void Clear()
    {
        foreach ((_, CarVisual visual) in _cars) visual.QueueFree();
        _cars.Clear();
    }

    private void Sync(IReadOnlyList<(string Name, CarLook Look)> wanted)
    {
        var keys = wanted.Select(w => $"{w.Name}|{w.Look}").ToList();
        if (keys.SequenceEqual(_cars.Select(c => c.Key))) return;

        Clear();
        for (int i = 0; i < wanted.Count; i++)
        {
            var visual = new CarVisual { Name = $"Showcase{i}" };
            visual.Build(Palette.Car(wanted[i].Look.Color), wanted[i].Name, wanted[i].Look.Hat, wanted[i].Look, i + 1);
            AddChild(visual);
            _cars.Add((keys[i], visual));
        }
    }
}
