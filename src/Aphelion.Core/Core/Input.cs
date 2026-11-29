using System;
using System.Collections.Generic;
using System.Numerics;

namespace Aphelion;

/// <summary>Key names intentionally match Silk.NET's Key enum so backends can map by name.</summary>
public enum Key
{
    Unknown, Space, Apostrophe, Comma, Minus, Period, Slash,
    Number0, Number1, Number2, Number3, Number4, Number5, Number6, Number7, Number8, Number9,
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    Escape, Enter, Tab, Backspace, Insert, Delete, Right, Left, Down, Up, PageUp, PageDown, Home, End,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    ShiftLeft, ShiftRight, ControlLeft, ControlRight, AltLeft, AltRight
}

public enum GamepadButton { A, B, X, Y, LeftBumper, RightBumper, Back, Start, LeftStick, RightStick, DPadUp, DPadRight, DPadDown, DPadLeft }
public enum GamepadAxis { LeftX, LeftY, RightX, RightY, LeftTrigger, RightTrigger }

/// <summary>Per-frame input snapshot, filled by the render/window backend.</summary>
public sealed class InputState
{
    readonly HashSet<Key> _down = new(), _pressed = new(), _released = new();
    readonly bool[] _mouse = new bool[3], _mousePressed = new bool[3], _mouseReleased = new bool[3];

    readonly HashSet<GamepadButton> _padDown = new(), _padPressed = new(), _padReleased = new();
    readonly float[] _axes = new float[6];

    readonly System.Text.StringBuilder _typed = new();
    /// <summary>Characters typed this frame (from the OS text-input events; honors keyboard layout and shift).</summary>
    public string TypedText => _typed.ToString();
    public void AddChar(char c) => _typed.Append(c);

    public bool GamepadConnected { get; set; }
    /// <summary>Backends flip the vertical stick axis when this is true so that +Y means up. Set to false if your pad reads inverted.</summary>
    public bool GamepadInvertY { get; set; } = true;
    /// <summary>Sticks inside this radius read as zero.</summary>
    public float GamepadDeadzone { get; set; } = 0.15f;
    public void SetAxis(GamepadAxis a, float v) => _axes[(int)a] = v;
    public float GetAxis(GamepadAxis a)
    {
        float v = _axes[(int)a];
        return MathF.Abs(v) < GamepadDeadzone ? 0f : v;
    }
    public void SetButton(GamepadButton b, bool down)
    {
        if (down) { if (_padDown.Add(b)) _padPressed.Add(b); }
        else if (_padDown.Remove(b)) _padReleased.Add(b);
    }
    public bool IsDown(GamepadButton b) => _padDown.Contains(b);
    public bool WasPressed(GamepadButton b) => _padPressed.Contains(b);
    public bool WasReleased(GamepadButton b) => _padReleased.Contains(b);

    public Vector2 MousePosition { get; set; }
    public Vector2 MouseDelta { get; set; }
    public float Scroll { get; set; }

    public void BeginFrame()
    {
        _typed.Clear(); _pressed.Clear(); _released.Clear(); _padPressed.Clear(); _padReleased.Clear(); Scroll = 0; MouseDelta = Vector2.Zero;
        for (int i = 0; i < 3; i++) { _mousePressed[i] = false; _mouseReleased[i] = false; }
    }
    public void SetKey(Key k, bool down)
    {
        if (down) { if (_down.Add(k)) _pressed.Add(k); }
        else if (_down.Remove(k)) _released.Add(k);
    }
    public void SetMouse(int button, bool down)
    {
        if (button < 0 || button > 2) return;
        if (down && !_mouse[button]) _mousePressed[button] = true;
        if (!down && _mouse[button]) _mouseReleased[button] = true;
        _mouse[button] = down;
    }

    public bool IsDown(Key k) => _down.Contains(k);
    public bool WasPressed(Key k) => _pressed.Contains(k);
    public bool WasReleased(Key k) => _released.Contains(k);
    public bool IsMouseDown(int b) => b >= 0 && b < 3 && _mouse[b];
    public bool WasMousePressed(int b) => b >= 0 && b < 3 && _mousePressed[b];
    public bool WasMouseReleased(int b) => b >= 0 && b < 3 && _mouseReleased[b];
}

/// <summary>Static access to the active <see cref="InputState"/> (one per process).</summary>
public static class Input
{
    public static InputState State { get; set; } = new();
    public static bool IsKeyDown(Key k) => State.IsDown(k);
    public static bool WasKeyPressed(Key k) => State.WasPressed(k);
    public static bool WasKeyReleased(Key k) => State.WasReleased(k);
    public static bool IsMouseDown(int b = 0) => State.IsMouseDown(b);
    public static bool WasMousePressed(int b = 0) => State.WasMousePressed(b);
    public static Vector2 MousePosition => State.MousePosition;
    public static float Scroll => State.Scroll;
    public static string TypedText => State.TypedText;

    public static bool GamepadConnected => State.GamepadConnected;
    public static bool IsButtonDown(GamepadButton b) => State.IsDown(b);
    public static bool WasButtonPressed(GamepadButton b) => State.WasPressed(b);
    public static float Axis(GamepadAxis a) => State.GetAxis(a);

    /// <summary>WASD / arrows / left stick / d-pad as a vector (x right, y up), length &lt;= 1.</summary>
    public static Vector2 Axis()
    {
        float x = (IsKeyDown(Key.D) || IsKeyDown(Key.Right) || IsButtonDown(GamepadButton.DPadRight) ? 1 : 0)
                - (IsKeyDown(Key.A) || IsKeyDown(Key.Left) || IsButtonDown(GamepadButton.DPadLeft) ? 1 : 0);
        float y = (IsKeyDown(Key.W) || IsKeyDown(Key.Up) || IsButtonDown(GamepadButton.DPadUp) ? 1 : 0)
                - (IsKeyDown(Key.S) || IsKeyDown(Key.Down) || IsButtonDown(GamepadButton.DPadDown) ? 1 : 0);
        var v = new Vector2(x, y) + new Vector2(Axis(GamepadAxis.LeftX), Axis(GamepadAxis.LeftY));
        return v.LengthSquared() > 1 ? Vector2.Normalize(v) : v;
    }
}
