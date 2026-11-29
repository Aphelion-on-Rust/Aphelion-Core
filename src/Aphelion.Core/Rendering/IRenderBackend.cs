namespace Aphelion.Rendering;

/// <summary>
/// Platform + GPU abstraction. v0.0.1 ships only <see cref="NullRenderBackend"/>;
/// the first real backend (Silk.NET OpenGL 3.3) is the v0.0.2 milestone.
/// </summary>
public interface IRenderBackend
{
    string Name { get; }
    /// <summary>False once the window has been closed.</summary>
    bool IsRunning { get; }
    /// <summary>Window size in logical (mouse) coordinates; used for camera aspect, UI layout and picking.</summary>
    (int Width, int Height) ViewportSize { get; }
    void Initialize(GameConfig config);
    void PumpEvents();
    /// <summary>Draw one scene's frame (may be called several times per frame for stacked scenes).</summary>
    void Render(RenderFrame frame);
    /// <summary>Show everything drawn this frame (swap buffers). Called once per frame after all <see cref="Render"/> calls.</summary>
    void Present();
    void Shutdown();
}

/// <summary>Headless backend: draws nothing, records statistics. Useful for servers, tests and tools.</summary>
public sealed class NullRenderBackend : IRenderBackend
{
    public string Name => "Null (headless)";
    public bool IsRunning => true;
    (int, int) _size = (1280, 720);
    public (int Width, int Height) ViewportSize => _size;
    public int FramesRendered { get; private set; }
    public int LastMeshCount { get; private set; }
    public int LastSpriteCount { get; private set; }
    public int LastLightCount { get; private set; }

    public void Initialize(GameConfig config) { _size = (config.Width, config.Height); }
    public void PumpEvents() { }
    public void Present() { FramesRendered++; }
    public void Render(RenderFrame frame)
    {
        LastMeshCount = frame.Meshes.Count;
        LastSpriteCount = frame.Sprites.Count;
        LastLightCount = frame.Lights.Count;
    }
    public void Shutdown() { }
}
