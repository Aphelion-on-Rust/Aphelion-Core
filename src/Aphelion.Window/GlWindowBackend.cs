using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using SilkWindow = Silk.NET.Windowing.Window;
using SilkKey = Silk.NET.Input.Key;

namespace Aphelion.Window;

/// <summary>Desktop window + OpenGL 3.3 core renderer (sprites, lit/unlit meshes). Windows, Linux, macOS.</summary>
public sealed unsafe class GlWindowBackend : IRenderBackend
{
    IWindow _window = null!;
    GL _gl = null!;
    IInputContext _input = null!;
    GlRenderer _renderer = null!;
    string _title = "Aphelion";
    Vector2 _lastMouse;
    bool _allowFullscreenToggle = true;

    public string Name => "OpenGL 3.3 (Silk.NET)";
    public bool IsRunning => _window != null && !_window.IsClosing;
    /// <summary>Window size in screen coordinates (matches mouse coordinates).</summary>
    public Vector2 WindowSize => _window == null ? Vector2.One : new Vector2(_window.Size.X, _window.Size.Y);
    public (int Width, int Height) ViewportSize => _window == null ? (1, 1) : (_window.Size.X, _window.Size.Y);
    public Vector2 FramebufferSize => _window == null ? Vector2.One : new Vector2(_window.FramebufferSize.X, _window.FramebufferSize.Y);

    /// <summary>Sets the window title (used by the dev host to show build status).</summary>
    public string Title { get => _title; set { _title = value; if (_window != null) _window.Title = value; } }

    public void Initialize(GameConfig config)
    {
        _title = config.Title;
        var options = WindowOptions.Default;
        options.Size = new Vector2D<int>(config.Width, config.Height);
        options.Title = config.Title;
        options.VSync = config.VSync;
        options.WindowState = config.Fullscreen ? WindowState.Fullscreen : WindowState.Normal;
        options.WindowBorder = config.Resizable ? WindowBorder.Resizable : WindowBorder.Fixed;
        _allowFullscreenToggle = config.AllowFullscreenToggle;
        options.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3));

        _window = SilkWindow.Create(options);
        _window.Initialize();
        _gl = GL.GetApi(_window);
        _renderer = new GlRenderer(_gl);
        _window.FramebufferResize += s => _gl.Viewport(0, 0, (uint)s.X, (uint)s.Y);

        _input = _window.CreateInput();
        foreach (var kb in _input.Keyboards)
        {
            kb.KeyDown += (_, key, _) => SetKey(key, true);
            kb.KeyUp += (_, key, _) => SetKey(key, false);
            kb.KeyChar += (_, c) => Input.State.AddChar(c);
        }
        foreach (var mouse in _input.Mice)
        {
            mouse.MouseDown += (_, b) => Input.State.SetMouse((int)b, true);
            mouse.MouseUp += (_, b) => Input.State.SetMouse((int)b, false);
            mouse.MouseMove += (_, p) => { Input.State.MousePosition = p; };
            mouse.Scroll += (_, w) => Input.State.Scroll += w.Y;
        }
    }

    static void SetKey(SilkKey key, bool down)
    {
        if (Enum.TryParse<Aphelion.Key>(key.ToString(), out var k)) Input.State.SetKey(k, down);
    }

    public void PumpEvents()
    {
        Input.State.BeginFrame();
        _window.DoEvents();
        PollGamepad();
        if (_allowFullscreenToggle && Input.State.WasPressed(Aphelion.Key.F11)) Fullscreen = !Fullscreen;
    }

    public bool Fullscreen
    {
        get => _window != null && _window.WindowState == WindowState.Fullscreen;
        set { if (_window != null) _window.WindowState = value ? WindowState.Fullscreen : WindowState.Normal; }
    }

    void PollGamepad()
    {
        var st = Input.State;
        IGamepad? pad = null;
        foreach (var g in _input.Gamepads) if (g.IsConnected) { pad = g; break; }
        st.GamepadConnected = pad != null;
        if (pad == null) return;

        foreach (var b in pad.Buttons)
            if (Enum.TryParse<Aphelion.GamepadButton>(b.Name.ToString(), out var gb)) st.SetButton(gb, b.Pressed);

        float flip = st.GamepadInvertY ? -1f : 1f;
        var sticks = pad.Thumbsticks;
        if (sticks.Count > 0) { st.SetAxis(Aphelion.GamepadAxis.LeftX, sticks[0].X); st.SetAxis(Aphelion.GamepadAxis.LeftY, sticks[0].Y * flip); }
        if (sticks.Count > 1) { st.SetAxis(Aphelion.GamepadAxis.RightX, sticks[1].X); st.SetAxis(Aphelion.GamepadAxis.RightY, sticks[1].Y * flip); }
        var trig = pad.Triggers;
        if (trig.Count > 0) st.SetAxis(Aphelion.GamepadAxis.LeftTrigger, trig[0].Position);
        if (trig.Count > 1) st.SetAxis(Aphelion.GamepadAxis.RightTrigger, trig[1].Position);
    }

    public void Render(RenderFrame frame)
    {
        _window.MakeCurrent();
        var fb = _window.FramebufferSize;
        _renderer.Render(frame, fb.X, fb.Y, _window.Size.X, _window.Size.Y);
    }

    public void Present()
    {
        _window.MakeCurrent();
        _window.SwapBuffers();
    }

    /// <summary>Resize the window (used by games that request a specific resolution).</summary>
    public void Resize(int width, int height) { if (_window != null) _window.Size = new Vector2D<int>(width, height); }

    public void Shutdown()
    {
        _renderer?.Dispose();
        _input?.Dispose();
        _window?.Dispose();
    }

    public void Close() => _window?.Close();
}

