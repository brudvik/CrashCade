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
    public const string ResetCar = "reset_car";
    public const string ToggleTuning = "toggle_tuning";
    public const string Confirm = "confirm";
    public const string ToggleMusic = "toggle_music";
    public const string ToggleFps = "toggle_fps";

    public static void RegisterActions()
    {
        Add(Accelerate, 0.1f, Key.W, Key.Up);
        AddJoyButton(Accelerate, JoyButton.A);
        AddJoyAxis(Accelerate, JoyAxis.TriggerRight, 1f);

        Add(Brake, 0.1f, Key.S, Key.Down);
        AddJoyButton(Brake, JoyButton.B);
        AddJoyAxis(Brake, JoyAxis.TriggerLeft, 1f);

        Add(SteerLeft, 0.2f, Key.A, Key.Left);
        AddJoyAxis(SteerLeft, JoyAxis.LeftX, -1f);
        AddJoyButton(SteerLeft, JoyButton.DpadLeft);

        Add(SteerRight, 0.2f, Key.D, Key.Right);
        AddJoyAxis(SteerRight, JoyAxis.LeftX, 1f);
        AddJoyButton(SteerRight, JoyButton.DpadRight);

        Add(Drift, 0.5f, Key.Space, Key.Shift);
        AddJoyButton(Drift, JoyButton.RightShoulder);

        Add(UseItem, 0.5f, Key.E, Key.Ctrl);
        AddJoyButton(UseItem, JoyButton.X);

        Add(ResetCar, 0.5f, Key.R);
        AddJoyButton(ResetCar, JoyButton.Back);

        Add(ToggleTuning, 0.5f, Key.F1, Key.Tab);

        Add(ToggleMusic, 0.5f, Key.M);
        Add(ToggleFps, 0.5f, Key.F3);

        Add(Confirm, 0.5f, Key.Enter, Key.KpEnter);
        AddJoyButton(Confirm, JoyButton.Start);
    }

    public static CarInput Read() => new(
        Input.GetActionStrength(Accelerate),
        Input.GetActionStrength(Brake),
        Input.GetAxis(SteerLeft, SteerRight),
        Input.IsActionPressed(Drift),
        Input.IsActionPressed(UseItem));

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
