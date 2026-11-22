using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>Input actions are registered in code so they are easy to read and change in one place.</summary>
public static class GameInput
{
    public const string Accelerate = "accelerate";
    public const string Brake = "brake";
    public const string SteerLeft = "steer_left";
    public const string SteerRight = "steer_right";
    public const string Drift = "drift";
    public const string UseItem = "use_item";
    public const string Boost = "boost";
    public const string ResetCar = "reset_car";
    public const string Horn = "horn";
    public const string CycleCamera = "cycle_camera";
    public const string ToggleTuning = "toggle_tuning";
    public const string ToggleMusic = "toggle_music";
    public const string ToggleFps = "toggle_fps";

    /// <summary>Esc / Start: pause menu in a race, back out of panels elsewhere. Not B: that's the brake.</summary>
    public const string Pause = "pause";

    /// <summary>Actions the player can put on other keys in the settings, with their (Norwegian) labels.</summary>
    public static readonly (string Action, string Label)[] Rebindable =
    [
        (Accelerate, "Gass"),
        (Brake, "Brems / rygg"),
        (SteerLeft, "Styr venstre"),
        (SteerRight, "Styr høyre"),
        (Drift, "Drift"),
        (Boost, "Fyr av boost"),
        (UseItem, "Bruk gave"),
        (Horn, "Tut med hornet"),
        (CycleCamera, "Bytt kamera"),
        (ResetCar, "Tilbake på banen"),
    ];

    private static readonly Dictionary<string, Key[]> DefaultKeys = new()
    {
        [Accelerate] = [Key.W, Key.Up],
        [Brake] = [Key.S, Key.Down],
        [SteerLeft] = [Key.A, Key.Left],
        [SteerRight] = [Key.D, Key.Right],
        [Drift] = [Key.Space, Key.Shift],
        [Boost] = [Key.Q, Key.Enter],
        [UseItem] = [Key.E, Key.Ctrl],
        [ResetCar] = [Key.R],
        [Horn] = [Key.H],
        [CycleCamera] = [Key.C],
    };

    /// <summary>Changes whenever a key binding changes, so on-screen key hints know to refresh.</summary>
    public static int Version { get; private set; }

    public static void RegisterActions()
    {
        Add(Accelerate, 0.1f, DefaultKeys[Accelerate]);
        AddJoyButton(Accelerate, JoyButton.A);
        AddJoyAxis(Accelerate, JoyAxis.TriggerRight, 1f);

        Add(Brake, 0.1f, DefaultKeys[Brake]);
        AddJoyButton(Brake, JoyButton.B);
        AddJoyAxis(Brake, JoyAxis.TriggerLeft, 1f);

        Add(SteerLeft, 0.2f, DefaultKeys[SteerLeft]);
        AddJoyAxis(SteerLeft, JoyAxis.LeftX, -1f);
        AddJoyButton(SteerLeft, JoyButton.DpadLeft);

        Add(SteerRight, 0.2f, DefaultKeys[SteerRight]);
        AddJoyAxis(SteerRight, JoyAxis.LeftX, 1f);
        AddJoyButton(SteerRight, JoyButton.DpadRight);

        Add(Drift, 0.5f, DefaultKeys[Drift]);
        AddJoyButton(Drift, JoyButton.RightShoulder);

        Add(Boost, 0.5f, DefaultKeys[Boost]);
        AddJoyButton(Boost, JoyButton.LeftShoulder);
        AddJoyButton(Boost, JoyButton.Y);

        Add(UseItem, 0.5f, DefaultKeys[UseItem]);
        AddJoyButton(UseItem, JoyButton.X);

        Add(Horn, 0.5f, DefaultKeys[Horn]);
        AddJoyButton(Horn, JoyButton.DpadUp);
        AddJoyButton(Horn, JoyButton.LeftStick);

        Add(CycleCamera, 0.5f, DefaultKeys[CycleCamera]);
        AddJoyButton(CycleCamera, JoyButton.RightStick);

        Add(ResetCar, 0.5f, DefaultKeys[ResetCar]);
        AddJoyButton(ResetCar, JoyButton.Back);

        // Not Tab: that moves the focus between buttons.
        Add(ToggleTuning, 0.5f, Key.F1);

        Add(ToggleMusic, 0.5f, Key.M);
        Add(ToggleFps, 0.5f, Key.F3);

        Add(Pause, 0.5f, Key.Escape);
        AddJoyButton(Pause, JoyButton.Start);
    }

