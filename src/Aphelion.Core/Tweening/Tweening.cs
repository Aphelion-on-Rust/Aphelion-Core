using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;

namespace Aphelion.Tweening;

public enum Ease
{
    Linear, QuadIn, QuadOut, QuadInOut, CubicIn, CubicOut, CubicInOut,
    SineInOut, BackOut, BounceOut, ElasticOut
}

public static class Easing
{
    public static float Evaluate(Ease e, float t)
    {
        t = MathUtil.Saturate(t);
        switch (e)
        {
            case Ease.QuadIn: return t * t;
            case Ease.QuadOut: return 1f - (1f - t) * (1f - t);
            case Ease.QuadInOut: return t < 0.5f ? 2f * t * t : 1f - MathF.Pow(-2f * t + 2f, 2f) / 2f;
            case Ease.CubicIn: return t * t * t;
            case Ease.CubicOut: return 1f - MathF.Pow(1f - t, 3f);
            case Ease.CubicInOut: return t < 0.5f ? 4f * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 3f) / 2f;
            case Ease.SineInOut: return -(MathF.Cos(MathF.PI * t) - 1f) / 2f;
            case Ease.BackOut: { const float c1 = 1.70158f, c3 = c1 + 1f; return 1f + c3 * MathF.Pow(t - 1f, 3f) + c1 * MathF.Pow(t - 1f, 2f); }
            case Ease.BounceOut:
                {
                    const float n1 = 7.5625f, d1 = 2.75f;
                    if (t < 1f / d1) return n1 * t * t;
                    if (t < 2f / d1) { t -= 1.5f / d1; return n1 * t * t + 0.75f; }
                    if (t < 2.5f / d1) { t -= 2.25f / d1; return n1 * t * t + 0.9375f; }
                    t -= 2.625f / d1; return n1 * t * t + 0.984375f;
                }
            case Ease.ElasticOut:
                {
                    if (t <= 0f) return 0f; if (t >= 1f) return 1f;
                    const float c4 = 2f * MathF.PI / 3f;
                    return MathF.Pow(2f, -10f * t) * MathF.Sin((t * 10f - 0.75f) * c4) + 1f;
                }
            default: return t;
        }
    }
}

public sealed class Tween
{
    internal float Elapsed;
    internal int Iteration;
    public float Duration { get; }
    public float Delay { get; set; }
    public Ease Ease { get; set; }
    /// <summary>0 = play once, N = repeat N more times, -1 = forever.</summary>
    public int Repeat { get; set; }
    public bool Yoyo { get; set; }
    public bool IsFinished { get; internal set; }
    internal Action<float> OnUpdate;
    public event Action? Completed;

    internal Tween(float duration, Ease ease, Action<float> onUpdate) { Duration = MathF.Max(duration, 1e-5f); Ease = ease; OnUpdate = onUpdate; }

    public void Cancel() => IsFinished = true;
    public Tween OnComplete(Action a) { Completed += a; return this; }
    public Tween SetDelay(float d) { Delay = d; return this; }
    public Tween SetRepeat(int n, bool yoyo = false) { Repeat = n; Yoyo = yoyo; return this; }
    internal void RaiseCompleted() => Completed?.Invoke();
}

/// <summary>Runs tweens and delayed callbacks. Added to every scene by <c>Game.CreateDefaultScene</c>.</summary>
public sealed class TweenSystem : ISceneSystem
{
    readonly List<Tween> _tweens = new();
    readonly List<Tween> _add = new();

    public int Order => 500;
    public void Initialize(Scene scene) { }
    public void FixedUpdate(float fixedDt) { }
    public void Shutdown() { _tweens.Clear(); _add.Clear(); }

    /// <summary>Calls <paramref name="onUpdate"/> with the eased progress 0..1.</summary>
    public Tween Value(float duration, Action<float> onUpdate, Ease ease = Ease.QuadOut)
    {
        var t = new Tween(duration, ease, onUpdate);
        _add.Add(t); return t;
    }

    public Tween Float(float from, float to, float duration, Action<float> set, Ease ease = Ease.QuadOut) =>
        Value(duration, p => set(MathUtil.Lerp(from, to, p)), ease);

    public Tween Vec3(Vector3 from, Vector3 to, float duration, Action<Vector3> set, Ease ease = Ease.QuadOut) =>
        Value(duration, p => set(System.Numerics.Vector3.Lerp(from, to, p)), ease);

    /// <summary>Runs <paramref name="action"/> once after <paramref name="seconds"/>.</summary>
    public Tween After(float seconds, Action action) => Value(MathF.Max(seconds, 1e-5f), _ => { }, Ease.Linear).OnComplete(action);

    static float Eval(Tween t, float p) => Easing.Evaluate(t.Ease, t.Yoyo && (t.Iteration % 2 == 1) ? 1f - p : p);

    public void Update(float dt)
    {
        if (_add.Count > 0) { _tweens.AddRange(_add); _add.Clear(); }
        for (int i = _tweens.Count - 1; i >= 0; i--)
        {
            var t = _tweens[i];
            if (t.IsFinished) { _tweens.RemoveAt(i); continue; }
            float step = dt;
            if (t.Delay > 0f) { t.Delay -= dt; if (t.Delay > 0f) continue; step = -t.Delay; t.Delay = 0f; }
            t.Elapsed += step;
            while (t.Elapsed >= t.Duration && !t.IsFinished)
            {
                t.Elapsed -= t.Duration;
                t.OnUpdate(Eval(t, 1f));
                if (t.Repeat == 0) { t.IsFinished = true; t.RaiseCompleted(); break; }
                if (t.Repeat > 0) t.Repeat--;
                t.Iteration++;
            }
            if (!t.IsFinished) t.OnUpdate(Eval(t, t.Elapsed / t.Duration));
            else _tweens.RemoveAt(i);
        }
    }
}

public static class TweenExtensions
{
    public static TweenSystem Tweens(this Scene scene) => scene.GetSystem<TweenSystem>() ?? scene.AddSystem(new TweenSystem());

    public static Tween MoveTo(this Transform t, Vector3 to, float duration, Ease ease = Ease.QuadOut)
    {
        var from = t.WorldPosition;
        return t.Entity.Scene.Tweens().Vec3(from, to, duration, v => { if (!t.Entity.IsDestroyed) t.WorldPosition = v; }, ease);
    }

    public static Tween ScaleTo(this Transform t, Vector3 to, float duration, Ease ease = Ease.QuadOut)
    {
        var from = t.LocalScale;
        return t.Entity.Scene.Tweens().Vec3(from, to, duration, v => { if (!t.Entity.IsDestroyed) t.LocalScale = v; }, ease);
    }

    public static Tween FadeTo(this SpriteRenderer sr, float alpha, float duration, Ease ease = Ease.Linear)
    {
        var from = sr.Tint;
        return sr.Entity.Scene.Tweens().Float(from.A, alpha, duration, a => sr.Tint = from.WithAlpha(a), ease);
    }
}
