using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;

namespace Aphelion.Effects;

public enum EmitterShape { Point, Circle, Sphere, Box, Cone, Fan }

public struct Particle
{
    public Vector3 Position, Velocity;
    public float Age, Lifetime, Size;
    public Color Color;
}

/// <summary>
/// CPU particle system, rendered as camera-facing sprites by <see cref="RenderSystem"/>.
/// Simulation is deterministic for a given <see cref="Seed"/>.
/// </summary>
public sealed class ParticleSystem : Component
{
    static Sprite? _white;
    Random _rng = new(1);
    Particle[] _p = new Particle[256];
    int _count;
    float _emitAcc;

    public int Seed { get => _seed; set { _seed = value; _rng = new Random(value); } }
    int _seed = 1;

    public int MaxParticles { get; set; } = 1000;
    public float EmissionRate { get; set; } = 30f;
    public bool Playing { get; set; } = true;
    public bool Loop { get; set; } = true;
    public Vector2 Lifetime { get; set; } = new(0.8f, 1.5f);
    public Vector2 Speed { get; set; } = new(0.5f, 1.5f);
    public Vector2 StartSize { get; set; } = new(0.1f, 0.2f);
    /// <summary>Size multiplier reached at end of life.</summary>
    public float EndSizeScale { get; set; } = 0f;
    public Color StartColor { get; set; } = Color.White;
    public Color EndColor { get; set; } = new(1, 1, 1, 0);
    public Vector3 Gravity { get; set; } = new(0, -1f, 0);
    public EmitterShape Shape { get; set; } = EmitterShape.Cone;
    public float ShapeRadius { get; set; } = 0.1f;
    public Vector3 ShapeBox { get; set; } = Vector3.One;
    public float ConeAngleDegrees { get; set; } = 25f;
    /// <summary>For <see cref="EmitterShape.Fan"/>: emission direction range in degrees (math convention: 0 = +X, 90 = +Y).</summary>
    public float AngleMinDegrees { get; set; } = 0f, AngleMaxDegrees { get; set; } = 360f;
    /// <summary>Direction particles fly toward (local +Y rotated by entity rotation).</summary>
    public bool WorldSpace { get; set; } = true;
    public int SortingLayer { get; set; } = 10;
    public Sprite? Sprite { get; set; }

    public int Count => _count;
    public ReadOnlySpan<Particle> Particles => new(_p, 0, _count);

    public void Burst(int n) { for (int i = 0; i < n; i++) Emit(); }
    public void Clear() { _count = 0; }

    void Emit()
    {
        if (_count >= MaxParticles) return;
        if (_count == _p.Length) Array.Resize(ref _p, Math.Min(_p.Length * 2, Math.Max(MaxParticles, 1)));
        if (_count >= _p.Length) return;

        var rot = Transform.WorldRotation;
        var up = Vector3.Transform(Vector3.UnitY, rot);
        Vector3 offset = Vector3.Zero, dir = up;
        switch (Shape)
        {
            case EmitterShape.Circle: { float a = Rand(0, MathUtil.Pi * 2f), r = ShapeRadius * MathF.Sqrt(Rand(0, 1)); offset = Vector3.Transform(new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r), rot); break; }
            case EmitterShape.Sphere: offset = RandomUnit() * ShapeRadius * MathF.Cbrt(Rand(0, 1)); dir = MathUtil.SafeNormalize(offset, up); break;
            case EmitterShape.Box: offset = Vector3.Transform(new Vector3(Rand(-.5f, .5f), Rand(-.5f, .5f), Rand(-.5f, .5f)) * ShapeBox, rot); break;
            case EmitterShape.Fan:
                {
                    float a = Rand(AngleMinDegrees, AngleMaxDegrees) * MathUtil.Deg2Rad;
                    dir = new Vector3(MathF.Cos(a), MathF.Sin(a), 0f); break;
                }
            case EmitterShape.Cone:
                {
                    float spread = ConeAngleDegrees * MathUtil.Deg2Rad, a = Rand(0, MathUtil.Pi * 2f), s = MathF.Tan(Rand(0, spread));
                    var local = Vector3.Normalize(new Vector3(MathF.Cos(a) * s, 1f, MathF.Sin(a) * s));
                    dir = Vector3.Transform(local, rot); break;
                }
        }
        float speed = Rand(Speed.X, Speed.Y);
        _p[_count++] = new Particle
        {
            Position = Transform.WorldPosition + offset,
            Velocity = dir * speed,
            Lifetime = Rand(Lifetime.X, Lifetime.Y),
            Size = Rand(StartSize.X, StartSize.Y),
            Color = StartColor
        };
    }

    float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);
    Vector3 RandomUnit()
    {
        float z = Rand(-1, 1), a = Rand(0, MathUtil.Pi * 2f), r = MathF.Sqrt(MathF.Max(0, 1 - z * z));
        return new Vector3(r * MathF.Cos(a), z, r * MathF.Sin(a));
    }

    /// <summary>Advance the simulation (called automatically each frame; public for tools/tests).</summary>
    public void Simulate(float dt)
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            ref var p = ref _p[i];
            p.Age += dt;
            if (p.Age >= p.Lifetime) { _p[i] = _p[--_count]; continue; }
            p.Velocity += Gravity * dt;
            p.Position += p.Velocity * dt;
            float t = p.Age / p.Lifetime;
            p.Color = Color.Lerp(StartColor, EndColor, t);
        }
        if (Playing)
        {
            _emitAcc += EmissionRate * dt;
            while (_emitAcc >= 1f) { Emit(); _emitAcc -= 1f; }
        }
    }

    protected internal override void Update(float dt) => Simulate(dt);

    internal void AppendSprites(List<SpriteDrawItem> list)
    {
        _white ??= new Sprite(Texture2D.FromColor(Color.White, 2)) { PixelsPerUnit = 1f };
        var sprite = Sprite ?? _white;
        for (int i = 0; i < _count; i++)
        {
            ref readonly var p = ref _p[i];
            float t = p.Age / p.Lifetime;
            float size = p.Size * MathUtil.Lerp(1f, EndSizeScale, t);
            list.Add(new SpriteDrawItem
            {
                Sprite = sprite, World = Matrix4x4.CreateTranslation(p.Position), Size = new Vector2(size, size),
                Tint = p.Color, SortingLayer = SortingLayer, Depth = p.Position.Z
            });
        }
    }
}
