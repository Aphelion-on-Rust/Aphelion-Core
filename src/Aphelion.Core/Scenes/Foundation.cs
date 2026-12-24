using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using Aphelion.Audio;
using Aphelion.Mathematics;
using Aphelion.Rendering;
using Frame = Aphelion.Rendering.Sprite;

namespace Aphelion.Scenes;

/// <summary>Phaser-style event emitter: <c>events.On("name", args => ...)</c>, <c>Emit("name", a, b)</c>.</summary>
public sealed class EventEmitter
{
    readonly Dictionary<string, List<(Action<object?[]> cb, bool once)>> _handlers = new();

    public EventEmitter On(string name, Action<object?[]> callback) => Add(name, callback, false);
    public EventEmitter Once(string name, Action<object?[]> callback) => Add(name, callback, true);

    EventEmitter Add(string name, Action<object?[]> cb, bool once)
    {
        if (!_handlers.TryGetValue(name, out var list)) { list = new(); _handlers[name] = list; }
        list.Add((cb, once));
        return this;
    }

    public EventEmitter Off(string name, Action<object?[]>? callback = null)
    {
        if (!_handlers.TryGetValue(name, out var list)) return this;
        if (callback == null) list.Clear(); else list.RemoveAll(h => h.cb == callback);
        return this;
    }

    public bool Emit(string name, params object?[] args)
    {
        if (!_handlers.TryGetValue(name, out var list) || list.Count == 0) return false;
        foreach (var h in list.ToArray())
        {
            if (h.once) list.Remove(h);
            h.cb(args);
        }
        return true;
    }

    public void RemoveAllListeners() => _handlers.Clear();
}

/// <summary>Key/value store with change events. <c>Registry</c> is shared by all scenes; each scene also has its own <c>Data</c>.</summary>
public sealed class DataManager
{
    readonly Dictionary<string, object?> _values = new();
    public EventEmitter Events { get; } = new();

    public DataManager Set(string key, object? value)
    {
        _values[key] = value;
        Events.Emit("changedata", key, value);
        Events.Emit("changedata-" + key, value);
        return this;
    }

    public T Get<T>(string key, T fallback = default!) => _values.TryGetValue(key, out var v) && v is T t ? t : fallback;
    public object? Get(string key) => _values.TryGetValue(key, out var v) ? v : null;
    public bool Has(string key) => _values.ContainsKey(key);
    public void Remove(string key) => _values.Remove(key);
    public void Clear() => _values.Clear();
}

/// <summary>Parses Phaser-style colors: <c>"#rrggbb"</c>, <c>"#rgb"</c>, <c>0xRRGGBB</c>.</summary>
public static class Colors
{
    public static Color FromHex(uint rgb, float alpha = 1f) =>
        new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);

    public static Color Parse(string css, float alpha = 1f)
    {
        var s = css.Trim().TrimStart('#');
        if (s.Length == 3) s = $"{s[0]}{s[0]}{s[1]}{s[1]}{s[2]}{s[2]}";
        if (s.Length == 6 && uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return FromHex(v, alpha);
        return css.ToLowerInvariant() switch
        {
            "white" => Color.White, "black" => Color.Black, "red" => Color.Red, "green" => Color.Green,
            "blue" => Color.Blue, "yellow" => Color.Yellow, "gray" or "grey" => Color.Gray, _ => Color.White
        };
    }
}

/// <summary>Game-wide options (the equivalent of Phaser's config object).</summary>
public sealed class GameOptions
{
    public string Title { get; set; } = "Aphelion Game";
    /// <summary>Game resolution in pixels. The default camera shows exactly this area (wider windows reveal more on the sides).</summary>
    public int Width { get; set; } = 800;
    public int Height { get; set; } = 600;
    public string BackgroundColor { get; set; } = "#000000";
    /// <summary>Nearest-neighbour texture filtering for crisp pixel art (default false = smooth).</summary>
    public bool PixelArt { get; set; }
    public bool Fullscreen { get; set; }
    public bool Resizable { get; set; } = true;
    public ArcadeOptions Physics { get; set; } = new();
    /// <summary>Scenes in start order. The first one starts automatically; others start when a scene calls <c>Scene.Start/Launch</c> (or set <see cref="GameScene.AutoStart"/>).</summary>
    public List<GameScene> Scenes { get; } = new();
}

public sealed class ArcadeOptions
{
    /// <summary>World gravity in pixels/s². Phaser convention: +Y is DOWN.</summary>
    public Vector2 Gravity { get; set; } = Vector2.Zero;
    public bool Debug { get; set; }
}

/// <summary>A loaded texture: one image, or a sprite sheet cut into numbered frames.</summary>
public sealed class TextureEntry
{
    public string Key { get; }
    public Texture2D Texture { get; }
    public Frame[] Frames { get; }
    /// <summary>Frame names (texture atlases only) mapped to frame indices.</summary>
    public IReadOnlyDictionary<string, int> FrameNames { get; }
    public int FrameWidth => (int)Frames[0].PixelSize.X;
    public int FrameHeight => (int)Frames[0].PixelSize.Y;
    internal TextureEntry(string key, Texture2D tex, Frame[] frames, Dictionary<string, int>? names = null)
    { Key = key; Texture = tex; Frames = frames; FrameNames = names ?? new Dictionary<string, int>(); }

