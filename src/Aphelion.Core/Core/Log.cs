using System;

namespace Aphelion;

public enum LogLevel { Debug, Info, Warning, Error }

/// <summary>Minimal static logger. Replace <see cref="Sink"/> to redirect output.</summary>
public static class Log
{
    public static LogLevel MinLevel = LogLevel.Info;
    public static Action<LogLevel, string> Sink = (lvl, msg) =>
        Console.WriteLine($"[Aphelion:{lvl}] {msg}");

    public static void Debug(string m) { if (MinLevel <= LogLevel.Debug) Sink(LogLevel.Debug, m); }
    public static void Info(string m) { if (MinLevel <= LogLevel.Info) Sink(LogLevel.Info, m); }
    public static void Warn(string m) { if (MinLevel <= LogLevel.Warning) Sink(LogLevel.Warning, m); }
    public static void Error(string m) { if (MinLevel <= LogLevel.Error) Sink(LogLevel.Error, m); }
}
