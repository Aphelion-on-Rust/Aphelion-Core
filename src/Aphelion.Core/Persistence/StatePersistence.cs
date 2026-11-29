using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Text.Json;

namespace Aphelion;

/// <summary>Mark a field or property on a component to survive `aphelion dev` hot reloads (values are carried as JSON).</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class PersistAttribute : Attribute { }

/// <summary>Keeps this entity's position/rotation/scale across hot reloads (matched by entity name).</summary>
public sealed class PersistTransform : Component { }

/// <summary>
/// Captures [Persist] members and <see cref="PersistTransform"/> entities from a scene and re-applies them to a freshly built one.
/// Entities are matched by name (+ order among same-named entities) and components by type name, so renaming things resets them.
/// Values travel as JSON so they survive the old assembly being unloaded: use simple types (numbers, strings, bools, enums, Vector2/3, Quaternion, lists/arrays of those).
/// </summary>
public sealed class StateSnapshot
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    readonly Dictionary<string, string> _values = new();
    public int Count => _values.Count;

    static string EntityKey(Entity e, Dictionary<string, int> seen)
    {
        seen.TryGetValue(e.Name, out int n); seen[e.Name] = n + 1;
        return e.Name + "#" + n;
    }

    public static StateSnapshot Capture(Scene scene)
    {
        var snap = new StateSnapshot();
        var seen = new Dictionary<string, int>();
        foreach (var e in scene.Entities)
        {
            if (e.IsDestroyed) continue;
            string ek = EntityKey(e, seen);
            var typeCounts = new Dictionary<string, int>();
            foreach (var c in e.ComponentList)
            {
                var type = c.GetType();
                string tn = type.FullName ?? type.Name;
                typeCounts.TryGetValue(tn, out int tc); typeCounts[tn] = tc + 1;
                string ck = ek + "/" + tn + "#" + tc;

                if (c is PersistTransform)
                {
                    var t = e.Transform;
                    snap._values[ek + "/__transform"] = JsonSerializer.Serialize(
                        new float[] { t.LocalPosition.X, t.LocalPosition.Y, t.LocalPosition.Z, t.LocalRotation.X, t.LocalRotation.Y, t.LocalRotation.Z, t.LocalRotation.W, t.LocalScale.X, t.LocalScale.Y, t.LocalScale.Z });
                }
                foreach (var m in PersistMembers(type))
                {
                    try
                    {
                        object? v = m is FieldInfo f ? f.GetValue(c) : ((PropertyInfo)m).GetValue(c);
                        snap._values[ck + "/" + m.Name] = JsonSerializer.Serialize(v, Json);
                    }
                    catch (Exception ex) { Log.Warn($"[Persist] could not capture {type.Name}.{m.Name}: {ex.Message}"); }
                }
            }
        }
        return snap;
    }

    /// <summary>Applies captured values to the new scene. Returns how many values were restored.</summary>
    public int Restore(Scene scene)
    {
        int restored = 0;
        var seen = new Dictionary<string, int>();
        foreach (var e in scene.Entities)
        {
            if (e.IsDestroyed) continue;
            string ek = EntityKey(e, seen);
            if (e.GetComponent<PersistTransform>() != null && _values.TryGetValue(ek + "/__transform", out var tj))
            {
                var a = JsonSerializer.Deserialize<float[]>(tj);
                if (a != null && a.Length == 10)
                {
                    e.Transform.LocalPosition = new Vector3(a[0], a[1], a[2]);
                    e.Transform.LocalRotation = new Quaternion(a[3], a[4], a[5], a[6]);
                    e.Transform.LocalScale = new Vector3(a[7], a[8], a[9]);
                    restored++;
                }
            }
            var typeCounts = new Dictionary<string, int>();
            foreach (var c in e.ComponentList)
            {
                var type = c.GetType();
                string tn = type.FullName ?? type.Name;
                typeCounts.TryGetValue(tn, out int tc); typeCounts[tn] = tc + 1;
                string ck = ek + "/" + tn + "#" + tc;
                foreach (var m in PersistMembers(type))
                {
                    if (!_values.TryGetValue(ck + "/" + m.Name, out var json)) continue;
                    try
                    {
                        if (m is FieldInfo f) f.SetValue(c, JsonSerializer.Deserialize(json, f.FieldType, Json));
                        else { var p = (PropertyInfo)m; p.SetValue(c, JsonSerializer.Deserialize(json, p.PropertyType, Json)); }
                        restored++;
                    }
                    catch (Exception ex) { Log.Warn($"[Persist] could not restore {type.Name}.{m.Name}: {ex.Message}"); }
                }
            }
        }
        return restored;
    }

    static IEnumerable<MemberInfo> PersistMembers(Type type)
    {
        foreach (var f in type.GetFields(Flags)) if (f.GetCustomAttribute<PersistAttribute>() != null) yield return f;
        foreach (var p in type.GetProperties(Flags))
            if (p.GetCustomAttribute<PersistAttribute>() != null && p.CanRead && p.CanWrite) yield return p;
    }
}
