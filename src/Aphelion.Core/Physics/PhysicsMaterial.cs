using System;

namespace Aphelion.Physics;

public sealed class PhysicsMaterial
{
    public float Friction { get; set; } = 0.5f;
    public float Restitution { get; set; }
    public static PhysicsMaterial Default { get; } = new();
    public static float CombineFriction(PhysicsMaterial a, PhysicsMaterial b) => MathF.Sqrt(a.Friction * b.Friction);
    public static float CombineRestitution(PhysicsMaterial a, PhysicsMaterial b) => MathF.Max(a.Restitution, b.Restitution);
}
