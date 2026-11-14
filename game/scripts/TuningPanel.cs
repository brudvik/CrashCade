using System.Reflection;
using CrashCade.Sim;
using Godot;

namespace CrashCade.Game;

/// <summary>
/// Live sliders for every <see cref="TunableAttribute"/> field on <see cref="CarParams"/>. Changes apply
/// immediately to the car, and you can keep driving while the panel is open (sliders never take keyboard focus).
/// </summary>
public partial class TuningPanel : CanvasLayer
{
    private readonly List<(FieldInfo Field, HSlider Slider, Label Value)> _rows = [];
    private CarParams _params = null!;
    private PanelContainer _panel = null!;
    private Label _status = null!;
    private bool _updatingSliders;

    public void Setup(CarParams parameters)
    {
        _params = parameters;
        Layer = 10;

        _panel = new PanelContainer
        {
            AnchorLeft = 1, AnchorRight = 1, AnchorTop = 0, AnchorBottom = 1,
            OffsetLeft = -400, OffsetRight = -12, OffsetTop = 12, OffsetBottom = -12,
            Visible = false,
        };
        _panel.Theme = UiTheme.Shared;
        AddChild(_panel);

        var layout = new VBoxContainer();
        _panel.AddChild(layout);

        layout.AddChild(new Label { Text = "Tuning  (F1 / Tab lukker)", LabelSettings = new LabelSettings { FontSize = 20 } });

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        layout.AddChild(scroll);
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scroll.AddChild(list);

        string? group = null;
        foreach (FieldInfo field in typeof(CarParams).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.GetCustomAttribute<TunableAttribute>() is not { } tunable) continue;

            if (tunable.Group != group)
            {
                group = tunable.Group;
                list.AddChild(new Label { Text = group.ToUpperInvariant(), LabelSettings = new LabelSettings { FontSize = 15, FontColor = new Color(1f, 0.8f, 0.3f) } });
            }

            var header = new HBoxContainer();
            header.AddChild(new Label { Text = tunable.Label, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var value = new Label();
            header.AddChild(value);
            list.AddChild(header);

            var slider = new HSlider
            {
                MinValue = tunable.Min,
                MaxValue = tunable.Max,
                Step = (tunable.Max - tunable.Min) / 400.0,
                FocusMode = Control.FocusModeEnum.None,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            slider.ValueChanged += v => OnSliderChanged(field, value, (float)v);
            list.AddChild(slider);

            _rows.Add((field, slider, value));
        }

        var buttons = new HBoxContainer();
        layout.AddChild(buttons);
        AddButton(buttons, "Lagre", Save);
        AddButton(buttons, "Last inn", () => Apply(TuningStore.Load(), "Lastet fra fil."));
        AddButton(buttons, "Standard", () => Apply(new CarParams(), "Standardverdier (ikke lagret)."));

        _status = new Label { Text = TuningStore.FilePath, AutowrapMode = TextServer.AutowrapMode.Arbitrary, LabelSettings = new LabelSettings { FontSize = 12 } };
        layout.AddChild(_status);

        RefreshSliders();
    }

    public bool IsOpen => _panel.Visible;

    public void SetNote(string text) => _status.Text = text;

    public void Toggle()
    {
        _panel.Visible = !_panel.Visible;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void OnSliderChanged(FieldInfo field, Label valueLabel, float value)
    {
        valueLabel.Text = value.ToString("0.###");
        if (!_updatingSliders) field.SetValue(_params, value);
    }

    private void Save()
    {
        try
        {
            TuningStore.Save(_params);
            _status.Text = $"Lagret {DateTime.Now:HH:mm:ss} → {TuningStore.FilePath}";
        }
        catch (Exception e)
        {
            _status.Text = $"Kunne ikke lagre: {e.Message}";
        }
    }

    private void Apply(CarParams source, string message)
    {
        _params.CopyFrom(source);
        RefreshSliders();
        _status.Text = message;
    }

    private void RefreshSliders()
    {
        _updatingSliders = true;
        foreach ((FieldInfo field, HSlider slider, Label value) in _rows)
        {
            float v = (float)field.GetValue(_params)!;
            slider.Value = v;
            value.Text = v.ToString("0.###");
        }

        _updatingSliders = false;
    }

    private static void AddButton(Container parent, string text, Action onPressed)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        button.Pressed += onPressed;
        parent.AddChild(button);
    }
}
