using System;
using System.Collections.Generic;

namespace Aphelion;

/// <summary>A named action (e.g. "jump") bound to any number of keys, mouse buttons and gamepad buttons.</summary>
public sealed class InputAction
{
    readonly List<Key> _keys = new();
    readonly List<int> _mouse = new();
    readonly List<GamepadButton> _buttons = new();

    public string Name { get; }
    internal InputAction(string name) { Name = name; }

    public InputAction Key(params Key[] keys) { _keys.AddRange(keys); return this; }
    public InputAction Mouse(int button) { _mouse.Add(button); return this; }
    public InputAction Button(params GamepadButton[] buttons) { _buttons.AddRange(buttons); return this; }
    public InputAction Clear() { _keys.Clear(); _mouse.Clear(); _buttons.Clear(); return this; }

    public bool IsDown
    {
        get
        {
            foreach (var k in _keys) if (Input.IsKeyDown(k)) return true;
            foreach (var m in _mouse) if (Input.IsMouseDown(m)) return true;
            foreach (var b in _buttons) if (Input.IsButtonDown(b)) return true;
            return false;
        }
    }
    public bool WasPressed
    {
        get
        {
            foreach (var k in _keys) if (Input.WasKeyPressed(k)) return true;
            foreach (var m in _mouse) if (Input.WasMousePressed(m)) return true;
            foreach (var b in _buttons) if (Input.WasButtonPressed(b)) return true;
            return false;
        }
    }
    public bool WasReleased
    {
        get
        {
            foreach (var k in _keys) if (Input.WasKeyReleased(k)) return true;
            foreach (var b in _buttons) if (Input.State.WasReleased(b)) return true;
            return false;
        }
    }
}

/// <summary>A named axis in [-1, 1] from a negative/positive key pair and/or a gamepad axis.</summary>
public sealed class InputAxis
{
    readonly List<Key> _neg = new(), _pos = new();
    GamepadAxis? _pad;
    public string Name { get; }
    internal InputAxis(string name) { Name = name; }

    public InputAxis Keys(Key negative, Key positive) { _neg.Add(negative); _pos.Add(positive); return this; }
    public InputAxis Stick(GamepadAxis axis) { _pad = axis; return this; }

    public float Value
    {
        get
        {
            float v = 0;
            foreach (var k in _neg) if (Input.IsKeyDown(k)) v -= 1;
            foreach (var k in _pos) if (Input.IsKeyDown(k)) v += 1;
            if (_pad.HasValue) v += Input.Axis(_pad.Value);
            return Math.Clamp(v, -1f, 1f);
        }
    }
}

/// <summary>
/// Rebindable controls. Create one per game (an instance field in your module, NOT a static: statics that hold game code
/// would keep an old assembly alive across hot reloads).
/// <code>
/// var controls = new InputMap();
/// controls.Action("jump").Key(Key.Space, Key.W).Button(GamepadButton.A);
/// controls.Axis("move").Keys(Key.A, Key.D).Keys(Key.Left, Key.Right).Stick(GamepadAxis.LeftX);
/// if (controls["jump"].WasPressed) ...; float x = controls.GetAxis("move");
/// </code>
/// </summary>
public sealed class InputMap
{
    readonly Dictionary<string, InputAction> _actions = new();
    readonly Dictionary<string, InputAxis> _axes = new();

    public InputAction Action(string name)
    {
        if (!_actions.TryGetValue(name, out var a)) { a = new InputAction(name); _actions[name] = a; }
        return a;
    }
    public InputAxis Axis(string name)
    {
        if (!_axes.TryGetValue(name, out var a)) { a = new InputAxis(name); _axes[name] = a; }
        return a;
    }
    public InputAction this[string name] => _actions.TryGetValue(name, out var a) ? a : throw new KeyNotFoundException($"No input action '{name}'.");
    public float GetAxis(string name) => _axes.TryGetValue(name, out var a) ? a.Value : throw new KeyNotFoundException($"No input axis '{name}'.");
}