/// <summary>Immediate-mode OpenGL renderer for a <see cref="RenderFrame"/>.</summary>
internal sealed unsafe class GlRenderer : IDisposable
{
    sealed class GpuMesh { public uint Vao, Vbo, Ebo; public int IndexCount; public int Revision; }
    sealed class GpuTexture { public uint Id; public int Revision; }

    readonly GL _gl;
    readonly Dictionary<Guid, uint> _programs = new();
    readonly Dictionary<Guid, GpuMesh> _meshes = new();
    readonly Dictionary<Guid, GpuTexture> _textures = new();
    readonly List<float> _spriteVerts = new(4096);
    uint _spriteVao, _spriteVbo;
    GpuTexture _white = null!;

    public GlRenderer(GL gl)
    {
        _gl = gl;
        _spriteVao = _gl.GenVertexArray();
        _spriteVbo = _gl.GenBuffer();
        _gl.BindVertexArray(_spriteVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _spriteVbo);
        const uint stride = 9 * sizeof(float);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0);
        _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float)));
        _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(3, 4, VertexAttribPointerType.Float, false, stride, (void*)(5 * sizeof(float)));
        _gl.EnableVertexAttribArray(3);
        _white = Upload(Texture2D.FromColor(Color.White, 2), null);
    }

    public void Render(RenderFrame f, int width, int height, int logicalW, int logicalH)
    {
        width = Math.Max(1, width); height = Math.Max(1, height);
        bool post = f.Camera != null && f.PostEffects.Count > 0;
        if (post) { EnsureTargets(width, height); _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _rtA.Fbo); }
        else _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);

        var vr = f.ViewportRect;
        bool partial = vr.X > 0.0001f || vr.Y > 0.0001f || vr.Z < 0.9999f || vr.W < 0.9999f;
        int vx = (int)(vr.X * width), vy = (int)(vr.Y * height), vw = Math.Max(1, (int)(vr.Z * width)), vh = Math.Max(1, (int)(vr.W * height));
        if (partial && !post)
        {
            _gl.Enable(EnableCap.ScissorTest);
            _gl.Scissor(vx, vy, (uint)vw, (uint)vh);
            _gl.Viewport(vx, vy, (uint)vw, (uint)vh);
        }
        else _gl.Viewport(0, 0, (uint)width, (uint)height);
        _gl.ClearColor(f.ClearColor.R, f.ClearColor.G, f.ClearColor.B, 1f);
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthMask(true);
        _gl.Clear(f.ClearColorEnabled ? ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit : ClearBufferMask.DepthBufferBit);

        if (f.Camera != null)
        {
            foreach (var m in f.Meshes) DrawMesh(f, m);
            DrawSprites(f.Sprites, f.ViewProjection);
        }
        if (post) RunPostChain(f, width, height);

        _gl.Disable(EnableCap.ScissorTest);
        // GUI / debug overlay is never post-processed
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        _gl.Viewport(0, 0, (uint)width, (uint)height);
        if (f.Overlay.Count > 0)
            DrawSprites(f.Overlay, Matrix4x4.CreateOrthographicOffCenter(0, Math.Max(1, logicalW), -Math.Max(1, logicalH), 0, -1f, 1f));
    }

    // ------------------------------------------------------------------ render targets + post processing
    sealed class RenderTarget { public uint Fbo, Tex, Depth; public int W, H; }
    RenderTarget _rtA = new(), _rtB = new();
    uint _fsVao;

    void EnsureTargets(int w, int h)
    {
        foreach (var rt in new[] { _rtA, _rtB })
        {
            if (rt.Fbo != 0 && rt.W == w && rt.H == h) continue;
            if (rt.Fbo != 0) { _gl.DeleteFramebuffer(rt.Fbo); _gl.DeleteTexture(rt.Tex); _gl.DeleteRenderbuffer(rt.Depth); }
            rt.W = w; rt.H = h;
            rt.Tex = _gl.GenTexture();
            _gl.BindTexture(TextureTarget.Texture2D, rt.Tex);
            _gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, (uint)w, (uint)h, 0, PixelFormat.Rgba, PixelType.UnsignedByte, (void*)0);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
            _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
            rt.Depth = _gl.GenRenderbuffer();
            _gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, rt.Depth);
            _gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)w, (uint)h);
            rt.Fbo = _gl.GenFramebuffer();
            _gl.BindFramebuffer(FramebufferTarget.Framebuffer, rt.Fbo);
            _gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, rt.Tex, 0);
            _gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, rt.Depth);
        }
        if (_fsVao == 0) _fsVao = _gl.GenVertexArray();
    }

    void RunPostChain(RenderFrame f, int w, int h)
    {
        _gl.Disable(EnableCap.DepthTest);
        _gl.Disable(EnableCap.Blend);
        _gl.Disable(EnableCap.CullFace);
        _gl.BindVertexArray(_fsVao);

        var src = _rtA; var dst = _rtB;
        for (int i = 0; i < f.PostEffects.Count; i++)
        {
            var mat = f.PostEffects[i];
            bool last = i == f.PostEffects.Count - 1;
            _gl.BindFramebuffer(FramebufferTarget.Framebuffer, last ? 0 : dst.Fbo);
            _gl.Viewport(0, 0, (uint)w, (uint)h);

            uint prog = GetProgram(mat.Shader);
            if (prog == 0) continue;
            _gl.UseProgram(prog);
            _gl.ActiveTexture(TextureUnit.Texture0);
            _gl.BindTexture(TextureTarget.Texture2D, src.Tex);
            _gl.Uniform1(Loc(prog, "uMainTex"), 0);
            _gl.Uniform2(Loc(prog, "uResolution"), (float)w, (float)h);
            _gl.Uniform1(Loc(prog, "uTime"), (float)Environment.TickCount64 / 1000f);
            BindProperties(prog, mat, firstUnit: 1, bindDefaultMain: false);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
            if (!last) (src, dst) = (dst, src);
        }
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    // ------------------------------------------------------------------ meshes
    void DrawMesh(RenderFrame f, in MeshDrawItem item)
    {
        var mat = item.Material;
        uint prog = GetProgram(mat.Shader);
        if (prog == 0) return;
        _gl.UseProgram(prog);
        ApplyState(mat);

        SetMat(prog, "uModel", item.World);
        SetMat(prog, "uViewProj", f.ViewProjection);
        U3(prog, "uCameraPos", f.CameraPosition);
        _gl.Uniform1(Loc(prog, "uTime"), (float)Environment.TickCount64 / 1000f);

        if (mat.Shader.UsesLighting)
        {
            int n = Math.Min(f.Lights.Count, BuiltinShaders.MaxLights);
            _gl.Uniform1(Loc(prog, "uLightCount"), n);
            for (int i = 0; i < n; i++)
            {
                var l = f.Lights[i];
                float type = l.Type == LightType.Directional ? 0f : (l.Type == LightType.Spot ? 2f : 1f);
                var posOrDir = l.Type == LightType.Directional ? -l.Direction : l.Position;
                _gl.Uniform4(Loc(prog, $"uLightPosType[{i}]"), posOrDir.X, posOrDir.Y, posOrDir.Z, type);
                _gl.Uniform4(Loc(prog, $"uLightColorRange[{i}]"), l.Radiance.X, l.Radiance.Y, l.Radiance.Z, l.Range);
                _gl.Uniform4(Loc(prog, $"uLightDirSpot[{i}]"), l.Direction.X, l.Direction.Y, l.Direction.Z, l.SpotOuterCos);
                _gl.Uniform4(Loc(prog, $"uLightExtra[{i}]"), l.SpotInnerCos, 0, 0, 0);
            }
            for (int i = 0; i < 9; i++)
            {
                var c = item.Ambient[i];
                _gl.Uniform3(Loc(prog, $"uAmbientSH[{i}]"), c.X, c.Y, c.Z);
            }
        }
        BindProperties(prog, mat);

        var gm = GetMesh(item.Mesh);
        _gl.BindVertexArray(gm.Vao);
        _gl.DrawElements(PrimitiveType.Triangles, (uint)gm.IndexCount, DrawElementsType.UnsignedInt, (void*)0);
    }

    GpuMesh GetMesh(Mesh m)
    {
        if (_meshes.TryGetValue(m.Id, out var g) && g.Revision == m.Revision) return g;
        g ??= new GpuMesh { Vao = _gl.GenVertexArray(), Vbo = _gl.GenBuffer(), Ebo = _gl.GenBuffer() };

        int vc = m.Vertices.Length;
        var data = new float[vc * 12];
        for (int i = 0; i < vc; i++)
        {
            var v = m.Vertices[i]; var n = i < m.Normals.Length ? m.Normals[i] : Vector3.UnitY;
            var uv = i < m.UVs.Length ? m.UVs[i] : Vector2.Zero;
            var c = m.Colors != null && i < m.Colors.Length ? m.Colors[i] : Color.White;
            int o = i * 12;
            data[o] = v.X; data[o + 1] = v.Y; data[o + 2] = v.Z;
            data[o + 3] = n.X; data[o + 4] = n.Y; data[o + 5] = n.Z;
            data[o + 6] = uv.X; data[o + 7] = uv.Y;
            data[o + 8] = c.R; data[o + 9] = c.G; data[o + 10] = c.B; data[o + 11] = c.A;
        }
        _gl.BindVertexArray(g.Vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, g.Vbo);
        fixed (float* p = data) _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, g.Ebo);
        fixed (int* p = m.Indices) _gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(m.Indices.Length * sizeof(int)), p, BufferUsageARB.StaticDraw);
        const uint stride = 12 * sizeof(float);
        _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0); _gl.EnableVertexAttribArray(0);
        _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float))); _gl.EnableVertexAttribArray(1);
        _gl.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, stride, (void*)(6 * sizeof(float))); _gl.EnableVertexAttribArray(2);
        _gl.VertexAttribPointer(3, 4, VertexAttribPointerType.Float, false, stride, (void*)(8 * sizeof(float))); _gl.EnableVertexAttribArray(3);
        g.IndexCount = m.Indices.Length; g.Revision = m.Revision;
        _meshes[m.Id] = g;
        return g;
    }

    // ------------------------------------------------------------------ sprites
    void DrawSprites(List<SpriteDrawItem> items, Matrix4x4 viewProj)
    {
        if (items.Count == 0) return;
        var shader = BuiltinShaders.Sprite;
        uint prog = GetProgram(shader);
        _gl.UseProgram(prog);
        _gl.Disable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(EnableCap.CullFace);
        SetMat(prog, "uViewProj", viewProj);
        _gl.Uniform1(Loc(prog, "uMainTex"), 0);
        _gl.ActiveTexture(TextureUnit.Texture0);

        Texture2D? current = null;
        _spriteVerts.Clear();
        foreach (var s in items)
        {
            if (!ReferenceEquals(current, s.Sprite.Texture))
            {
                FlushSprites();
                current = s.Sprite.Texture;
                _gl.BindTexture(TextureTarget.Texture2D, GetTexture(current).Id);
            }
            AppendQuad(s);
        }
        FlushSprites();
        _gl.Disable(EnableCap.Blend);
        _gl.Enable(EnableCap.DepthTest);
    }

    void AppendQuad(in SpriteDrawItem s)
    {
        var sp = s.Sprite;
        var pv = s.PivotOverride ?? sp.Pivot;
        float x0 = -pv.X * s.Size.X, x1 = (1f - pv.X) * s.Size.X;
        float y0 = -pv.Y * s.Size.Y, y1 = (1f - pv.Y) * s.Size.Y;
        float u0 = sp.UvRect.X, v0 = sp.UvRect.Y, u1 = sp.UvRect.X + sp.UvRect.Z, v1 = sp.UvRect.Y + sp.UvRect.W;
        if (s.FlipX) (u0, u1) = (u1, u0);
        if (s.FlipY) (v0, v1) = (v1, v0);
        var bl = Vector3.Transform(new Vector3(x0, y0, 0), s.World);
        var br = Vector3.Transform(new Vector3(x1, y0, 0), s.World);
        var tr = Vector3.Transform(new Vector3(x1, y1, 0), s.World);
        var tl = Vector3.Transform(new Vector3(x0, y1, 0), s.World);
        var c = s.Tint;
        void V(Vector3 p, float u, float v) { _spriteVerts.Add(p.X); _spriteVerts.Add(p.Y); _spriteVerts.Add(p.Z); _spriteVerts.Add(u); _spriteVerts.Add(v); _spriteVerts.Add(c.R); _spriteVerts.Add(c.G); _spriteVerts.Add(c.B); _spriteVerts.Add(c.A); }
        // v grows downward in texture space; the sprite's top edge samples v0.
        V(bl, u0, v1); V(br, u1, v1); V(tr, u1, v0);
        V(bl, u0, v1); V(tr, u1, v0); V(tl, u0, v0);
    }

    void FlushSprites()
    {
        if (_spriteVerts.Count == 0) return;
        var arr = _spriteVerts.ToArray();
        _gl.BindVertexArray(_spriteVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _spriteVbo);
        fixed (float* p = arr) _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(arr.Length * sizeof(float)), p, BufferUsageARB.StreamDraw);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)(arr.Length / 9));
        _spriteVerts.Clear();
    }

    // ------------------------------------------------------------------ textures / shaders / state
    GpuTexture GetTexture(Texture2D t)
    {
        if (_textures.TryGetValue(t.Id, out var g) && g.Revision == t.Revision) return g;
        return Upload(t, g);
    }

    GpuTexture Upload(Texture2D t, GpuTexture? existing)
    {
        var g = existing ?? new GpuTexture { Id = _gl.GenTexture() };
        _gl.BindTexture(TextureTarget.Texture2D, g.Id);
        fixed (byte* p = t.Pixels)
            _gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, (uint)t.Width, (uint)t.Height, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        int filter = t.Filter == FilterMode.Point ? (int)GLEnum.Nearest : (int)GLEnum.Linear;
        int wrap = t.Wrap == WrapMode.Repeat ? (int)GLEnum.Repeat : (t.Wrap == WrapMode.Mirror ? (int)GLEnum.MirroredRepeat : (int)GLEnum.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, filter);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, filter);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, wrap);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, wrap);
        g.Revision = t.Revision;
        _textures[t.Id] = g;
        return g;
    }

    uint GetProgram(ShaderProgram s)
    {
        if (_programs.TryGetValue(s.Id, out var p)) return p;
        uint vs = Compile(ShaderType.VertexShader, s.VertexSource, s.Name);
        uint fs = Compile(ShaderType.FragmentShader, s.FragmentSource, s.Name);
        if (vs == 0 || fs == 0) { _programs[s.Id] = 0; return 0; }
        p = _gl.CreateProgram();
        _gl.AttachShader(p, vs); _gl.AttachShader(p, fs); _gl.LinkProgram(p);
        _gl.GetProgram(p, ProgramPropertyARB.LinkStatus, out int ok);
        if (ok == 0) { Log.Error($"Shader link failed ({s.Name}): {_gl.GetProgramInfoLog(p)}"); _gl.DeleteProgram(p); p = 0; }
        _gl.DeleteShader(vs); _gl.DeleteShader(fs);
        _programs[s.Id] = p;
        return p;
    }

    uint Compile(ShaderType type, string src, string name)
    {
        uint sh = _gl.CreateShader(type);
        _gl.ShaderSource(sh, src); _gl.CompileShader(sh);
        _gl.GetShader(sh, ShaderParameterName.CompileStatus, out int ok);
        if (ok == 0) { Log.Error($"Shader compile failed ({name}, {type}): {_gl.GetShaderInfoLog(sh)}"); _gl.DeleteShader(sh); return 0; }
        return sh;
    }

    void ApplyState(Material m)
    {
        if (m.ZTest) _gl.Enable(EnableCap.DepthTest); else _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(m.ZWrite);
        if (m.Cull == CullMode.None) _gl.Disable(EnableCap.CullFace);
        else { _gl.Enable(EnableCap.CullFace); _gl.CullFace(m.Cull == CullMode.Back ? TriangleFace.Back : TriangleFace.Front); }
        switch (m.Blend)
        {
            case BlendMode.Opaque: _gl.Disable(EnableCap.Blend); break;
            case BlendMode.AlphaBlend: _gl.Enable(EnableCap.Blend); _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha); break;
            case BlendMode.Additive: _gl.Enable(EnableCap.Blend); _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One); break;
            case BlendMode.Multiply: _gl.Enable(EnableCap.Blend); _gl.BlendFunc(BlendingFactor.DstColor, BlendingFactor.Zero); break;
        }
    }

    void BindProperties(uint prog, Material mat, int firstUnit = 0, bool bindDefaultMain = true)
    {
        int unit = firstUnit; bool boundMain = !bindDefaultMain;
        foreach (var kv in mat.Properties)
        {
            int loc = Loc(prog, kv.Key);
            if (loc < 0) continue;
            switch (kv.Value)
            {
                case float f: _gl.Uniform1(loc, f); break;
                case int i: _gl.Uniform1(loc, i); break;
                case Vector2 v: _gl.Uniform2(loc, v.X, v.Y); break;
                case Vector3 v: _gl.Uniform3(loc, v.X, v.Y, v.Z); break;
                case Vector4 v: _gl.Uniform4(loc, v.X, v.Y, v.Z, v.W); break;
                case Color c: _gl.Uniform4(loc, c.R, c.G, c.B, c.A); break;
                case Texture2D t:
                    _gl.ActiveTexture(TextureUnit.Texture0 + unit);
                    _gl.BindTexture(TextureTarget.Texture2D, GetTexture(t).Id);
                    _gl.Uniform1(loc, unit);
                    if (kv.Key == "uMainTex") boundMain = true;
                    unit++; break;
            }
        }
        if (!boundMain)
        {
            int loc = Loc(prog, "uMainTex");
            if (loc >= 0)
            {
                _gl.ActiveTexture(TextureUnit.Texture0 + unit);
                _gl.BindTexture(TextureTarget.Texture2D, _white.Id);
                _gl.Uniform1(loc, unit);
            }
        }
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    int Loc(uint prog, string name) => _gl.GetUniformLocation(prog, name);
    void U3(uint prog, string name, Vector3 v) => _gl.Uniform3(Loc(prog, name), v.X, v.Y, v.Z);
    void SetMat(uint prog, string name, Matrix4x4 m)
    {
        int loc = Loc(prog, name);
        if (loc < 0) return;
        _gl.UniformMatrix4(loc, 1, false, (float*)&m); // System.Numerics memory order, used as M * v in GLSL
    }

    public void Dispose()
    {
        foreach (var p in _programs.Values) if (p != 0) _gl.DeleteProgram(p);
        foreach (var m in _meshes.Values) { _gl.DeleteVertexArray(m.Vao); _gl.DeleteBuffer(m.Vbo); _gl.DeleteBuffer(m.Ebo); }
        foreach (var t in _textures.Values) _gl.DeleteTexture(t.Id);
        _gl.DeleteVertexArray(_spriteVao); _gl.DeleteBuffer(_spriteVbo);
        foreach (var rt in new[] { _rtA, _rtB }) if (rt.Fbo != 0) { _gl.DeleteFramebuffer(rt.Fbo); _gl.DeleteTexture(rt.Tex); _gl.DeleteRenderbuffer(rt.Depth); }
        if (_fsVao != 0) _gl.DeleteVertexArray(_fsVao);
    }
}
