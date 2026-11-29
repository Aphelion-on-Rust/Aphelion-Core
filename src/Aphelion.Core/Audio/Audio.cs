using System;
using System.Collections.Generic;
using System.Numerics;

namespace Aphelion.Audio;

public enum VoicePlayState { Playing, Paused, Stopped }

public struct VoiceState
{
    public Vector3 Position;
    public float Gain, Pitch, MinDistance, MaxDistance;
    public bool Loop, Spatial;
    public VoicePlayState State;
}

/// <summary>Output device abstraction. <see cref="NullAudioBackend"/> (silent) and the OpenAL backend in Aphelion.Window implement it.</summary>
public interface IAudioBackend : IDisposable
{
    string Name { get; }
    void Initialize();
    /// <summary>Creates a playable voice for the clip (buffers are cached per clip by the backend). Returns a handle.</summary>
    int CreateVoice(AudioClip clip);
    void UpdateVoice(int voice, in VoiceState state);
    void DestroyVoice(int voice);
    void SetListener(Vector3 position, Vector3 forward, Vector3 up);
}

public sealed class NullAudioBackend : IAudioBackend
{
    int _next = 1;
    readonly HashSet<int> _live = new();
    public string Name => "Null (silent)";
    public int VoicesCreated { get; private set; }
    public int ActiveVoices => _live.Count;
    public Vector3 ListenerPosition { get; private set; }
    public VoiceState LastState { get; private set; }

    public void Initialize() { }
    public int CreateVoice(AudioClip clip) { VoicesCreated++; int h = _next++; _live.Add(h); return h; }
    public void UpdateVoice(int voice, in VoiceState state) => LastState = state;
    public void DestroyVoice(int voice) => _live.Remove(voice);
    public void SetListener(Vector3 position, Vector3 forward, Vector3 up) => ListenerPosition = position;
    public void Dispose() { _live.Clear(); }
}

/// <summary>Global audio settings and one-shot helpers.</summary>
public static class Sound
{
    static readonly Dictionary<string, float> _groups = new() { ["Sfx"] = 1f, ["Music"] = 1f };

    public static IAudioBackend Backend { get; set; } = new NullAudioBackend();
    public static float MasterVolume { get; set; } = 1f;
    /// <summary>The audio system of the active scene (set automatically).</summary>
    public static AudioSystem? Current { get; internal set; }

    public static float GetGroupVolume(string group) => _groups.TryGetValue(group, out var v) ? v : 1f;
    public static void SetGroupVolume(string group, float volume) => _groups[group] = Math.Clamp(volume, 0f, 1f);

    /// <summary>Plays a clip once, fire-and-forget. Pass a position for 3D sound (clip should be mono).</summary>
    public static void PlayOneShot(AudioClip clip, float volume = 1f, float pitch = 1f, string group = "Sfx", Vector3? position = null) =>
        Current?.PlayOneShot(clip, volume, pitch, group, position);
}

public sealed class AudioListener : Component { }

/// <summary>Plays a clip. Attach <see cref="AudioListener"/> to the camera (or any entity) for positional audio.</summary>
public sealed class AudioSource : Component
{
    int _voice = -1;
    float _time;

    public AudioClip? Clip { get; set; }
    public float Volume { get; set; } = 1f;
    public float Pitch { get; set; } = 1f;
    public bool Loop { get; set; }
    public bool PlayOnStart { get; set; }
    /// <summary>True = 3D positional (mono clips); false = plain 2D.</summary>
    public bool Spatial { get; set; }
    public float MinDistance { get; set; } = 1f;
    public float MaxDistance { get; set; } = 50f;
    public string Group { get; set; } = "Sfx";
    public VoicePlayState State { get; private set; } = VoicePlayState.Stopped;
    public bool IsPlaying => State == VoicePlayState.Playing;

    public void Play()
    {
        if (Clip == null) return;
        ReleaseVoice();
        _voice = Sound.Backend.CreateVoice(Clip);
        _time = 0; State = VoicePlayState.Playing;
    }
    public void Pause() { if (State == VoicePlayState.Playing) State = VoicePlayState.Paused; }
    public void Resume() { if (State == VoicePlayState.Paused) State = VoicePlayState.Playing; }
    public void Stop() { State = VoicePlayState.Stopped; ReleaseVoice(); }

    void ReleaseVoice() { if (_voice >= 0) { Sound.Backend.DestroyVoice(_voice); _voice = -1; } }

    internal void Tick(float dt)
    {
        if (_voice < 0 || Clip == null) return;
        if (State == VoicePlayState.Playing)
        {
            _time += dt * Pitch;
            if (!Loop && _time >= Clip.Duration) { Stop(); return; }
        }
        Sound.Backend.UpdateVoice(_voice, new VoiceState
        {
            Position = Transform.WorldPosition, Gain = Volume * Sound.GetGroupVolume(Group) * Sound.MasterVolume,
            Pitch = Pitch, Loop = Loop, Spatial = Spatial && Clip.Channels == 1, MinDistance = MinDistance, MaxDistance = MaxDistance, State = State
        });
    }

    protected internal override void OnAttach() => Scene.GetSystem<AudioSystem>()?.Register(this);
    protected internal override void OnStart() { if (PlayOnStart) Play(); }
    protected internal override void OnDestroy() { Stop(); Scene.GetSystem<AudioSystem>()?.Unregister(this); }
}

public sealed class AudioSystem : ISceneSystem
{
    sealed class OneShot { public int Voice; public float Remaining; }

    readonly List<AudioSource> _sources = new();
    readonly List<OneShot> _oneShots = new();
    Scene _scene = null!;

    public int Order => 900;
    public void Initialize(Scene scene) { _scene = scene; Sound.Current = this; }
    public void FixedUpdate(float fixedDt) { }
    internal void Register(AudioSource s) { if (!_sources.Contains(s)) _sources.Add(s); }
    internal void Unregister(AudioSource s) => _sources.Remove(s);

    public void PlayOneShot(AudioClip clip, float volume, float pitch, string group, Vector3? position)
    {
        int v = Sound.Backend.CreateVoice(clip);
        Sound.Backend.UpdateVoice(v, new VoiceState
        {
            Position = position ?? Vector3.Zero, Gain = volume * Sound.GetGroupVolume(group) * Sound.MasterVolume, Pitch = pitch,
            Spatial = position.HasValue && clip.Channels == 1, MinDistance = 1f, MaxDistance = 50f, State = VoicePlayState.Playing
        });
        _oneShots.Add(new OneShot { Voice = v, Remaining = clip.Duration / MathF.Max(pitch, 0.01f) });
    }

    public void Update(float dt)
    {
        var listener = _scene.FindComponentsFirst<AudioListener>();
        var t = listener?.Transform ?? _scene.MainCamera?.Transform;
        if (t != null) Sound.Backend.SetListener(t.WorldPosition, t.Forward, t.Up);

        for (int i = _sources.Count - 1; i >= 0; i--) _sources[i].Tick(dt);
        for (int i = _oneShots.Count - 1; i >= 0; i--)
        {
            _oneShots[i].Remaining -= dt;
            if (_oneShots[i].Remaining <= 0f) { Sound.Backend.DestroyVoice(_oneShots[i].Voice); _oneShots.RemoveAt(i); }
        }
    }

    public void Shutdown()
    {
        foreach (var o in _oneShots) Sound.Backend.DestroyVoice(o.Voice);
        _oneShots.Clear(); _sources.Clear();
        if (Sound.Current == this) Sound.Current = null;
    }
}
