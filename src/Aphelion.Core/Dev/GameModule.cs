using System;

namespace Aphelion;

/// <summary>Everything a game module needs while loading.</summary>
public sealed class GameContext
{
    public Game Game { get; }
    public Scene Scene { get; }
    public GameConfig Config => Game.Config;
    /// <summary>True when this load is a hot reload (code was saved while the window stayed open).</summary>
    public bool IsReload { get; }

    public GameContext(Game game, Scene scene, bool isReload) { Game = game; Scene = scene; IsReload = isReload; }
}

/// <summary>
/// Your game. Implement this once; it works both standalone (<c>AphelionApp.Run</c>) and under <c>aphelion dev</c>,
/// where <see cref="Load"/> is called again with a fresh scene every time you save a source file.
/// </summary>
public interface IGameModule
{
    /// <summary>Build the scene: create entities, add components, set up the camera.</summary>
    void Load(GameContext context);
    /// <summary>Release anything outside the scene (events, static state, files). The scene itself is destroyed for you.</summary>
    void Unload();
}

/// <summary>Optional: a module that wants a specific window size/title implements this (Phaser-style game options).</summary>
public interface IConfiguresGame
{
    GameConfig CreateConfig();
}
