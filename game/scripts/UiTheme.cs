using Godot;

namespace CrashCade.Game;

/// <summary>Chunky cartoon UI: rounded panels with a bold border, juicy buttons and two display fonts.</summary>
public static class UiTheme
{
    public static readonly Color Ink = new(0.09f, 0.07f, 0.16f);
    public static readonly Color Accent = new(1f, 0.62f, 0.18f);
    public static readonly Color Gold = new(1f, 0.82f, 0.2f);
    public static readonly Color Silver = new(0.82f, 0.86f, 0.92f);
    public static readonly Color Bronze = new(0.86f, 0.52f, 0.28f);
    public static readonly Color Go = new(0.35f, 0.95f, 0.4f);

    private static FontFile? _body;
    private static FontFile? _comic;
    private static Theme? _shared;

    /// <summary>
    /// The one theme instance. Godot does not pass a theme down through CanvasLayer nodes, so every
    /// top-level control on a CanvasLayer must have it assigned explicitly.
    /// </summary>
    public static Theme Shared => _shared ??= Create();

    /// <summary>Lilita One: rounded and bold, for everything readable.</summary>
    public static FontFile Body => _body ??= LoadFont("res://fonts/LilitaOne-Regular.ttf");

    /// <summary>Bangers: comic-book lettering, for shouts like "BONK!" and the countdown.</summary>
    public static FontFile Comic => _comic ??= LoadFont("res://fonts/Bangers-Regular.ttf");

    public static readonly Color FocusColor = new(1f, 0.95f, 0.3f);

    /// <summary>A thick bright outline drawn just outside the control.</summary>
    private static StyleBoxFlat FocusRing(int radius)
    {
        var ring = new StyleBoxFlat { DrawCenter = false, BorderColor = FocusColor };
        ring.SetBorderWidthAll(4);
        ring.SetCornerRadiusAll(radius);
        ring.SetExpandMarginAll(5);
        return ring;
    }

