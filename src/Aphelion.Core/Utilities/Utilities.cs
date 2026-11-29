using System;
using System.Collections.Generic;
using System.Numerics;

namespace Aphelion.Utilities;

/// <summary>Generic object pool: avoids garbage by reusing instances.</summary>
public sealed class ObjectPool<T> where T : class
{
    readonly Stack<T> _free = new();
    readonly Func<T> _create;
    readonly Action<T>? _onGet, _onRelease;

    public int FreeCount => _free.Count;
    public int TotalCreated { get; private set; }

    public ObjectPool(Func<T> create, Action<T>? onGet = null, Action<T>? onRelease = null, int prewarm = 0)
    {
        _create = create; _onGet = onGet; _onRelease = onRelease;
        for (int i = 0; i < prewarm; i++) { var o = create(); TotalCreated++; onRelease?.Invoke(o); _free.Push(o); }
    }

    public T Get()
    {
        T o;
        if (_free.Count > 0) o = _free.Pop(); else { o = _create(); TotalCreated++; }
        _onGet?.Invoke(o);
        return o;
    }

    public void Release(T item) { _onRelease?.Invoke(item); _free.Push(item); }
}

/// <summary>Pool of entities (bullets, particles, enemies): releasing deactivates, getting reactivates.</summary>
public sealed class EntityPool
{
    readonly ObjectPool<Entity> _pool;
    public int FreeCount => _pool.FreeCount;

    public EntityPool(Scene scene, Func<Scene, Entity> factory, int prewarm = 0)
    {
        _pool = new ObjectPool<Entity>(() => factory(scene), e => e.ActiveSelf = true, e => e.ActiveSelf = false, prewarm);
    }

    public Entity Get(Vector3 position)
    {
        var e = _pool.Get();
        e.Transform.WorldPosition = position;
        return e;
    }

    public void Release(Entity e) => _pool.Release(e);
}

/// <summary>Seedable random helper with the conveniences games use constantly.</summary>
public sealed class Rng
{
    Random _r;
    public int Seed { get; private set; }

    public Rng(int? seed = null) { Seed = seed ?? Environment.TickCount; _r = new Random(Seed); }
    public void Reseed(int seed) { Seed = seed; _r = new Random(seed); }

    public float Value => (float)_r.NextDouble();
    public float Range(float min, float max) => min + Value * (max - min);
    /// <summary>Integer in [min, max) (exclusive max).</summary>
    public int Range(int min, int max) => _r.Next(min, max);
    public bool Chance(float probability) => Value < probability;
    public T Pick<T>(IReadOnlyList<T> items) => items[_r.Next(items.Count)];

    public void Shuffle<T>(IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--) { int j = _r.Next(i + 1); (list[i], list[j]) = (list[j], list[i]); }
    }

    public Vector2 OnUnitCircle() { float a = Range(0f, MathF.PI * 2f); return new Vector2(MathF.Cos(a), MathF.Sin(a)); }
    public Vector2 InUnitCircle() => OnUnitCircle() * MathF.Sqrt(Value);
    public Vector3 OnUnitSphere()
    {
        float z = Range(-1f, 1f), a = Range(0f, MathF.PI * 2f), r = MathF.Sqrt(MathF.Max(0f, 1f - z * z));
        return new Vector3(r * MathF.Cos(a), r * MathF.Sin(a), z);
    }
}

/// <summary>Minimal enum-driven state machine. Call <see cref="Update"/> from a component.</summary>
public sealed class StateMachine<TState> where TState : struct, Enum
{
    sealed class Handlers { public Action? Enter, Exit; public Action<float>? Update; }
    readonly Dictionary<TState, Handlers> _states = new();
    bool _started;

    public TState Current { get; private set; }
    public TState Previous { get; private set; }
    public float TimeInState { get; private set; }

    public StateMachine<TState> On(TState state, Action? enter = null, Action<float>? update = null, Action? exit = null)
    {
        _states[state] = new Handlers { Enter = enter, Update = update, Exit = exit };
        return this;
    }

    public void Change(TState next)
    {
        if (_started && EqualityComparer<TState>.Default.Equals(next, Current)) return;
        if (_started && _states.TryGetValue(Current, out var old)) old.Exit?.Invoke();
        Previous = Current; Current = next; TimeInState = 0f; _started = true;
        if (_states.TryGetValue(next, out var h)) h.Enter?.Invoke();
    }

    public void Update(float dt)
    {
        if (!_started) return;
        TimeInState += dt;
        if (_states.TryGetValue(Current, out var h)) h.Update?.Invoke(dt);
    }
}

/// <summary>
/// Named entity factories ("prefabs" defined in code). Keep the library as an INSTANCE in your game module; a static
/// dictionary of lambdas would keep an old game assembly alive across hot reloads.
/// </summary>
public sealed class PrefabLibrary
{
    readonly Dictionary<string, Func<Scene, Vector3, Entity>> _factories = new();

    public PrefabLibrary Add(string name, Func<Scene, Vector3, Entity> factory) { _factories[name] = factory; return this; }
    public bool Has(string name) => _factories.ContainsKey(name);

    public Entity Spawn(Scene scene, string name, Vector3 position = default)
    {
        if (!_factories.TryGetValue(name, out var f)) throw new KeyNotFoundException($"No prefab named '{name}'.");
        return f(scene, position);
    }
}
