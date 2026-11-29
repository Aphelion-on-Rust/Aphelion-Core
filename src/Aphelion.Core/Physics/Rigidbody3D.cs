using System;
using System.Numerics;

namespace Aphelion.Physics;

public enum ForceMode { Force, Impulse, Acceleration, VelocityChange }

/// <summary>
/// Linear rigid body. v0.0.1 limitation: contacts do not generate torque (angular velocity is only integrated).
/// </summary>
public sealed class Rigidbody3D : Component
{
    Vector3 _force;
    Vector3 _prevPos;
    bool _hasPrev;

    public float Mass { get; set; } = 1f;
    public bool UseGravity { get; set; } = true;
    public bool IsKinematic { get; set; }
    /// <summary>Linear damping (1/s).</summary>
    public float Drag { get; set; } = 0.0f;
    public float AngularDrag { get; set; } = 0.05f;
    public Vector3 Velocity { get; set; }
    public Vector3 AngularVelocity { get; set; }
    public float InverseMass => IsKinematic || Mass <= 0f ? 0f : 1f / Mass;

    public void AddForce(Vector3 f, ForceMode mode = ForceMode.Force)
    {
        if (IsKinematic) return;
        switch (mode)
        {
            case ForceMode.Force: _force += f; break;
            case ForceMode.Acceleration: _force += f * Mass; break;
            case ForceMode.Impulse: Velocity += f * InverseMass; break;
            case ForceMode.VelocityChange: Velocity += f; break;
        }
    }

    public void AddTorque(Vector3 torque, float inertia = 1f) => AngularVelocity += torque / MathF.Max(inertia, 1e-4f);

    internal void Integrate(float dt, Vector3 gravity)
    {
        var pos = Transform.WorldPosition;
        if (IsKinematic)
        {
            Velocity = _hasPrev && dt > 0 ? (pos - _prevPos) / dt : Vector3.Zero;
            _prevPos = pos; _hasPrev = true;
            return;
        }
        if (UseGravity) Velocity += gravity * dt;
        Velocity += _force * InverseMass * dt;
        _force = Vector3.Zero;
        Velocity *= 1f / (1f + Drag * dt);
        pos += Velocity * dt;
        Transform.WorldPosition = pos;

        float w = AngularVelocity.Length();
        if (w > 1e-6f)
        {
            var dq = Quaternion.CreateFromAxisAngle(AngularVelocity / w, w * dt);
            Transform.WorldRotation = Quaternion.Normalize(Quaternion.Concatenate(Transform.WorldRotation, dq));
            AngularVelocity *= 1f / (1f + AngularDrag * dt);
        }
        _prevPos = Transform.WorldPosition; _hasPrev = true;
    }

    protected internal override void OnAttach() => Scene.GetSystem<PhysicsWorld3D>()?.Register(this);
    protected internal override void OnDestroy() => Scene.GetSystem<PhysicsWorld3D>()?.Unregister(this);
}

/// <summary>Applies a constant force / acceleration to the sibling Rigidbody3D every physics step.</summary>
public sealed class ConstantForce3D : Component
{
    public Vector3 Force { get; set; }
    public Vector3 Torque { get; set; }
    protected internal override void FixedUpdate(float dt)
    {
        var rb = Entity.GetComponent<Rigidbody3D>();
        if (rb == null) return;
        rb.AddForce(Force);
        if (Torque != Vector3.Zero) rb.AddTorque(Torque * dt);
    }
}
