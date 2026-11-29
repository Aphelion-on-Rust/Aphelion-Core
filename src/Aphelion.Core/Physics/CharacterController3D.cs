using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Physics;

[Flags] public enum CollisionFlags { None = 0, Sides = 1, Above = 2, Below = 4 }

/// <summary>
/// Kinematic capsule character controller (collide-and-depenetrate).
/// Call <see cref="Move"/> each frame with your desired displacement (apply gravity yourself).
/// </summary>
public sealed class CharacterController3D : Component
{
    readonly List<Collider3D> _hits = new();

    public float Radius { get; set; } = 0.4f;
    /// <summary>Total capsule height including caps.</summary>
    public float Height { get; set; } = 1.8f;
    /// <summary>Capsule center relative to the entity position.</summary>
    public Vector3 Center { get; set; } = new(0, 0.9f, 0);
    public float SlopeLimitDegrees { get; set; } = 45f;
    public bool IsGrounded { get; private set; }
    public CollisionFlags Flags { get; private set; }
    public Vector3 Velocity { get; private set; }

    public CollisionFlags Move(Vector3 motion)
    {
        var world = Scene.GetSystem<PhysicsWorld3D>();
        var flags = CollisionFlags.None;
        var start = Transform.WorldPosition;
        if (world == null) { Transform.WorldPosition += motion; return flags; }

        var capsule = new CapsuleShape(Radius, MathF.Max(0f, Height * 0.5f - Radius));
        float maxStep = MathF.Max(Radius * 0.5f, 0.05f);
        int steps = Math.Max(1, (int)MathF.Ceiling(motion.Length() / maxStep));
        var stepMove = motion / steps;
        float cosSlope = MathF.Cos(SlopeLimitDegrees * MathUtil.Deg2Rad);
        var pos = start + Center;

        for (int s = 0; s < steps; s++)
        {
            pos += stepMove;
            for (int iter = 0; iter < 4; iter++)
            {
                var me = new ShapeInstance3D(capsule, pos, Quaternion.Identity, 1f);
                _hits.Clear();
                world.QueryBounds(me.Bounds, _hits);
                bool any = false;
                foreach (var col in _hits)
                {
                    if (col.Entity == Entity || col.IsTrigger) continue;
                    for (int p = 0; p < col.PartCount; p++)
                    {
                        me = new ShapeInstance3D(capsule, pos, Quaternion.Identity, 1f);
                        if (!world.Collide(me, col.GetWorldPart(p), out var c)) continue;
                        pos -= c.Normal * c.Depth;           // push out along the surface normal
                        var surface = -c.Normal;             // normal pointing toward the character
                        if (surface.Y >= cosSlope) flags |= CollisionFlags.Below;
                        else if (surface.Y < -0.7f) flags |= CollisionFlags.Above;
                        else flags |= CollisionFlags.Sides;
                        any = true;
                    }
                }
                if (!any) break;
            }
        }

        Transform.WorldPosition = pos - Center;
        Flags = flags;
        IsGrounded = (flags & CollisionFlags.Below) != 0;
        float dt = Scene != null ? 1f / 60f : 1f;
        Velocity = (Transform.WorldPosition - start) / dt;
        return flags;
    }
}
