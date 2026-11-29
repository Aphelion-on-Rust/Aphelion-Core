using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using Aphelion.Audio;
using Aphelion.Mathematics;
using Aphelion.Text;
using Aphelion.Window;

namespace Aphelion.Cli;

/// <summary>Game subclass that runs queued actions on the main thread each frame.</summary>
sealed class DevGame : Game
{
    public Action<float>? Tick;
    public DevGame(GameConfig c, GlWindowBackend b) : base(c, b) { }
    protected override void OnUpdate(float dt) => Tick?.Invoke(dt);
}

/// <summary>Collectible context: game code can be unloaded; Aphelion.* and Silk.* always come from the host.</summary>
sealed class GameLoadContext : AssemblyLoadContext
{
    readonly AssemblyDependencyResolver _resolver;
    public GameLoadContext(string dllPath) : base("AphelionGame", isCollectible: true) { _resolver = new AssemblyDependencyResolver(dllPath); }

    protected override Assembly? Load(AssemblyName name)
    {
        var n = name.Name ?? "";
        if (n.StartsWith("Aphelion.") || n.StartsWith("Silk.NET") || n.StartsWith("System.") || n == "System" || n == "netstandard" || n.StartsWith("Microsoft."))
            return null;
        var path = _resolver.ResolveAssemblyToPath(name);
        return path != null ? LoadFromAssemblyPath(path) : null;
    }
}

/// <summary>
/// "npm run dev" for Aphelion: opens the game window, watches the project, rebuilds on save and
/// swaps the new game code into the running window. Compile errors never close the window.
/// </summary>
sealed class DevRunner
{
    readonly string _csproj, _projectDir, _tmpRoot;
    readonly ConcurrentQueue<Action> _main = new();
    readonly object _gate = new();
    DevGame _game = null!;
    GlWindowBackend _backend = null!;
    GameLoadContext? _alc;
    IGameModule? _module;
    int _buildNumber, _reloadCount;
    volatile bool _dirty, _building, _stop;
    DateTime _lastChange;
    string _status = "starting";
    DateTime _lastRuntimeError = DateTime.MinValue;
    FileSystemWatcher? _watcher;
    readonly string _title;
    DateTime _toastUntil;

    public DevRunner(string csproj, string title)
    {
        _csproj = Path.GetFullPath(csproj);
        _projectDir = Path.GetDirectoryName(_csproj)!;
        _tmpRoot = Path.Combine(Path.GetTempPath(), "aphelion-dev", Path.GetFileNameWithoutExtension(_csproj) + "-" + Math.Abs(_csproj.GetHashCode()));
        _title = title;
    }

    public int Run()
    {
        Directory.CreateDirectory(_tmpRoot);
        Assets.Root = _projectDir;
        Sound.Backend = OpenAlAudioBackend.TryCreate(out var audio) ? audio! : new NullAudioBackend();
        Banner();

        var config = new GameConfig { Title = _title, Width = 1280, Height = 720 };
        _backend = new GlWindowBackend();
        _game = new DevGame(config, _backend);
        _game.ExceptionHandler = OnRuntimeError;
        _game.Tick = dt =>
        {
            while (_main.TryDequeue(out var a)) a();
            if (_toastUntil != default && DateTime.UtcNow > _toastUntil) { DebugOverlay.Clear("dev.toast"); _toastUntil = default; }
            if (Input.WasKeyPressed(Key.F5)) { _dirty = true; _lastChange = DateTime.UtcNow.AddSeconds(-1); Console.WriteLine(" ○ F5 pressed, rebuilding..."); }
        };

        StartWatcher();
        Task.Run(WatchLoop);
        _dirty = true; _lastChange = DateTime.UtcNow.AddSeconds(-1); // initial build
        SetStatus("compiling");

        _game.Run();
        _stop = true;
        _watcher?.Dispose();
        _module?.Unload();
        return 0;
    }

    void Banner()
    {
        Console.WriteLine();
        Console.WriteLine($"  ▲ {AphelionVersion.Full}  (dev)");
        Console.WriteLine($"  - Project:   {_csproj}");
        Console.WriteLine("  - Watching:  **/*.cs  **/*.csproj   (save = hot reload, F5 = force rebuild)");
        Console.WriteLine();
    }

    void SetStatus(string s)
    {
        _status = s;
        _main.Enqueue(() => _backend.Title = $"{_title}  ·  {s}");
    }