    public static Theme Create()
    {
        var theme = new Theme { DefaultFont = Body, DefaultFontSize = 20 };

        theme.SetStylebox("panel", "PanelContainer", Box(new Color(0.13f, 0.1f, 0.24f, 0.93f), Accent, 22, 5, shadow: 10));

        theme.SetStylebox("normal", "Button", Box(Accent, Ink, 16, 4, shadow: 4));
        theme.SetStylebox("hover", "Button", Box(Accent.Lightened(0.2f), Ink, 16, 4, shadow: 6));
        theme.SetStylebox("pressed", "Button", Box(Accent.Darkened(0.2f), Ink, 16, 4, shadow: 0));
        theme.SetStylebox("disabled", "Button", Box(new Color(0.4f, 0.38f, 0.45f), Ink, 16, 4, shadow: 0));
        // Keyboard and controller users must always see where they are: a bright ring around the focused control.
        // Buttons cover OptionButton, CheckBox and CheckButton too (theme lookups follow the class hierarchy).
        theme.SetStylebox("focus", "Button", FocusRing(18));
        theme.SetStylebox("focus", "HSlider", FocusRing(10));
        theme.SetStylebox("tab_focus", "TabContainer", FocusRing(10));
        theme.SetStylebox("tab_focus", "TabBar", FocusRing(10));
        theme.SetColor("font_color", "Button", Colors.White);
        theme.SetColor("font_hover_color", "Button", Colors.White);
        theme.SetColor("font_pressed_color", "Button", new Color(1f, 0.95f, 0.85f));
        theme.SetColor("font_disabled_color", "Button", new Color(0.8f, 0.8f, 0.85f));
        theme.SetColor("font_outline_color", "Button", Ink);
        theme.SetConstant("outline_size", "Button", 6);
        theme.SetFontSize("font_size", "Button", 22);

        theme.SetStylebox("normal", "LineEdit", Box(new Color(0.06f, 0.05f, 0.12f), new Color(0.45f, 0.4f, 0.65f), 12, 3, shadow: 0));
        theme.SetStylebox("focus", "LineEdit", FocusRing(14));
        theme.SetFontSize("font_size", "LineEdit", 22);

        theme.SetColor("font_outline_color", "Label", Ink);
        theme.SetColor("font_color", "CheckBox", Colors.White);
        theme.SetFont("normal_font", "RichTextLabel", Body);

        theme.SetStylebox("panel", "TooltipPanel", Box(Ink, Accent, 10, 2, shadow: 0));

        // Settings drop-downs: dark with a soft border, so the orange is left for things that do something.
        var select = new Color(0.2f, 0.16f, 0.36f);
        var selectBorder = new Color(0.45f, 0.4f, 0.7f);
        theme.SetTypeVariation("Select", "OptionButton");
        theme.SetStylebox("normal", "Select", Box(select, selectBorder, 12, 2, shadow: 0, margin: 12));
        theme.SetStylebox("hover", "Select", Box(select.Lightened(0.12f), Accent, 12, 2, shadow: 0, margin: 12));
        theme.SetStylebox("pressed", "Select", Box(select.Darkened(0.2f), Accent, 12, 2, shadow: 0, margin: 12));
        theme.SetStylebox("disabled", "Select", Box(new Color(0.25f, 0.24f, 0.3f), selectBorder, 12, 2, shadow: 0, margin: 12));
        theme.SetFontSize("font_size", "Select", 19);
        theme.SetConstant("outline_size", "Select", 4);

        // The big "play" button.
        theme.SetTypeVariation("PlayButton", "Button");
        theme.SetStylebox("normal", "PlayButton", Box(Gold, Ink, 18, 4, shadow: 6));
        theme.SetStylebox("hover", "PlayButton", Box(Gold.Lightened(0.25f), Ink, 18, 4, shadow: 8));
        theme.SetStylebox("pressed", "PlayButton", Box(Gold.Darkened(0.2f), Ink, 18, 4, shadow: 0));
        theme.SetFontSize("font_size", "PlayButton", 32);
        theme.SetConstant("outline_size", "PlayButton", 8);

        // A section inside a panel: a slightly darker card.
        theme.SetTypeVariation("Card", "PanelContainer");
        theme.SetStylebox("panel", "Card", Box(new Color(0.07f, 0.05f, 0.15f, 0.55f), new Color(0.32f, 0.27f, 0.5f), 14, 2, shadow: 0, margin: 12));
        return theme;
    }

    /// <summary>Text settings for big cartoon lettering with a thick ink outline.</summary>
    public static LabelSettings Shout(int size, Color color, bool comic = false) => new()
    {
        Font = comic ? Comic : Body,
        FontSize = size,
        FontColor = color,
        OutlineSize = Math.Max(6, size / 6),
        OutlineColor = Ink,
        ShadowSize = Math.Max(2, size / 20),
        ShadowColor = new Color(0, 0, 0, 0.35f),
        ShadowOffset = new Vector2(3, 4),
    };

    public static Color PositionColor(int position) => position switch
    {
        1 => Gold,
        2 => Silver,
        3 => Bronze,
        _ => Colors.White,
    };

    private static StyleBoxFlat Box(Color background, Color border, int radius, int borderWidth, int shadow, int margin = 18)
    {
        var box = new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border,
            ShadowColor = new Color(0, 0, 0, 0.4f),
            ShadowSize = shadow,
            ShadowOffset = new Vector2(0, shadow * 0.5f),
            ContentMarginLeft = margin,
            ContentMarginRight = margin,
            ContentMarginTop = margin < 18 ? 6 : 10,
            ContentMarginBottom = margin < 18 ? 6 : 10,
            AntiAliasing = true,
        };
        box.SetCornerRadiusAll(radius);
        box.SetBorderWidthAll(borderWidth);
        return box;
    }

    private static FontFile LoadFont(string path)
    {
        var font = ResourceLoader.Exists(path) ? ResourceLoader.Load<FontFile>(path) : null;
        return font ?? new FontFile();
    }
}
