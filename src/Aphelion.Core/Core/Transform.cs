using System;
using System.Collections.Generic;
using System.Numerics;

namespace Aphelion;

/// <summary>
/// Position / rotation / scale with parent-child hierarchy.
/// Conventions: right-handed, Y up, forward = -Z (same as System.Numerics / OpenGL).
/// Matrices use System.Numerics row-vector convention: v' = v * M.
/// </summary>
public sealed class Transform
{
    Vector3 _pos;
    Quaternion _rot = Quaternion.Identity;
    Vector3 _scale = Vector3.One;
    Transform? _parent;
    readonly List<Transform> _children = new();
    Matrix4x4 _world = Matrix4x4.Identity;
    bool _dirty = true;

    public Entity Entity { get; }

    /// <summary>Incremented whenever this transform's world matrix may have changed (includes parent changes).</summary>
    public int Version { get; private set; }

    internal Transform(Entity e) { Entity = e; }

    public Transform? Parent => _parent;
    public IReadOnlyList<Transform> Children => _children;

    public Vector3 LocalPosition { get => _pos; set { _pos = value; MarkDirty(); } }
    public Quaternion LocalRotation { get => _rot; set { _rot = Quaternion.Normalize(value); MarkDirty(); } }
    public Vector3 LocalScale { get => _scale; set { _scale = value; MarkDirty(); } }

    public Matrix4x4 LocalMatrix =>
        Matrix4x4.CreateScale(_scale) * Matrix4x4.CreateFromQuaternion(_rot) * Matrix4x4.CreateTranslation(_pos);

    public Matrix4x4 WorldMatrix
    {
        get
        {
            if (_dirty)
            {
                _world = _parent == null ? LocalMatrix : LocalMatrix * _parent.WorldMatrix;
                _dirty = false;
            }
            return _world;
        }
    }

    public Vector3 WorldPosition
    {
        get => WorldMatrix.Translation;
        set
        {
            if (_parent == null) LocalPosition = value;
            else
            {
                Matrix4x4.Invert(_parent.WorldMatrix, out var inv);
                LocalPosition = Vector3.Transform(value, inv);
            }
        }
    }

    public Quaternion WorldRotation
    {
        get
        {
            if (_parent == null) return _rot;
            Matrix4x4.Decompose(WorldMatrix, out _, out var r, out _);
            return Quaternion.Normalize(r);
        }
        set
        {
            if (_parent == null) LocalRotation = value;
            else LocalRotation = Quaternion.Concatenate(value, Quaternion.Inverse(_parent.WorldRotation));
        }
    }

    /// <summary>Approximate world scale (decomposed from the world matrix).</summary>
    public Vector3 LossyScale
    {
        get
        {
            if (_parent == null) return _scale;
            Matrix4x4.Decompose(WorldMatrix, out var s, out _, out _);
            return s;
        }
    }

    public Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, WorldRotation);
    public Vector3 Right => Vector3.Transform(Vector3.UnitX, WorldRotation);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, WorldRotation);

    public void SetParent(Transform? parent, bool keepWorldPosition = false)
    {
        if (parent == _parent) return;
        for (var p = parent; p != null; p = p._parent)
            if (p == this) throw new InvalidOperationException("Cannot parent a transform to its own descendant.");

        Vector3 wp = WorldPosition; Quaternion wr = WorldRotation;
        _parent?._children.Remove(this);
        _parent = parent;
        _parent?._children.Add(this);
        if (keepWorldPosition) { WorldPosition = wp; WorldRotation = wr; }
        MarkDirty();
    }

    public void LookAt(Vector3 target, Vector3 up)
    {
        var f = target - WorldPosition;
        if (f.LengthSquared() < 1e-10f) return;
        f = Vector3.Normalize(f);
        // Build a rotation whose -Z axis points along f.
        var z = -f;
        var x = Vector3.Cross(up, z);
        if (x.LengthSquared() < 1e-10f) x = Vector3.UnitX;
        x = Vector3.Normalize(x);
        var y = Vector3.Cross(z, x);
        var m = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
        WorldRotation = Quaternion.CreateFromRotationMatrix(m);
    }

    public void Translate(Vector3 delta) => WorldPosition += delta;

    void MarkDirty()
    {
        _dirty = true;
        Version++;
        for (int i = 0; i < _children.Count; i++) _children[i].MarkDirty();
    }
}
