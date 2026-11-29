using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Audio;
using Silk.NET.OpenAL;

namespace Aphelion.Window;

/// <summary>OpenAL Soft audio output (3D positional, looping, pitch). Windows, Linux, macOS.</summary>
public sealed unsafe class OpenAlAudioBackend : IAudioBackend
{
    sealed class Voice { public uint Source; public bool Started; public VoicePlayState Last = VoicePlayState.Stopped; }

    ALContext _alc = null!;
    AL _al = null!;
    Device* _device;
    Context* _context;
    bool _ready;
    int _next = 1;
    readonly Dictionary<Guid, uint> _buffers = new();
    readonly Dictionary<int, Voice> _voices = new();
    readonly Dictionary<int, Guid> _voiceClip = new();

    public string Name => "OpenAL Soft";

    /// <summary>Returns false (and a silent fallback should be used) if no audio device is available.</summary>
    public static bool TryCreate(out OpenAlAudioBackend? backend)
    {
        backend = null;
        try { var b = new OpenAlAudioBackend(); b.Initialize(); backend = b; return true; }
        catch (Exception ex) { Log.Warn("Audio disabled: " + ex.Message); return false; }
    }

    public void Initialize()
    {
        if (_ready) return;
        _alc = ALContext.GetApi(true);
        _al = AL.GetApi(true);
        _device = _alc.OpenDevice("");
        if (_device == null) throw new InvalidOperationException("No audio output device.");
        _context = _alc.CreateContext(_device, null);
        _alc.MakeContextCurrent(_context);
        _ready = true;
    }

    uint GetBuffer(AudioClip clip)
    {
        if (_buffers.TryGetValue(clip.Id, out var b)) return b;
        b = _al.GenBuffer();
        var pcm = clip.ToPcm16();
        fixed (byte* p = pcm)
            _al.BufferData(b, clip.Channels == 1 ? BufferFormat.Mono16 : BufferFormat.Stereo16, p, pcm.Length, clip.SampleRate);
        _buffers[clip.Id] = b;
        return b;
    }

    public int CreateVoice(AudioClip clip)
    {
        if (!_ready) return -1;
        uint src = _al.GenSource();
        _al.SetSourceProperty(src, SourceInteger.Buffer, (int)GetBuffer(clip));
        int h = _next++;
        _voices[h] = new Voice { Source = src };
        _voiceClip[h] = clip.Id;
        return h;
    }

    public void UpdateVoice(int voice, in VoiceState s)
    {
        if (!_voices.TryGetValue(voice, out var v)) return;
        _al.SetSourceProperty(v.Source, SourceFloat.Gain, s.Gain);
        _al.SetSourceProperty(v.Source, SourceFloat.Pitch, Math.Max(0.01f, s.Pitch));
        _al.SetSourceProperty(v.Source, SourceBoolean.Looping, s.Loop);
        _al.SetSourceProperty(v.Source, SourceBoolean.SourceRelative, !s.Spatial);
        if (s.Spatial)
        {
            _al.SetSourceProperty(v.Source, SourceVector3.Position, s.Position.X, s.Position.Y, s.Position.Z);
            _al.SetSourceProperty(v.Source, SourceFloat.ReferenceDistance, s.MinDistance);
            _al.SetSourceProperty(v.Source, SourceFloat.MaxDistance, s.MaxDistance);
            _al.SetSourceProperty(v.Source, SourceFloat.RolloffFactor, 1f);
        }
        else _al.SetSourceProperty(v.Source, SourceVector3.Position, 0f, 0f, 0f);

        if (s.State != v.Last)
        {
            if (s.State == VoicePlayState.Playing) _al.SourcePlay(v.Source);
            else if (s.State == VoicePlayState.Paused) _al.SourcePause(v.Source);
            else _al.SourceStop(v.Source);
            v.Last = s.State; v.Started = true;
        }
    }

    public void DestroyVoice(int voice)
    {
        if (!_voices.Remove(voice, out var v)) return;
        _voiceClip.Remove(voice);
        _al.SourceStop(v.Source);
        _al.DeleteSource(v.Source);
    }

    public void SetListener(Vector3 position, Vector3 forward, Vector3 up)
    {
        if (!_ready) return;
        _al.SetListenerProperty(ListenerVector3.Position, position.X, position.Y, position.Z);
        float* ori = stackalloc float[6] { forward.X, forward.Y, forward.Z, up.X, up.Y, up.Z };
        _al.SetListenerProperty(ListenerFloatArray.Orientation, ori);
    }

    public void Dispose()
    {
        if (!_ready) return;
        foreach (var v in _voices.Values) { _al.SourceStop(v.Source); _al.DeleteSource(v.Source); }
        foreach (var b in _buffers.Values) _al.DeleteBuffer(b);
        _voices.Clear(); _buffers.Clear();
        _alc.MakeContextCurrent(null);
        _alc.DestroyContext(_context);
        _alc.CloseDevice(_device);
        _al.Dispose(); _alc.Dispose();
        _ready = false;
    }
}
