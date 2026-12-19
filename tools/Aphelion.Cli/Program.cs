using System;
using System.IO;
using System.Linq;

namespace Aphelion.Cli;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h") return Help();
        switch (args[0])
        {
            case "version": case "--version": case "-v":
                Console.WriteLine(AphelionVersion.Full); return 0;
            case "dev":
                return Dev(args.Length > 1 ? args[1] : ".");
            case "publish":
                return Publish(args);
            case "new":
                if (args.Length < 2) { Console.WriteLine("Usage: aphelion new <name>"); return 1; }
                return Templates.Create(args[1]);
            default:
                Console.WriteLine($"Unknown command '{args[0]}'."); return Help();
        }
    }

    static int Help()
    {
        Console.WriteLine($"{AphelionVersion.Full}");
        Console.WriteLine();
        Console.WriteLine("  aphelion dev [path]              Open a window and hot reload on every save");
        Console.WriteLine("  aphelion new <name>              Scaffold a new game project");
        Console.WriteLine("  aphelion publish [path] [--rid <rid>] [--out <dir>] [--no-single-file]");
        Console.WriteLine("                                   Build a self-contained game folder to share (win-x64, linux-x64, osx-arm64, ...)");
        Console.WriteLine("  aphelion version");
        return 0;
    }

    static string? FindProject(string path)
    {
        if (File.Exists(path) && path.EndsWith(".csproj")) return path;
        if (Directory.Exists(path))
        {
            var found = Directory.GetFiles(path, "*.csproj");
            if (found.Length == 1) return found[0];
            if (found.Length > 1) Console.WriteLine("Multiple .csproj files found; pass the one to publish.");
        }
        return null;
    }

    static int Publish(string[] args)
    {
        string path = ".", rid = System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, outDir = "";
        bool single = true;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--rid": rid = args[++i]; break;
                case "--out": outDir = args[++i]; break;
                case "--no-single-file": single = false; break;
                default: path = args[i]; break;
            }
        }
        var csproj = FindProject(path);
        if (csproj == null) { Console.WriteLine($"No .csproj found at '{path}'."); return 1; }
        if (outDir.Length == 0) outDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(csproj))!, "publish", rid);

        Console.WriteLine($"Publishing {Path.GetFileNameWithoutExtension(csproj)} for {rid} → {outDir}");
        var psi = new System.Diagnostics.ProcessStartInfo("dotnet",
            $"publish \"{csproj}\" -c Release -r {rid} --self-contained true " +
            $"-p:PublishSingleFile={single.ToString().ToLowerInvariant()} -p:IncludeNativeLibrariesForSelfExtract=true " +
            $"-p:DebugType=none -p:GenerateDocumentationFile=false -o \"{outDir}\" --nologo -v q")
        { UseShellExecute = false };
        using var proc = System.Diagnostics.Process.Start(psi)!;
        proc.WaitForExit();
        if (proc.ExitCode != 0) { Console.WriteLine("Publish failed."); return proc.ExitCode; }

        // The native ray tracer is optional; ship it next to the game if it was built.
        var root = Templates.FindRoot();
        if (root != null)
        {
            var native = Path.Combine(root, "native", "aphelion_rt", "build");
            if (Directory.Exists(native))
                foreach (var f in Directory.GetFiles(native))
                    if (Path.GetFileName(f).Contains("aphelion_rt") && !f.EndsWith("_test") && !f.EndsWith("_test.exe"))
                        File.Copy(f, Path.Combine(outDir, Path.GetFileName(f)), true);
        }

        long bytes = 0;
        foreach (var f in Directory.GetFiles(outDir, "*", SearchOption.AllDirectories)) bytes += new FileInfo(f).Length;
        Console.WriteLine($"Done: {outDir}  ({bytes / 1024 / 1024.0:0.#} MB). Zip this folder to share your game.");
        return 0;
    }

    static int Dev(string path)
    {
        string? csproj = null;
        if (File.Exists(path) && path.EndsWith(".csproj")) csproj = path;
        else if (Directory.Exists(path))
        {
            var found = Directory.GetFiles(path, "*.csproj");
            if (found.Length == 1) csproj = found[0];
            else if (found.Length > 1) { Console.WriteLine("Multiple .csproj files found; pass the one to run."); return 1; }
        }
        if (csproj == null) { Console.WriteLine($"No .csproj found at '{path}'."); return 1; }
        return new DevRunner(csproj, Path.GetFileNameWithoutExtension(csproj)).Run();
    }
}
