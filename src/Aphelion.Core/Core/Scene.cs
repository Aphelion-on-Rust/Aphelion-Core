using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Rendering;

namespace Aphelion;

/// <summary>A scene system runs once per scene (physics world, render gatherer, ...).</summary>
public interface ISceneSystem
{
    /// <summary>Lower runs first.</summary>
    int Order { get; }
    void Initialize(Scene scene);
    void FixedUpdate(float fixedDt);
    void Update(float dt);
    void Shutdown();
}

public sealed class Scene
{
    readonly List<Entity> _entities = new();
    readonly List<Entity> _destroyQueue = new();
    readonly List<ISceneSystem> _systems = new();

    public string Name { get; }
    public IReadOnlyList<Entity> Entities => _entities;

    /// <summary>The camera used for LOD selection and the default render view.</summary>
    public Camera? MainCamera { get; set; }
    /// <summary>Paused scenes are not updated but are still drawn (if visible).</summary>
    public bool Paused { get; set; }
    /// <summary>Invisible scenes are updated but not drawn.</summary>
    public bool Visible { get; set; } = true;

    public Scene(string name = "Scene") { Name = name; }

    public Entity CreateEntity(string name = "Entity") => CreateEntity(name, Vector3.Zero);

    public Entity CreateEntity(string name, Vector3 position)
    {
        var e = new Entity(this, name);
        e.Transform.LocalPosition = position;
        _entities.Add(e);
        return e;
    }

    public Entity? Find(string name)
    {
        for (int i = 0; i < _entities.Count; i++)
            if (_entities[i].Name == name && !_entities[i].IsDestroyed) return _entities[i];
        return null;
    }

    public IEnumerable<T> FindComponents<T>() where T : class
    {
        for (int i = 0; i < _entities.Count; i++)
        {
            var e = _entities[i];
            if (e.IsDestroyed || !e.ActiveInHierarchy) continue;
            foreach (var c in e.ComponentList) if (c is T t) yield return t;
        }
    }

    public T? FindComponentsFirst<T>() where T : class
    {
        foreach (var c in FindComponents<T>()) return c;
        return null;
    }

    // ---- systems ----
    public T AddSystem<T>(T system) where T : ISceneSystem
    {
        _systems.Add(system);
        _systems.Sort((a, b) => a.Order.CompareTo(b.Order));
        system.Initialize(this);
        return system;
    }

    public T? GetSystem<T>() where T : class, ISceneSystem
    {
        for (int i = 0; i < _systems.Count; i++) if (_systems[i] is T t) return t;
        return null;
    }

    internal void QueueDestroy(Entity e)
    {
        if (!e.IsDestroyed && !_destroyQueue.Contains(e)) _destroyQueue.Add(e);
    }

    // ---- frame stepping (driven by Game) ----
    public void FixedStep(float fixedDt)
    {
        ForEachActive(c => { if (!c.Started) StartComponent(c); c.FixedUpdate(fixedDt); });
        for (int i = 0; i < _systems.Count; i++) _systems[i].FixedUpdate(fixedDt);
    }

    public void Tick(float dt)
    {
        ForEachActive(c => { if (!c.Started) StartComponent(c); c.Update(dt); });
        for (int i = 0; i < _systems.Count; i++) _systems[i].Update(dt);
        ForEachActive(c => c.LateUpdate(dt));
        FlushDestroyed();
    }

    static void StartComponent(Component c) { c.Started = true; c.OnStart(); }

    void ForEachActive(Action<Component> action)
    {
        for (int i = 0; i < _entities.Count; i++)
        {
            var e = _entities[i];
            if (e.IsDestroyed || !e.ActiveInHierarchy) continue;
            var comps = e.ComponentList;
            for (int j = 0; j < comps.Count; j++)
                if (comps[j].Enabled) action(comps[j]);
        }
    }

    void FlushDestroyed()
    {
        if (_destroyQueue.Count == 0) return;
        for (int i = 0; i < _destroyQueue.Count; i++) _destroyQueue[i].DestroyNow();
        _entities.RemoveAll(e => e.IsDestroyed);
        _destroyQueue.Clear();
    }

    public void Shutdown()
    {
        foreach (var e in _entities) e.DestroyNow();
        _entities.Clear();
        foreach (var s in _systems) s.Shutdown();
        _systems.Clear();
    }
}
