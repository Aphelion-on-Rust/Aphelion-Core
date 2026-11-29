using System;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

/// <summary>Smoothly follows a target, optionally clamped to world bounds, with screen shake.</summary>
public sealed class CameraFollow2D : Component
{
    readonly Random _rng = new(5);
    float _shakeTime, _shakeDuration, _shakeMagnitude;

    public Transform? Target { get; set; }
    public Vector2 Offset { get; set; }
    /// <summary>Time constant in seconds (0 = snap instantly).</summary>
    public float Smoothing { get; set; } = 0.12f;
    /// <summary>World rectangle the VIEW must stay inside (the camera center is clamped accordingly).</summary>
    public Bounds2? Limits { get; set; }

    public void Shake(float duration, float magnitude) { _shakeTime = _shakeDuration = duration; _shakeMagnitude = magnitude; }

    /// <summary>Teleport to the target without smoothing (call after loading a level).</summary>
    public void Snap()
    {
        if (Target == null) return;
        var p = Transform.WorldPosition; var t = Target.WorldPosition;
        Transform.WorldPosition = Clamp(new Vector3(t.X + Offset.X, t.Y + Offset.Y, p.Z));
    }

    protected internal override void LateUpdate(float dt)
    {
        if (Target == null) return;
        var p = Transform.WorldPosition; var t = Target.WorldPosition;
        var goal = new Vector2(t.X + Offset.X, t.Y + Offset.Y);
        float k = Smoothing <= 0f ? 1f : 1f - MathF.Exp(-dt / Smoothing);
        var next = new Vector3(MathUtil.Lerp(p.X, goal.X, k), MathUtil.Lerp(p.Y, goal.Y, k), p.Z);
        next = Clamp(next);
        if (_shakeTime > 0f)
        {
            _shakeTime -= dt;
            float f = MathF.Max(0f, _shakeTime / MathF.Max(_shakeDuration, 1e-4f)) * _shakeMagnitude;
            next += new Vector3(((float)_rng.NextDouble() * 2f - 1f) * f, ((float)_rng.NextDouble() * 2f - 1f) * f, 0f);
        }
        Transform.WorldPosition = next;
    }

    Vector3 Clamp(Vector3 p)
    {
        var cam = Entity.GetComponent<Camera>();
        if (Limits == null || cam == null || cam.Projection != ProjectionMode.Orthographic) return p;
        var l = Limits.Value;
        float hh = cam.OrthographicSize, hw = hh * cam.Aspect;
        float minX = l.Min.X + hw, maxX = l.Max.X - hw, minY = l.Min.Y + hh, maxY = l.Max.Y - hh;
        p.X = minX > maxX ? (l.Min.X + l.Max.X) * 0.5f : MathUtil.Clamp(p.X, minX, maxX);
        p.Y = minY > maxY ? (l.Min.Y + l.Max.Y) * 0.5f : MathUtil.Clamp(p.Y, minY, maxY);
        return p;
    }
}
