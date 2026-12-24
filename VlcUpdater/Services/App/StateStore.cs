using System.Text.Json;

namespace VlcUpdater.Services;

/// <summary>Plain JSON in %LOCALAPPDATA% (unpackaged apps can't use ApplicationData.LocalSettings).</summary>
public static class StateStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>%LOCALAPPDATA%\VlcUpdater, or the Data folder next to the exe in a portable copy.</summary>
    public static readonly string Dir = Portable.IsPortable
        ? Portable.DataDir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VlcUpdater");
    private static readonly string FilePath = Path.Combine(Dir, "state.json");

    /// <summary>Reads state.json, or the backup of the previous save if it is damaged.</summary>
    public static AppState Load()
    {
        return TryRead(FilePath) ?? TryRead(FilePath + ".bak") ?? new AppState();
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
            state.AccentColor ??= "orange";
            state.Backdrop ??= "black";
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
