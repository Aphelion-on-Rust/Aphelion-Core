namespace Aphelion;

public sealed class GameConfig
{
    public string Title { get; set; } = "Aphelion Game";
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 720;
    public bool VSync { get; set; } = true;
    public bool Fullscreen { get; set; }
    public bool Resizable { get; set; } = true;
    /// <summary>F11 toggles fullscreen in the window backend.</summary>
    public bool AllowFullscreenToggle { get; set; } = true;
    /// <summary>Fixed simulation step in seconds (physics, FixedUpdate).</summary>
    public float FixedDelta { get; set; } = 1f / 60f;
    /// <summary>Upper bound for a single frame's delta, avoids the spiral of death.</summary>
    public float MaxFrameDelta { get; set; } = 0.25f;
    /// <summary>0 = run until quit. Useful for headless runs and tests.</summary>
    public int MaxFrames { get; set; }
    /// <summary>If &gt; 0, headless runs advance by exactly this delta each frame (deterministic).</summary>
    public float FixedFrameDeltaOverride { get; set; }
}

public sealed class GameTime
{
    /// <summary>Scaled by <see cref="Game.TimeScale"/>.</summary>
    public float DeltaTime { get; internal set; }
    public float UnscaledDeltaTime { get; internal set; }
    public double TotalTime { get; internal set; }
    public long FrameCount { get; internal set; }
    public float FixedDeltaTime { get; internal set; }
}
