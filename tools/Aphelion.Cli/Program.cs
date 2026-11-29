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
        Console.WriteLine("  aphelion version");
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
