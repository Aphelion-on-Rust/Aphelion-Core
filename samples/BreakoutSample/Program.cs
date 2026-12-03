using Aphelion.Window;

namespace BreakoutSample;

public static class Program
{
    // Standalone: `dotnet run`.  Hot reload: `aphelion dev samples/BreakoutSample`.
    public static void Main() => AphelionApp.Run(new BreakoutGame());
}
