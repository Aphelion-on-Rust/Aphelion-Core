using System;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Physics2D;

/// <summary>
/// Base class for 2D constraints between this entity's <see cref="Rigidbody2D"/> and either another body or a fixed world point.
/// Solved with sequential impulses + Baumgarte stabilization inside <see cref="PhysicsWorld2D"/>.
/// </summary>
public abstract class Joint2D : Component
{
    /// <summary>The other body. Null = attach to a fixed point in the world (<see cref="AnchorB"/> is then a world position).</summary>
    public Rigidbody2D? Connected { get; set; }
    /// <summary>Anchor in this body's local space.</summary>
    public Vector2 AnchorA { get; set; }
    /// <summary>Anchor in <see cref="Connected"/>'s local space, or a WORLD position when Connected is null.</summary>
    public Vector2 AnchorB { get; set; }
    /// <summary>Position-error correction strength per step (0..1).</summary>
    public float Beta { get; set; } = 0.2f;

    internal abstract void Solve(float dt, int iteration);

    protected struct Ends
    {
        public Rigidbody2D A; public Rigidbody2D? B;
        public Vector2 PosA, PosB, RA, RB, WorldA, WorldB;
        public float InvMA, InvMB, InvIA, InvIB;
    }

    protected bool TryGetEnds(out Ends e)
    {
        e = default;
        var a = Entity.GetComponent<Rigidbody2D>();
        if (a == null || (Connected != null && Connected.Entity.IsDestroyed)) return false;
        e.A = a; e.B = Connected;
        e.PosA = a.Position; e.RA = MathUtil.Rotate(AnchorA, a.Rotation); e.WorldA = e.PosA + e.RA;
        e.InvMA = a.InverseMass; e.InvIA = a.InverseInertia;
        if (Connected != null)
        {
            e.PosB = Connected.Position; e.RB = MathUtil.Rotate(AnchorB, Connected.Rotation); e.WorldB = e.PosB + e.RB;
            e.InvMB = Connected.InverseMass; e.InvIB = Connected.InverseInertia;
        }
        else { e.PosB = AnchorB; e.RB = Vector2.Zero; e.WorldB = AnchorB; }
        return true;
    }

    protected static Vector2 Perp(float w, Vector2 r) => new(-w * r.Y, w * r.X);
    protected static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    protected static Vector2 RelativeVelocity(in Ends e)
    {
        var vb = e.B != null ? e.B.Velocity + Perp(e.B.AngularVelocity, e.RB) : Vector2.Zero;
        var va = e.A.Velocity + Perp(e.A.AngularVelocity, e.RA);
        return vb - va;
    }

    protected static void ApplyImpulse(in Ends e, Vector2 p)
    {
        e.A.Velocity -= p * e.InvMA; e.A.AngularVelocity -= e.InvIA * Cross(e.RA, p);
        if (e.B != null) { e.B.Velocity += p * e.InvMB; e.B.AngularVelocity += e.InvIB * Cross(e.RB, p); }
    }

    protected internal override void OnAttach() => Scene.GetSystem<PhysicsWorld2D>()?.Register(this);
    protected internal override void OnDestroy() => Scene.GetSystem<PhysicsWorld2D>()?.Unregister(this);
}

/// <summary>Keeps two anchors at a fixed distance (rod), or acts as a spring (<see cref="Frequency"/> &gt; 0) or rope (<see cref="OnlyWhenStretched"/>).</summary>
public sealed class DistanceJoint2D : Joint2D
{
    public float Distance { get; set; } = 1f;
    /// <summary>0 = rigid. &gt; 0 = spring oscillation frequency in Hz.</summary>
    public float Frequency { get; set; }
    public float DampingRatio { get; set; } = 0.3f;
    /// <summary>Only pull when farther apart than <see cref="Distance"/> (a rope instead of a rod).</summary>
    public bool OnlyWhenStretched { get; set; }

    internal override void Solve(float dt, int iteration)
    {
        if (Frequency > 0f && iteration > 0) return;        // springs are applied once per step
        if (!TryGetEnds(out var e)) return;
        var d = e.WorldB - e.WorldA; float len = d.Length();
        if (len < 1e-6f) return;
        if (OnlyWhenStretched && len <= Distance) return;
        var n = d / len;
        float C = len - Distance;
        float cdot = Vector2.Dot(n, RelativeVelocity(e));
        float raN = Cross(e.RA, n), rbN = Cross(e.RB, n);
        float k = e.InvMA + e.InvMB + e.InvIA * raN * raN + e.InvIB * rbN * rbN;
        if (k <= 0f) return;

        float lambda;
        if (Frequency <= 0f) lambda = -(cdot + Beta / MathF.Max(dt, 1e-5f) * C) / k;
        else
        {
            float m = 1f / k, w = 2f * MathF.PI * Frequency;
            lambda = -(m * w * w * C + 2f * m * DampingRatio * w * cdot) * dt;
        }
        ApplyImpulse(e, n * lambda);
    }
}

/// <summary>Pins two anchors together so the bodies can only rotate around that point. Optional motor.</summary>
public sealed class HingeJoint2D : Joint2D
{
    public bool UseMotor { get; set; }
    /// <summary>Target relative angular speed (rad/s).</summary>
    public float MotorSpeed { get; set; }
    public float MaxMotorTorque { get; set; } = 100f;

    protected internal override void OnStart()
    {
        // a hinge only makes sense if the bodies are allowed to rotate
        var a = Entity.GetComponent<Rigidbody2D>(); if (a != null) a.FreezeRotation = false;
        if (Connected != null) Connected.FreezeRotation = false;
    }

    internal override void Solve(float dt, int iteration)
    {
        if (!TryGetEnds(out var e)) return;
        var c = e.WorldB - e.WorldA;
        var rhs = -(RelativeVelocity(e) + c * (Beta / MathF.Max(dt, 1e-5f)));

        float mA = e.InvMA, mB = e.InvMB, iA = e.InvIA, iB = e.InvIB;
        float k11 = mA + mB + iA * e.RA.Y * e.RA.Y + iB * e.RB.Y * e.RB.Y;
        float k12 = -iA * e.RA.X * e.RA.Y - iB * e.RB.X * e.RB.Y;
        float k22 = mA + mB + iA * e.RA.X * e.RA.X + iB * e.RB.X * e.RB.X;
        float det = k11 * k22 - k12 * k12;
        if (MathF.Abs(det) > 1e-9f)
        {
            var imp = new Vector2((k22 * rhs.X - k12 * rhs.Y) / det, (k11 * rhs.Y - k12 * rhs.X) / det);
            ApplyImpulse(e, imp);
        }

        if (UseMotor && (iA + iB) > 0f)
        {
            float wb = e.B?.AngularVelocity ?? 0f;
            float cdot = wb - e.A.AngularVelocity - MotorSpeed;
            float imp = MathUtil.Clamp(-cdot / (iA + iB), -MaxMotorTorque * dt, MaxMotorTorque * dt);
            e.A.AngularVelocity -= iA * imp;
            if (e.B != null) e.B.AngularVelocity += iB * imp;
        }
    }
}
