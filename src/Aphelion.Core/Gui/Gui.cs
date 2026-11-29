using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;
using Aphelion.Text;

namespace Aphelion.UI;

/// <summary>Implement on a component to draw immediate-mode UI every frame.</summary>
public interface IGuiPainter
{
    void OnGui(Gui gui);
}

/// <summary>
/// Immediate-mode UI: call widgets from <see cref="IGuiPainter.OnGui"/>; they stack vertically from <see cref="Begin"/>.
/// Use <see cref="BeginRow"/>/<see cref="EndRow"/> to place widgets side by side. Coordinates are window pixels, origin top-left.
/// </summary>
public sealed class Gui
{
    readonly List<SpriteDrawItem> _out = new();
    static Sprite? _white;
    string? _active;
    string? _focus;
    float _x, _y, _width, _cursorY;

    // row layout state
    int _rowCols, _rowIndex;
    float _rowHeight, _rowStartY, _baseX, _baseW;
    float _colW;

    public Vector2 Viewport { get; private set; }
    public Vector2 Mouse { get; private set; }
    public bool MouseDown { get; private set; }
    public bool MousePressed { get; private set; }
    /// <summary>Font pixel scale (2 = 16 px tall text).</summary>
    public float Scale { get; set; } = 2f;
    public float Padding { get; set; } = 8f;
    public float Spacing { get; set; } = 6f;
    public BitmapFont Font { get; set; } = BitmapFont.Default;

    public Color TextColor { get; set; } = Color.White;
    public Color PanelColor { get; set; } = new(0.08f, 0.09f, 0.13f, 0.85f);
    public Color ButtonColor { get; set; } = new(0.22f, 0.28f, 0.45f, 1f);
    public Color ButtonHover { get; set; } = new(0.32f, 0.4f, 0.65f, 1f);
    public Color ButtonPressed { get; set; } = new(0.15f, 0.2f, 0.35f, 1f);
    public Color Accent { get; set; } = new(0.95f, 0.75f, 0.25f, 1f);

    public IReadOnlyList<SpriteDrawItem> Output => _out;
    /// <summary>True while the pointer is over any widget this frame (lets games ignore clicks that hit the UI).</summary>
    public bool PointerOverUi { get; private set; }
    /// <summary>True while a text field has keyboard focus (games should ignore movement keys).</summary>
    public bool WantsKeyboard => _focus != null;
    public float CursorY => _cursorY;

    /// <summary>Start a new frame (called by <see cref="GuiSystem"/>; public for tests and custom hosts).</summary>
    public void NewFrame(Vector2 viewport, Vector2 mouse, bool mouseDown, bool mousePressed)
    {
        _out.Clear(); Viewport = viewport; Mouse = mouse; MouseDown = mouseDown; MousePressed = mousePressed; PointerOverUi = false;
        if (!mouseDown) _active = null;
        if (mousePressed) _clickedThisFrame = true; else _clickedThisFrame = false;
        _rowCols = 0;
        Begin(10, 10, 220);
    }

    bool _clickedThisFrame;

    /// <summary>Set the top-left corner and width of the widget column.</summary>
    public void Begin(float x, float y, float width = 220f)
    {
        _x = x; _y = y; _width = width; _cursorY = y; _rowCols = 0;
    }

    public void Space(float pixels) => _cursorY += pixels;

    float LineHeight => Font.CellHeight * Scale;
    bool Hover(float x, float y, float w, float h) => Mouse.X >= x && Mouse.X <= x + w && Mouse.Y >= y && Mouse.Y <= y + h;

    // ------------------------------------------------------------ layout
    /// <summary>Lay the next <paramref name="columns"/> widgets out side by side (equal widths), then continue downward.</summary>
    public void BeginRow(int columns)
    {
        if (columns < 2) return;
        _rowCols = columns; _rowIndex = 0; _rowHeight = 0f; _rowStartY = _cursorY;
        _baseX = _x; _baseW = _width;
        _colW = (_width - Spacing * (columns - 1)) / columns;
        _width = _colW;
    }

