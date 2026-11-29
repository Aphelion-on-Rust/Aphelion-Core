using System;
using System.Collections;
using System.Collections.Generic;

namespace Aphelion.Coroutines;

/// <summary>Base class for things a coroutine can <c>yield return</c> to wait on.</summary>
public abstract class YieldInstruction
{
    /// <summary>Advance by <paramref name="dt"/>; return true when the wait is over.</summary>
    internal abstract bool Tick(float dt);
}

public sealed class WaitForSeconds : YieldInstruction
{
    float _remaining;
    public WaitForSeconds(float seconds) { _remaining = seconds; }
    internal override bool Tick(float dt) { _remaining -= dt; return _remaining <= 0f; }
}

public sealed class WaitForFrames : YieldInstruction
{
    int _frames;
    public WaitForFrames(int frames) { _frames = frames; }
    internal override bool Tick(float dt) => --_frames <= 0;
}

public sealed class WaitUntil : YieldInstruction
{
    readonly Func<bool> _cond;
    public WaitUntil(Func<bool> condition) { _cond = condition; }
    internal override bool Tick(float dt) => _cond();
}

public sealed class WaitWhile : YieldInstruction
{
    readonly Func<bool> _cond;
    public WaitWhile(Func<bool> condition) { _cond = condition; }
    internal override bool Tick(float dt) => !_cond();
}

/// <summary>Handle to a running coroutine. <c>yield return</c> it from another coroutine to wait for it to finish.</summary>
public sealed class Coroutine
{
    internal readonly IEnumerator Routine;
    internal readonly Component? Owner;
    internal YieldInstruction? Wait;
    internal Coroutine? WaitingOn;
    internal bool SkipThisFrame;

    public bool IsFinished { get; internal set; }
    internal Coroutine(IEnumerator routine, Component? owner) { Routine = routine; Owner = owner; }
    public void Stop() => IsFinished = true;
}

/// <summary>
/// Runs iterator-based coroutines on scaled game time. Supported yields: <c>null</c> (next frame), <see cref="WaitForSeconds"/>,
/// <see cref="WaitForFrames"/>, <see cref="WaitUntil"/>, <see cref="WaitWhile"/>, another <see cref="Coroutine"/>, or a nested <c>IEnumerator</c>.
/// Coroutines started with a component stop automatically when its entity is destroyed.
/// </summary>
public sealed class CoroutineSystem : ISceneSystem
{
    readonly List<Coroutine> _active = new();
    readonly List<Coroutine> _added = new();

    public int Order => 400;
    public void Initialize(Scene scene) { }
    public void FixedUpdate(float fixedDt) { }
    public void Shutdown() { _active.Clear(); _added.Clear(); }
    public int ActiveCount => _active.Count + _added.Count;

    public Coroutine Start(IEnumerator routine, Component? owner = null)
    {
        var c = new Coroutine(routine, owner) { SkipThisFrame = false };
        _added.Add(c);
        return c;
    }

    public void StopAll(Component owner)
    {
        foreach (var c in _active) if (c.Owner == owner) c.Stop();
        foreach (var c in _added) if (c.Owner == owner) c.Stop();
    }

    public void Update(float dt)
    {
        if (_added.Count > 0) { _active.AddRange(_added); _added.Clear(); }
        for (int i = 0; i < _active.Count; i++)
        {
            var c = _active[i];
            if (c.IsFinished) continue;
            if (c.Owner != null && c.Owner.Entity.IsDestroyed) { c.IsFinished = true; continue; }

            if (c.WaitingOn != null) { if (!c.WaitingOn.IsFinished) continue; c.WaitingOn = null; }
            if (c.Wait != null) { if (!c.Wait.Tick(dt)) continue; c.Wait = null; }

            Step(c);
        }
        _active.RemoveAll(c => c.IsFinished);
        if (_added.Count > 0) { _active.AddRange(_added); _added.Clear(); }
    }

    void Step(Coroutine c)
    {
        bool more;
        try { more = c.Routine.MoveNext(); }
        catch (Exception ex) { Log.Error($"Coroutine threw {ex.GetType().Name}: {ex.Message}"); c.IsFinished = true; throw; }
        if (!more) { c.IsFinished = true; return; }

        switch (c.Routine.Current)
        {
            case YieldInstruction y: c.Wait = y; break;
            case Coroutine other: c.WaitingOn = other; break;
            case IEnumerator nested: c.WaitingOn = Start(nested, c.Owner); break;
            default: break; // null or unknown: resume next frame
        }
    }
}

public static class CoroutineExtensions
{
    static CoroutineSystem Sys(Scene s) => s.GetSystem<CoroutineSystem>() ?? s.AddSystem(new CoroutineSystem());

    /// <summary>Start a coroutine owned by this component (it stops when the entity is destroyed).</summary>
    public static Coroutine StartCoroutine(this Component owner, IEnumerator routine) => Sys(owner.Scene).Start(routine, owner);
    public static Coroutine StartCoroutine(this Scene scene, IEnumerator routine) => Sys(scene).Start(routine, null);
}
