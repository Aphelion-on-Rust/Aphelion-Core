using System;
using Aphelion.Audio;

namespace Aphelion.Window;

/// <summary>One-line standalone launcher: <c>AphelionApp.Run(new MyGame());</c></summary>
public static class AphelionApp
{
    public static void Run(IGameModule module, GameConfig? config = null)
    {
        Sound.Backend = OpenAlAudioBackend.TryCreate(out var audio) ? audio! : new NullAudioBackend();
        config ??= (module as IConfiguresGame)?.CreateConfig() ?? new GameConfig();
        var game = new Game(config, new GlWindowBackend());
        module.Load(new GameContext(game, game.Scene, isReload: false));
        game.Run();
        module.Unload();
    }
}
