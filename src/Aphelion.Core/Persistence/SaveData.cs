using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Aphelion;

/// <summary>
/// Small key/value save store (settings, high scores, progress) persisted as JSON.
/// Default folder: &lt;AppData&gt;/AphelionGames/&lt;GameName&gt;. Set <see cref="GameName"/> (or <see cref="Folder"/>) once at startup.
/// </summary>
public static class SaveData
{
    static Dictionary<string, string>? _data;
    static string? _folder;
    static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    public static string GameName { get; set; } = "Default";
    public static bool AutoSave { get; set; } = true;

    public static string Folder
    {
        get => _folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AphelionGames", GameName);
        set { _folder = value; _data = null; }
    }

    static string FilePath => Path.Combine(Folder, "save.json");

    static Dictionary<string, string> Data
    {
        get
        {
            if (_data != null) return _data;
            _data = new Dictionary<string, string>();
            try
            {
                if (File.Exists(FilePath))
                    _data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? _data;
            }
            catch (Exception ex) { Log.Warn("Could not read save file: " + ex.Message); }
            return _data;
        }
    }

    public static bool Has(string key) => Data.ContainsKey(key);

    public static void Set<T>(string key, T value)
    {
        Data[key] = JsonSerializer.Serialize(value, Json);
        if (AutoSave) Save();
    }

    public static T Get<T>(string key, T fallback = default!)
    {
        if (!Data.TryGetValue(key, out var json)) return fallback;
        try { return JsonSerializer.Deserialize<T>(json, Json) ?? fallback; }
        catch { return fallback; }
    }

    public static void Delete(string key) { if (Data.Remove(key) && AutoSave) Save(); }
    public static void DeleteAll() { Data.Clear(); if (AutoSave) Save(); }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Data, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Warn("Could not write save file: " + ex.Message); }
    }

    /// <summary>Forget in-memory data and re-read from disk on next access.</summary>
    public static void Reload() => _data = null;
}
