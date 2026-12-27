using System.Text.Json;

namespace VLCUpdater.Services;

/// <summary>Plain JSON in %LOCALAPPDATA% (unpackaged apps can't use ApplicationData.LocalSettings).</summary>
public static class StateStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>%LOCALAPPDATA%\VLCUpdater, or the Data folder next to the exe in a portable copy.</summary>
    public static readonly string Dir = Portable.IsPortable
        ? Portable.DataDir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VLCUpdater");
    private static readonly string FilePath = Path.Combine(Dir, "state.json");

    /// <summary>Reads state.json, or the backup of the previous save if it is damaged.</summary>
    public static AppState Load()
    {
        return Migrate(TryRead(FilePath) ?? TryRead(FilePath + ".bak") ?? new AppState());
    }

    /// <summary>
    /// 27.5: orange used to be the default and was written to every state.json, so it moves to the Windows accent once.
    /// Anyone who wants orange picks it again and it stays.
    /// </summary>
    private static AppState Migrate(AppState state)
    {
        if (state.Migrated275) return state;
        if (string.Equals(state.AccentColor, "orange", StringComparison.OrdinalIgnoreCase)) state.AccentColor = "system";
        state.Migrated275 = true;
        return state;
    }

    private static AppState? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(path));
            if (state is null) return null;
            // A hand-edited or damaged file can say "null" where a value is required.
            state.History ??= new();
            state.ArchOverride ??= "auto";
            state.AccentColor ??= "system";
            state.Backdrop = state.Backdrop switch { "black" => "alt", "acrylic" or null => "default", var other => other };
            return state;
        }
        catch { return null; }
    }

    public static void Save(AppState state)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            // Write-then-swap so a crash mid-write can't leave a half-written state.json.
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(state, Json));
            if (TryRead(FilePath) is not null) File.Copy(FilePath, FilePath + ".bak", overwrite: true);
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { /* non-fatal */ }
    }
}