    // ------------------------------------------------------------------ watching
    void StartWatcher()
    {
        _watcher = new FileSystemWatcher(_projectDir) { IncludeSubdirectories = true, EnableRaisingEvents = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime };
        void Changed(object? _, FileSystemEventArgs e)
        {
            var p = e.FullPath.Replace('\\', '/');
            if (p.Contains("/bin/") || p.Contains("/obj/") || p.Contains("/.git/") || p.Contains("/.vs/")) return;
            if (!(p.EndsWith(".cs") || p.EndsWith(".csproj") || p.EndsWith(".props") || IsAsset(p))) return;
            _lastChange = DateTime.UtcNow; _dirty = true;
        }
        _watcher.Changed += Changed; _watcher.Created += Changed; _watcher.Deleted += Changed;
        _watcher.Renamed += (s, e) => Changed(s, e);
    }

    static bool IsAsset(string p) =>
        p.EndsWith(".png") || p.EndsWith(".json") || p.EndsWith(".txt") || p.EndsWith(".glsl") || p.EndsWith(".tmj") || p.EndsWith(".csv");

    // ---- in-window feedback ----
    void ShowError(string headline, IEnumerable<string> lines)
    {
        var text = new System.Text.StringBuilder(headline.ToUpperInvariant());
        int n = 0;
        foreach (var l in lines) { if (n++ >= 9) break; text.Append('\n').Append(Shorten(l)); }
        _main.Enqueue(() => DebugOverlay.Set("dev.error", text.ToString(), 12, 12, 2f, new Color(1f, 0.45f, 0.4f)));
    }

    static string Shorten(string line)
    {
        var m = Regex.Match(line, @"([^/\\]+\.cs\(\d+,\d+\): error \w+: .*?)(\s\[.*)?$");
        var t = m.Success ? m.Groups[1].Value : line;
        return t.Length > 76 ? t.Substring(0, 75) + "~" : t;
    }

    void ClearError() => _main.Enqueue(() => DebugOverlay.Clear("dev.error"));

    void Toast(string text) => _main.Enqueue(() =>
    {
        DebugOverlay.Set("dev.toast", text, 12, 690, 2f, new Color(0.5f, 1f, 0.6f));
        _toastUntil = DateTime.UtcNow.AddSeconds(1.5);
    });

    async Task WatchLoop()
    {
        while (!_stop)
        {
            await Task.Delay(100);
            if (_dirty && !_building && (DateTime.UtcNow - _lastChange).TotalMilliseconds > 250)
            {
                _dirty = false; _building = true;
                try { await Task.Run(BuildAndSwap); }
                catch (Exception ex) { Console.WriteLine($" ✗ Dev host error: {ex.Message}"); SetStatus("dev host error"); }
                finally { _building = false; }
            }
        }
    }