    /// <summary>Index of a named atlas frame (throws with a helpful message if it does not exist).</summary>
    public int IndexOf(string frameName) =>
        FrameNames.TryGetValue(frameName, out var i) ? i
        : throw new KeyNotFoundException($"Texture '{Key}' has no frame named '{frameName}'.");
}

public sealed class TextureManager
{
    readonly Dictionary<string, TextureEntry> _textures = new();
    TextureEntry? _missing;
    readonly HashSet<string> _warned = new();

    public FilterMode Filter { get; set; } = FilterMode.Bilinear;

    public bool Exists(string key) => _textures.ContainsKey(key);
    public void Remove(string key) => _textures.Remove(key);

    /// <summary>Register a single-frame texture (1 world unit = 1 pixel).</summary>
    public TextureEntry Add(string key, Texture2D texture)
    {
        texture.Filter = Filter;
        var frame = new Frame(texture, pivot: new Vector2(0.5f, 0.5f)) { PixelsPerUnit = 1f };
        var e = new TextureEntry(key, texture, new[] { frame });
        _textures[key] = e;
        return e;
    }

    public TextureEntry AddSpriteSheet(string key, Texture2D texture, int frameWidth, int frameHeight, int margin = 0, int spacing = 0)
    {
        texture.Filter = Filter;
        int cols = Math.Max(1, (texture.Width - margin * 2 + spacing) / (frameWidth + spacing));
        int rows = Math.Max(1, (texture.Height - margin * 2 + spacing) / (frameHeight + spacing));
        var frames = new List<Frame>();
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int x = margin + c * (frameWidth + spacing), y = margin + r * (frameHeight + spacing);
                var uv = new Vector4((float)x / texture.Width, (float)y / texture.Height, (float)frameWidth / texture.Width, (float)frameHeight / texture.Height);
                frames.Add(new Frame(texture, uv, new Vector2(frameWidth, frameHeight), new Vector2(0.5f, 0.5f)) { PixelsPerUnit = 1f });
            }
        var e = new TextureEntry(key, texture, frames.ToArray());
        _textures[key] = e;
        return e;
    }

    /// <summary>
    /// Register a texture atlas from TexturePacker-style JSON (both the "hash" and "array" layouts).
    /// Only the <c>frame</c> rectangle of each entry is used (trimming/rotation are ignored). Look frames up by name.
    /// </summary>
    public TextureEntry AddAtlas(string key, Texture2D texture, string json)
    {
        texture.Filter = Filter;
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var frames = new List<Frame>(); var names = new Dictionary<string, int>();
        void AddFrame(string name, System.Text.Json.JsonElement rect)
        {
            int x = rect.GetProperty("x").GetInt32(), y = rect.GetProperty("y").GetInt32();
            int w = rect.GetProperty("w").GetInt32(), h = rect.GetProperty("h").GetInt32();
            var uv = new Vector4((float)x / texture.Width, (float)y / texture.Height, (float)w / texture.Width, (float)h / texture.Height);
            names[name] = frames.Count;
            frames.Add(new Frame(texture, uv, new Vector2(w, h), new Vector2(0.5f, 0.5f)) { PixelsPerUnit = 1f });
        }
        var list = doc.RootElement.GetProperty("frames");
        if (list.ValueKind == System.Text.Json.JsonValueKind.Object)
            foreach (var prop in list.EnumerateObject()) AddFrame(prop.Name, prop.Value.GetProperty("frame"));
        else
            foreach (var el in list.EnumerateArray()) AddFrame(el.GetProperty("filename").GetString() ?? "", el.GetProperty("frame"));
        if (frames.Count == 0) throw new InvalidOperationException("Atlas JSON contains no frames.");
        var e = new TextureEntry(key, texture, frames.ToArray(), names);
        _textures[key] = e;
        return e;
    }

    /// <summary>Create a texture from code: <c>Generate("star", 24, 24, (x, y) =&gt; ...)</c> returns the pixel color (or transparent).</summary>
    public TextureEntry Generate(string key, int width, int height, Func<int, int, Color> pixel)
    {
        var t = new Texture2D(width, height) { Name = key };
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var c = pixel(x, y);
                if (c.A > 0f) t.SetPixel(x, y, c);
            }
        return Add(key, t);
    }

    public TextureEntry Get(string key)
    {
        if (_textures.TryGetValue(key, out var e)) return e;
        if (_warned.Add(key)) Log.Warn($"Texture '{key}' was not found (did you call Load.Image/SpriteSheet in Preload?). Showing a placeholder.");
        return _missing ??= MakeMissing();
    }

    TextureEntry MakeMissing()
    {
        var t = Texture2D.Checkerboard(32, 8, new Color(1f, 0f, 1f), Color.Black);
        t.Filter = FilterMode.Point;
        return new TextureEntry("__MISSING", t, new[] { new Frame(t, pivot: new Vector2(0.5f, 0.5f)) { PixelsPerUnit = 1f } });
    }

    public Frame GetFrame(string key, int frame = 0)
    {
        var e = Get(key);
        if (frame < 0 || frame >= e.Frames.Length)
        {
            Log.Warn($"Texture '{key}' has {e.Frames.Length} frame(s); frame {frame} is out of range.");
            frame = Math.Clamp(frame, 0, e.Frames.Length - 1);
        }
        return e.Frames[frame];
    }

    public Frame GetFrame(string key, string frameName) => Get(key).Frames[Get(key).IndexOf(frameName)];
    public int FrameCount(string key) => Get(key).Frames.Length;
}

