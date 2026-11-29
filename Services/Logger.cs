using System.Text;

namespace DesktopImageDisplay.Services;

public static class Logger
{
    private static readonly object Gate = new();
    private static string? _path;
    private static bool _initialized;

    public static void Initialize(string path)
    {
        lock (Gate)
        {
            _path = path;
            _initialized = true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > 768 * 1024)
                {
                    var old = path + ".old";
                    File.Move(path, old, overwrite: true);
                }
            }
            catch
            {
                // Logging must never take the app down.
            }
        }
    }

    public static void Info(string message) => Write("INFO", message, null);
    public static void Warn(string message) => Write("WARN", message, null);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            lock (Gate)
            {
                if (!_initialized || _path is null)
                {
                    return;
                }

                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                  .Append(" [").Append(level).Append("] ")
                  .Append(message);
                if (ex is not null)
                {
                    sb.AppendLine().Append(ex);
                }

                File.AppendAllText(_path, sb.ToString() + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // Best effort only.
        }
    }
}