    // ------------------------------------------------------------------ build + swap
    void BuildAndSwap()
    {
        int n = ++_buildNumber;
        string outDir = Path.Combine(_tmpRoot, "b" + n);
        Console.WriteLine(" ○ Compiling...");
        SetStatus("compiling…");
        var sw = Stopwatch.StartNew();

        var psi = new ProcessStartInfo("dotnet",
            $"build \"{_csproj}\" -c Debug -o \"{outDir}\" --nologo -v:q -clp:ErrorsOnly -p:UseAppHost=false -p:GenerateDocumentationFile=false")
        { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var proc = Process.Start(psi)!;
        string stdout = proc.StandardOutput.ReadToEnd(), stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();

        if (proc.ExitCode != 0)
        {
            Console.WriteLine($" ✗ Build failed ({sw.Elapsed.TotalSeconds:0.0}s) - the previous version keeps running:");
            var errs = (stdout + "\n" + stderr).Split('\n').Select(l => l.Trim()).Where(l => l.Contains("error")).Distinct().Take(12).ToList();
            foreach (var line in errs) Console.WriteLine("     " + line);
            ShowError("Build failed - previous version still running", errs);
            SetStatus("✗ build error - see terminal");
            return;
        }
        Console.WriteLine($" ✓ Compiled in {sw.Elapsed.TotalSeconds:0.0}s");
        ClearError();

        string stem = Path.GetFileNameWithoutExtension(_csproj);
        string dll = Path.Combine(outDir, stem + ".dll");
        if (!File.Exists(dll)) dll = Directory.GetFiles(outDir, "*.dll").FirstOrDefault(f => !Path.GetFileName(f).StartsWith("Aphelion.") && !Path.GetFileName(f).StartsWith("Silk.")) ?? "";
        if (dll == "") { Console.WriteLine(" ✗ Could not find the game assembly in the build output."); SetStatus("✗ no assembly"); return; }

        _main.Enqueue(() => Swap(dll, n));
        CleanOld(n);
    }

    void Swap(string dll, int buildNumber)
    {
        bool isReload = _module != null;
        GameLoadContext? alc = null;
        try
        {
            alc = new GameLoadContext(dll);
            Assembly asm;
            using (var ms = new MemoryStream(File.ReadAllBytes(dll)))
            {
                string pdb = Path.ChangeExtension(dll, ".pdb");
                if (File.Exists(pdb)) { using var ps = new MemoryStream(File.ReadAllBytes(pdb)); asm = alc.LoadFromStream(ms, ps); }
                else asm = alc.LoadFromStream(ms);
            }
            var type = asm.GetTypes().FirstOrDefault(t => typeof(IGameModule).IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null);
            if (type == null)
            {
                Console.WriteLine(" ✗ No class implementing IGameModule (with a public parameterless constructor) found.");
                SetStatus("✗ no IGameModule");
                alc.Unload(); return;
            }

            Assets.ClearCache();
            var module = (IGameModule)Activator.CreateInstance(type)!;
            var scene = Game.CreateDefaultScene("Main");
            var oldScenes = _game.Scenes.ToArray();
            var snapshot = isReload ? StateSnapshot.Capture(_game.Scene) : null;   // [Persist] members + PersistTransform entities
            module.Load(new GameContext(_game, scene, isReload));
            int restored = snapshot?.Restore(scene) ?? 0;

            var oldModule = _module; var oldAlc = _alc;
            _game.ReplaceScenes(oldScenes, scene);        // destroys the old scenes (old code's OnDestroy runs here); scenes the new Load() added stay
            if (!isReload && module is IConfiguresGame cg) { var c = cg.CreateConfig(); _backend.Resize(c.Width, c.Height); }
            try { oldModule?.Unload(); } catch (Exception ex) { Console.WriteLine($" ! Unload threw: {ex.Message}"); }
            _module = module; _alc = alc;
            oldAlc?.Unload();

            if (isReload) _reloadCount++;
            Console.WriteLine(isReload ? $" ✓ Hot reloaded ({type.Name}) #{_reloadCount}" + (restored > 0 ? $"  (state kept: {restored} values)" : "") : $" ✓ Loaded {type.Name}");
            SetStatus(isReload ? $"✓ reloaded #{_reloadCount}" : "✓ ready");
            if (isReload) Toast($"RELOADED #{_reloadCount}");
        }
        catch (Exception ex)
        {
            var inner = ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex;
            Console.WriteLine($" ✗ Game.Load threw {inner.GetType().Name}: {inner.Message}");
            Console.WriteLine("     " + (inner.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? ""));
            SetStatus("✗ Load() error - see terminal");
            ShowError("Load() threw " + inner.GetType().Name, new[] { inner.Message, inner.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "" });
            alc?.Unload();   // keep the previous version running
        }
    }

    void OnRuntimeError(Exception ex)
    {
        if ((DateTime.UtcNow - _lastRuntimeError).TotalSeconds < 1) return;
        _lastRuntimeError = DateTime.UtcNow;
        Console.WriteLine($" ✗ Runtime error: {ex.GetType().Name}: {ex.Message}");
        Console.WriteLine("     " + (ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? ""));
        _backend.Title = $"{_title}  ·  ✗ runtime error - fix and save";
        DebugOverlay.Set("dev.error", ("RUNTIME ERROR - FIX AND SAVE\n" + Shorten(ex.GetType().Name + ": " + ex.Message) + "\n" + Shorten(ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "")), 12, 12, 2f, new Color(1f, 0.45f, 0.4f));
    }

    void CleanOld(int current)
    {
        try
        {
            foreach (var d in Directory.GetDirectories(_tmpRoot, "b*"))
                if (int.TryParse(Path.GetFileName(d).AsSpan(1), out int i) && i < current - 2) Directory.Delete(d, true);
        }
        catch { /* files may still be mapped on Windows; ignore */ }
    }
}