    /// <summary>Finish a row early (optional; rows also end after the last column).</summary>
    public void EndRow()
    {
        if (_rowCols == 0) return;
        _cursorY = _rowStartY + _rowHeight + Spacing;
        _x = _baseX; _width = _baseW; _rowCols = 0;
    }

    /// <summary>Called by every widget after drawing, with the widget's own height.</summary>
    void Advance(float h)
    {
        if (_rowCols == 0) { _cursorY += h + Spacing; return; }
        _rowHeight = Math.Max(_rowHeight, h);
        _rowIndex++;
        if (_rowIndex >= _rowCols) { EndRow(); return; }
        _x = _baseX + _rowIndex * (_colW + Spacing);
    }

    // ------------------------------------------------------------ drawing primitives
    /// <summary>Filled rectangle in window pixels.</summary>
    public void Box(float x, float y, float w, float h, Color color)
    {
        _white ??= new Sprite(Texture2D.FromColor(Color.White, 2), pivot: Vector2.Zero) { PixelsPerUnit = 1f };
        _out.Add(new SpriteDrawItem
        {
            Sprite = _white, World = Matrix4x4.CreateTranslation(x, -(y + h), 0f), Size = new Vector2(w, h),
            Tint = color, SortingLayer = 1001, Order = _out.Count, Depth = 0f
        });
    }

    /// <summary>Draw text at an absolute window position.</summary>
    public void Text(string text, float x, float y, Color? color = null, float? scale = null) =>
        Font.Layout(text, Matrix4x4.CreateTranslation(x, -y, 0f), scale ?? Scale, color ?? TextColor, 1001, _out.Count + 1, 0f, _out);

    /// <summary>Draw a sprite stretched into a pixel rectangle (icons, portraits, item slots).</summary>
    public void ImageAt(Sprite sprite, float x, float y, float w, float h, Color? tint = null)
    {
        // Sprite quads are placed by their pivot; shift so (x, y) is the top-left of the rectangle.
        var world = Matrix4x4.CreateTranslation(x + sprite.Pivot.X * w, -(y + h) + sprite.Pivot.Y * h, 0f);
        _out.Add(new SpriteDrawItem
        {
            Sprite = sprite, World = world, Size = new Vector2(w, h), Tint = tint ?? Color.White,
            SortingLayer = 1001, Order = _out.Count, Depth = 0f
        });
    }

    // ------------------------------------------------------------ widgets
    public void Label(string text, Color? color = null)
    {
        Text(text, _x, _cursorY, color);
        Advance(Font.MeasureText(text, Scale).Y);
    }

    /// <summary>Draws a panel behind the next <paramref name="height"/> pixels of widgets (call before adding them).</summary>
    public void Panel(float height, float? width = null) =>
        Box(_x - Padding, _y - Padding, (width ?? _width) + Padding * 2f, height + Padding * 2f, PanelColor);

    /// <summary>Returns true on the frame the button is clicked.</summary>
    public bool Button(string label)
    {
        float h = LineHeight + Padding * 2f, y = _cursorY, x = _x, w = _width;
        bool hover = Hover(x, y, w, h);
        if (hover) PointerOverUi = true;
        string id = "btn:" + label + ":" + x + ":" + y;
        if (hover && MousePressed) { _active = id; _focus = null; }
        bool pressed = _active == id && MouseDown;
        Box(x, y, w, h, pressed ? ButtonPressed : (hover ? ButtonHover : ButtonColor));
        var size = Font.MeasureText(label, Scale);
        Text(label, x + (w - size.X) * 0.5f, y + Padding);
        Advance(h);
        return hover && MousePressed;
    }

    public bool Checkbox(string label, ref bool value)
    {
        float box = LineHeight, y = _cursorY, x = _x, w = _width;
        bool hover = Hover(x, y, w, box);
        if (hover) PointerOverUi = true;
        bool changed = false;
        if (hover && MousePressed) { value = !value; changed = true; _focus = null; }
        Box(x, y, box, box, hover ? ButtonHover : ButtonColor);
        if (value) Box(x + box * 0.25f, y + box * 0.25f, box * 0.5f, box * 0.5f, Accent);
        Text(label, x + box + Padding, y);
        Advance(box);
        return changed;
    }

