using Aphelion;
using Aphelion.Window;

namespace PlatformerSample;

public static class Program
{
    // Standalone: `dotnet run`.  Hot reload: `aphelion dev samples/PlatformerSample`.
    public static void Main() => AphelionApp.Run(new PlatformerGame(), new GameConfig { Title = "Aphelion Platformer" });
}