    /// <summary>The keyboard keys on an action, in order (gamepad bindings are left alone).</summary>
    public static Key[] KeysFor(string action) =>
        InputMap.ActionGetEvents(action).OfType<InputEventKey>().Select(e => e.PhysicalKeycode).ToArray();

    /// <summary>
    /// Puts <paramref name="key"/> in slot 0 (main) or 1 (alternative) of an action; <see cref="Key.None"/> clears
    /// the slot. A key can only do one thing, so it is taken off any other action first.
    /// </summary>
    public static void SetKey(string action, int slot, Key key)
    {
        if (key != Key.None)
        {
            foreach ((string other, _) in Rebindable)
            {
                if (other != action && KeysFor(other).Contains(key)) SetKeys(other, KeysFor(other).Where(k => k != key));
            }
        }

        List<Key> keys = KeysFor(action).Where(k => k != key).ToList();
        if (slot < keys.Count) keys.RemoveAt(slot);
        if (key != Key.None) keys.Insert(Math.Min(slot, keys.Count), key);
        SetKeys(action, keys);
    }

    public static void ResetKeys()
    {
        foreach ((string action, _) in Rebindable) SetKeys(action, DefaultKeys[action]);
    }

    /// <summary>The keyboard bindings, for saving: action → physical key codes.</summary>
    public static Dictionary<string, long[]> ExportKeys() =>
        Rebindable.ToDictionary(r => r.Action, r => KeysFor(r.Action).Select(k => (long)k).ToArray());

    /// <summary>Restores saved bindings; actions missing from <paramref name="saved"/> keep their defaults.</summary>
    public static void ImportKeys(Dictionary<string, long[]>? saved)
    {
        if (saved == null) return;
        foreach ((string action, _) in Rebindable)
        {
            if (saved.TryGetValue(action, out long[]? codes)) SetKeys(action, codes.Select(c => (Key)c));
        }
    }

    /// <summary>"W/↑" for an action, for key hints on screen.</summary>
    public static string Describe(string action)
    {
        Key[] keys = KeysFor(action);
        return keys.Length == 0 ? "–" : string.Join("/", keys.Select(KeyName));
    }

    public static string KeyName(Key key) => key switch
    {
        Key.None => "",
        Key.Up => "↑",
        Key.Down => "↓",
        Key.Left => "←",
        Key.Right => "→",
        Key.Space => Loc.English ? "Space" : "Mellomrom",
        Key.Ctrl => "Ctrl",
        Key.Enter => "Enter",
        _ => OS.GetKeycodeString(key),
    };

    private static void SetKeys(string action, IEnumerable<Key> keys)
    {
        foreach (InputEvent e in InputMap.ActionGetEvents(action))
        {
            if (e is InputEventKey) InputMap.ActionEraseEvent(action, e);
        }

        foreach (Key key in keys.Where(k => k != Key.None).Distinct().Take(2))
        {
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        }

        Version++;
    }

    public static CarInput Read() => new(
        Input.GetActionStrength(Accelerate),
        Input.GetActionStrength(Brake),
        Input.GetAxis(SteerLeft, SteerRight),
        Input.IsActionPressed(Drift),
        Input.IsActionPressed(UseItem),
        Input.IsActionPressed(Boost),
        Input.IsActionPressed(Horn));

    private static void Add(string action, float deadzone, params Key[] keys)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action, deadzone);
        foreach (Key key in keys)
        {
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        }
    }

    private static void AddJoyButton(string action, JoyButton button) =>
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = -1 });

    private static void AddJoyAxis(string action, JoyAxis axis, float direction) =>
        InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = axis, AxisValue = direction, Device = -1 });
}
