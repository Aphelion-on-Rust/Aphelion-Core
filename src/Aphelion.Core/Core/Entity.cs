using System;
using System.Collections.Generic;
using System.Numerics;

namespace Aphelion;

public sealed class Entity
{
    static int _nextId = 1;
    readonly List<Component> _components = new();

    public int Id { get; } = _nextId++;
    public string Name { get; set; }
    public string Tag { get; set; } = "Untagged";
    /// <summary>Physics / render layer, 0..31.</summary>
    public int Layer { get; set; }
    public Transform Transform { get; }
    public Scene Scene { get; }
    public bool ActiveSelf { get; set; } = true;
    public bool IsDestroyed { get; internal set; }

    public bool ActiveInHierarchy
    {
        get
        {
            for (var t = Transform; t != null; t = t.Parent)
                if (!t.Entity.ActiveSelf) return false;
            return true;
        }
    }

    internal IReadOnlyList<Component> ComponentList => _components;

    internal Entity(Scene scene, string name)
    {
        Scene = scene;
        Name = name;
        Transform = new Transform(this);
    }

    public T AddComponent<T>() where T : Component, new()
    {
        var c = new T { Entity = this };
        _components.Add(c);
        c.OnAttach();
        return c;
    }

    public T? GetComponent<T>() where T : class
    {
        for (int i = 0; i < _components.Count; i++)
            if (_components[i] is T t) return t;
        return null;
    }

    public IEnumerable<T> GetComponents<T>() where T : class
    {
        for (int i = 0; i < _components.Count; i++)
            if (_components[i] is T t) yield return t;
    }

    public T? GetComponentInChildren<T>() where T : class
    {
        var self = GetComponent<T>();
        if (self != null) return self;
        foreach (var child in Transform.Children)
        {
            var r = child.Entity.GetComponentInChildren<T>();
            if (r != null) return r;
        }
        return null;
    }

    public void RemoveComponent(Component c)
    {
        if (_components.Remove(c)) c.OnDestroy();
    }

    public void Destroy() => Scene.QueueDestroy(this);

    internal void DestroyNow()
    {
        if (IsDestroyed) return;
        IsDestroyed = true;
        for (int i = Transform.Children.Count - 1; i >= 0; i--) Transform.Children[i].Entity.DestroyNow();
        for (int i = _components.Count - 1; i >= 0; i--) _components[i].OnDestroy();
        _components.Clear();
        Transform.SetParent(null);
    }

    public override string ToString() => $"Entity#{Id}({Name})";
}