    /// <summary>Horizontal slider with its label; returns the (possibly updated) value.</summary>
    public float Slider(string label, float value, float min, float max)
    {
        float h = LineHeight, x = _x, w = _width, top = _cursorY;
        Text(label, x, top);
        float y = top + h + 2f;
        float trackH = Math.Max(8f, h * 0.6f);
        bool hover = Hover(x, y, w, trackH + 6f);
        if (hover) PointerOverUi = true;
        string id = "sld:" + label + ":" + x + ":" + top;
        if (hover && MousePressed) { _active = id; _focus = null; }
        if (_active == id && MouseDown)
            value = MathUtil.Lerp(min, max, MathUtil.Saturate((Mouse.X - x) / w));
        float t = MathUtil.Saturate(MathUtil.InverseLerp(min, max, value));
        Box(x, y + 3f, w, trackH, ButtonColor);
        Box(x, y + 3f, w * t, trackH, Accent);
        Box(x + w * t - 3f, y, 6f, trackH + 6f, Color.White);
        Advance(h + 2f + trackH + 6f);
        return value;
    }

    /// <summary>
    /// Single-line text field. Click to focus, type, Backspace to delete. Returns true on the frame Enter is pressed
    /// (the text itself is updated through <paramref name="value"/>). Check <see cref="WantsKeyboard"/> to ignore game keys while typing.
    /// </summary>
    public bool TextField(string id, ref string value, int maxLength = 24)
    {
        float h = LineHeight + Padding * 2f, y = _cursorY, x = _x, w = _width;
        string key = "txt:" + id;
        bool hover = Hover(x, y, w, h);
        if (hover) PointerOverUi = true;
        if (MousePressed) _focus = hover ? key : (_focus == key ? null : _focus);

        bool submitted = false;
        if (_focus == key)
        {
            foreach (char c in Input.TypedText)
                if (c >= ' ' && c != 127 && value.Length < maxLength) value += c;
            if (Input.WasKeyPressed(Key.Backspace) && value.Length > 0) value = value.Substring(0, value.Length - 1);
            if (Input.WasKeyPressed(Key.Enter)) { submitted = true; _focus = null; }
        }

        Box(x, y, w, h, _focus == key ? ButtonHover : ButtonColor);
        string shown = value;
        float maxPx = w - Padding * 2f;
        while (shown.Length > 0 && Font.MeasureText(shown, Scale).X > maxPx) shown = shown.Substring(1);   // keep the tail visible
        Text(shown, x + Padding, y + Padding);
        if (_focus == key && (Environment.TickCount / 500) % 2 == 0)
            Box(x + Padding + Font.MeasureText(shown, Scale).X + 1f, y + Padding, Scale, LineHeight, Accent);
        Advance(h);
        return submitted;
    }

    /// <summary>Releases keyboard focus (e.g. when opening a menu).</summary>
    public void ClearFocus() => _focus = null;
}

/// <summary>Runs <see cref="IGuiPainter"/> components each frame and sends their output to the overlay.</summary>
public sealed class GuiSystem : ISceneSystem
{
    Scene _scene = null!;
    readonly Gui _gui = new();

    public int Order => 1100;   // after RenderSystem (1000) so it can append to the frame overlay
    public Gui Gui => _gui;
    public void Initialize(Scene scene) { _scene = scene; }
    public void FixedUpdate(float fixedDt) { }
    public void Shutdown() { }

    public void Update(float dt)
    {
        var rs = _scene.GetSystem<RenderSystem>();
        if (rs == null) return;
        _gui.NewFrame(new Vector2(rs.ViewportWidth, rs.ViewportHeight), Input.MousePosition,
            Input.IsMouseDown(0), Input.WasMousePressed(0));
        foreach (var painter in _scene.FindComponents<IGuiPainter>()) painter.OnGui(_gui);
        rs.Frame.Overlay.AddRange(_gui.Output);
    }
}
