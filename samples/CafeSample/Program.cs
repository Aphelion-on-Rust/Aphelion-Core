using Aphelion;
using Aphelion.Window;

namespace CafeSample;

public static class Program
{
    // Standalone: `dotnet run`.  Hot reload: `aphelion dev samples/CafeSample`.
    public static void Main() => AphelionApp.Run(new CafeGame(), new GameConfig { Title = "Aphelion Cafe" });
}
