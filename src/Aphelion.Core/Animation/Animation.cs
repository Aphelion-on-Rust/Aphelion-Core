using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Rendering;

namespace Aphelion.Animation;

public sealed class SpriteClip
{
    public string Name { get; }
    public IReadOnlyList<Sprite> Frames { get; }
    public float Fps { get; set; }
    public bool Loop { get; set; }

    public SpriteClip(string name, IReadOnlyList<Sprite> frames, float fps = 10f, bool loop = true)
    {
        if (frames.Count == 0) throw new ArgumentException("A clip needs at least one frame.");
        Name = name; Frames = frames; Fps = fps; Loop = loop;
    }
    public float Duration => Frames.Count / MathF.Max(Fps, 0.0001f);
}

/// <summary>Plays <see cref="SpriteClip"/>s on the sibling <see cref="SpriteRenderer"/>.</summary>
public sealed class Animator2D : Component
{
    readonly Dictionary<string, SpriteClip> _clips = new();
    float _time;
    SpriteRenderer? _sr;

    public SpriteClip? Current { get; private set; }
    public bool IsPlaying { get; private set; }
    public float Speed { get; set; } = 1f;
    public int FrameIndex { get; private set; }
    /// <summary>Raised when a non-looping clip reaches its last frame.</summary>
    public event Action<string>? ClipFinished;

    public void Add(SpriteClip clip) => _clips[clip.Name] = clip;
    public bool Has(string name) => _clips.ContainsKey(name);

    /// <summary>Starts a clip. Calling Play for the clip that is already playing does nothing unless <paramref name="restart"/>.</summary>
    public void Play(string name, bool restart = false)
    {
        if (!_clips.TryGetValue(name, out var clip)) throw new KeyNotFoundException($"No animation clip named '{name}'.");
        if (Current == clip && IsPlaying && !restart) return;
        Current = clip; _time = 0; FrameIndex = 0; IsPlaying = true;
        Apply();
    }

    public void Stop() => IsPlaying = false;

    void Apply()
    {
        _sr ??= Entity.GetComponent<SpriteRenderer>();
        if (_sr != null && Current != null) _sr.Sprite = Current.Frames[FrameIndex];
    }

    protected internal override void Update(float dt)
    {
        if (!IsPlaying || Current == null) return;
        _time += dt * Speed;
        int frame = (int)(_time * Current.Fps);
        if (frame >= Current.Frames.Count)
        {
            if (Current.Loop) { frame %= Current.Frames.Count; }
            else { frame = Current.Frames.Count - 1; IsPlaying = false; ClipFinished?.Invoke(Current.Name); }
        }
        if (frame != FrameIndex || _sr == null) { FrameIndex = frame; Apply(); }
    }
}
