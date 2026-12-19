using System;
using System.IO;

namespace Aphelion.Cli;

static class Templates
{
    internal static string? FindRoot() => FindRepoRoot();

    static string? FindRepoRoot()
    {
        var env = Environment.GetEnvironmentVariable("APHELION_ROOT");
        if (!string.IsNullOrEmpty(env)) return env;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "src", "Aphelion.Core", "Aphelion.Core.csproj"))) return d.FullName;
        return null;
    }

    public static int Create(string name)
    {
        var root = FindRepoRoot();
        if (root == null)
        {
            Console.WriteLine("Could not locate the Aphelion Core source tree. Set APHELION_ROOT to the repository folder.");
            return 1;
        }
        var dir = Path.GetFullPath(name);
        if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0) { Console.WriteLine($"'{dir}' is not empty."); return 1; }
        Directory.CreateDirectory(dir);

        string core = Path.GetRelativePath(dir, Path.Combine(root, "src", "Aphelion.Core", "Aphelion.Core.csproj"));
        string win = Path.GetRelativePath(dir, Path.Combine(root, "src", "Aphelion.Window", "Aphelion.Window.csproj"));
        string ns = new string(name.Replace('-', '_').Replace(' ', '_').ToCharArray());

        File.WriteAllText(Path.Combine(dir, name + ".csproj"), $"""
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <LangVersion>latest</LangVersion>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <RootNamespace>{ns}</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="{core}" />
    <ProjectReference Include="{win}" />
  </ItemGroup>
  <ItemGroup>
    <!-- everything in assets/ is copied next to the game (and into `aphelion publish` output) -->
    <None Include="assets\**" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
""");
        File.WriteAllText(Path.Combine(dir, "Program.cs"), $$"""
using Aphelion.Window;

namespace {{ns}};

public static class Program
{
    public static void Main() => AphelionApp.Run(new {{ns}}Game());
}
""");
        File.WriteAllText(Path.Combine(dir, ns + "Game.cs"), $$"""
using System;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Scenes;
using Aphelion.Tweening;

namespace {{ns}};

/// <summary>Phaser-style game: edit this file and save while `aphelion dev` is running; the window updates.</summary>
public sealed class {{ns}}Game : PhaserGame
{
    public {{ns}}Game() : base(new GameOptions
    {
        Title = "{{name}}",
        Width = 800, Height = 600,
        BackgroundColor = "#1d2330",
        Physics = new ArcadeOptions { Gravity = new Vector2(0, 300) },
        Scenes = { new MainScene() }
    }) { }
}

public sealed class MainScene : GameScene
{
    Sprite badge = null!;

    public MainScene() : base("Main") { }

    public override void Preload()
    {
        // Load.Image("hero", "assets/hero.png");   // real files live next to your .csproj
        Textures.Generate("badge", 96, 96, (x, y) =>
        {
            float dx = x - 47.5f, dy = y - 47.5f, d = MathF.Sqrt(dx * dx + dy * dy);
            return d < 46 ? new Color(0.35f + d / 150f, 0.6f, 0.95f - d / 150f) : Color.Transparent;
        });
    }

    public override void Create()
    {
        badge = Add.Image(400, 300, "badge");
        Add.Text(400, 90, "HELLO APHELION", new TextStyle { FontSize = 32 }).SetOrigin(0.5f);
        Add.Text(400, 520, "CLICK THE BADGE", new TextStyle { FontSize = 16, Color = "#9aa7c0" }).SetOrigin(0.5f);

        Tweens.Add(new TweenConfig { Targets = badge, Y = 360, Duration = 1200, Ease = Ease.SineInOut, Yoyo = true, Repeat = -1 });
        badge.On("pointerdown", p => Cameras.Main.Shake(150, 0.02f));
    }

    public override void Update(float time, float delta)
    {
        badge.Angle += 0.05f * delta;
    }
}
""");
        Directory.CreateDirectory(Path.Combine(dir, "assets"));
        File.WriteAllText(Path.Combine(dir, "assets", "README.txt"), "Put images (.png), sounds (.wav) and data files here.\nLoad them in Preload():  Load.Image(\"hero\", \"assets/hero.png\");\n");
        Console.WriteLine($"Created {dir}");
        Console.WriteLine($"  cd {name}");
        Console.WriteLine($"  aphelion dev      # opens a window, edit {ns}Game.cs and save");
        Console.WriteLine("  aphelion publish  # build a self-contained game you can share");
        return 0;
    }
}