/// <summary>Everything loaded for the game; shared by all scenes.</summary>
public sealed class GameCache
{
    public TextureManager Textures { get; } = new();
    public Dictionary<string, AudioClip> Audio { get; } = new();
    public Dictionary<string, string> Text { get; } = new();
    public Dictionary<string, string> Json { get; } = new();
    public Dictionary<string, Aphelion.Text.BitmapFont> Fonts { get; } = new();
}

/// <summary>
/// Phaser-style loader. Queue assets in <c>Preload()</c>; they are loaded before <c>Create()</c> runs.
/// Paths are relative to <see cref="Assets.Root"/> (your project folder under <c>aphelion dev</c>).
/// </summary>
public sealed class Loader
{
    readonly GameCache _cache;
    readonly List<(string what, Action run)> _queue = new();
    string _prefix = "";

    internal Loader(GameCache cache) { _cache = cache; }

    /// <summary>Prefix for every following path, e.g. <c>SetPath("assets")</c>.</summary>
    public Loader SetPath(string path) { _prefix = path.Length == 0 || path.EndsWith("/") ? path : path + "/"; return this; }
    string P(string path) => _prefix + path;

    public Loader Image(string key, string path)
    {
        _queue.Add(($"image '{key}'", () =>
        {
            if (_cache.Textures.Exists(key)) return;
            _cache.Textures.Add(key, Assets.Texture(P(path), _cache.Textures.Filter));
        }));
        return this;
    }

    public Loader SpriteSheet(string key, string path, int frameWidth, int frameHeight, int margin = 0, int spacing = 0)
    {
        _queue.Add(($"spritesheet '{key}'", () =>
        {
            if (_cache.Textures.Exists(key)) return;
            _cache.Textures.AddSpriteSheet(key, Assets.Texture(P(path), _cache.Textures.Filter), frameWidth, frameHeight, margin, spacing);
        }));
        return this;
    }

    /// <summary>Texture atlas: an image plus TexturePacker-style JSON describing named frames.</summary>
    public Loader Atlas(string key, string imagePath, string jsonPath)
    {
        _queue.Add(($"atlas '{key}'", () =>
        {
            if (_cache.Textures.Exists(key)) return;
            _cache.Textures.AddAtlas(key, Assets.Texture(P(imagePath), _cache.Textures.Filter), Assets.ReadText(P(jsonPath)));
        }));
        return this;
    }

    /// <summary>WAV audio.</summary>
    public Loader Audio(string key, string path)
    {
        _queue.Add(($"audio '{key}'", () => { if (!_cache.Audio.ContainsKey(key)) _cache.Audio[key] = AudioClip.Load(P(path)); }));
        return this;
    }

    /// <summary>Proportional bitmap font in BMFont text format: a page image plus its <c>.fnt</c> file. Use via <c>new TextStyle { Font = Cache.Fonts["key"] }</c>.</summary>
    public Loader BitmapFont(string key, string imagePath, string fntPath)
    {
        _queue.Add(($"bitmap font '{key}'", () =>
        {
            if (_cache.Fonts.ContainsKey(key)) return;
            _cache.Fonts[key] = Aphelion.Text.BitmapFont.FromBmFont(Assets.Texture(P(imagePath), _cache.Textures.Filter), Assets.ReadText(P(fntPath)));
        }));
        return this;
    }

    public Loader Text(string key, string path)
    {
        _queue.Add(($"text '{key}'", () => _cache.Text[key] = Assets.ReadText(P(path))));
        return this;
    }

    public Loader Json(string key, string path)
    {
        _queue.Add(($"json '{key}'", () => _cache.Json[key] = Assets.ReadText(P(path))));
        return this;
    }

    internal int Pending => _queue.Count;

    /// <summary>Runs the queue (called by the scene between Preload and Create). Failures are logged, not thrown, so one bad path does not stop the game.</summary>
    internal void Run()
    {
        foreach (var (what, run) in _queue)
        {
            try { run(); }
            catch (Exception ex) { Log.Error($"Loader: could not load {what}: {ex.Message}"); }
        }
        _queue.Clear();
    }
}
