namespace Lukup.App;

/// <summary>
/// Appends to %AppData%\Lukup\lukup.log.
///
/// Replaces Debug.WriteLine, which the compiler strips from Release builds —
/// meaning the published executable, the one actually in daily use, produced no
/// diagnostics at all while the error popup told the user to go and read them.
/// A background tray app also has no console to write to.
///
/// Deliberately tiny: no levels config, no rotation policy beyond a size cap, no
/// dependency. Enough to answer "why did that fail" after the fact.
/// </summary>
public static class Log
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Gate = new();

    private static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Lukup", "lukup.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            var path = LogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            lock (Gate)
            {
                // Truncate rather than rotate. A rotation scheme would be more
                // code and more files for a log nobody reads unless something
                // broke; the recent entries are the useful ones.
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    File.Delete(path);

                File.AppendAllText(path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never be the thing that breaks the app.
        }
    }
}
