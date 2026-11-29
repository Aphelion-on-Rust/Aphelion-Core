# Immediate-mode GUI (`Aphelion.UI`)

Draw UI from code every frame; no objects to create or keep in sync.

```csharp
public sealed class Hud : Component, IGuiPainter
{
    bool _sound = true;
    public void OnGui(Gui gui)
    {
        gui.Begin(x: gui.Viewport.X - 236, y: 12, width: 220);   // top-left of the column
        gui.Panel(height: 150);                                  // optional background (call BEFORE the widgets)
        gui.Label("SETTINGS");
        if (gui.Button("RESTART")) Restart();
        if (gui.Checkbox("SOUND", ref _sound)) Sound.MasterVolume = _sound ? 1 : 0;
        Sound.SetGroupVolume("Music", gui.Slider("MUSIC", Sound.GetGroupVolume("Music"), 0, 1));
    }
}
```
- Coordinates are window pixels, origin **top-left**; widgets stack downward from `Begin`. Use `gui.Space(px)`, or absolute `gui.Box(x,y,w,h,color)` / `gui.Text(text,x,y)` for custom layouts (call `Begin` again for a second column).
- `Button` returns true on the frame it is pressed; `Slider` returns the new value; `Checkbox` returns whether it changed.
- `gui.PointerOverUi` is true while the pointer is over a widget, so gameplay can skip clicks that hit the UI (note: it reflects widgets drawn earlier in the same frame).
- Styling: `Scale`, `Padding`, `Spacing`, `Font`, and colors (`PanelColor`, `ButtonColor`, `ButtonHover`, `Accent`, `TextColor`).
- Text uses the built-in pixel font or any `BitmapFont`. Limits: no text input, scrolling, anchors/auto-layout containers, or images yet.
