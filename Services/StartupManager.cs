using Microsoft.Win32;

namespace DesktopImageDisplay.Services;

/// <summary>
/// Optional "start with Windows" support. This only writes a tiny value in the
/// current user's Run key; no files are copied to the C: drive.
/// </summary>
public static class StartupManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "LiquidGlassPhotoCard";

    public static bool TrySetEnabled(bool enabled, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);

            if (key is null)
            {
                error = "无法打开 Windows 启动项注册表键。";
                return false;
            }

            if (enabled)
            {
                var exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe))
                {
                    error = "无法确定程序路径，不能设置开机启动。";
                    return false;
                }

                // --startup lets the running instance tell whether it was
                // launched by Windows logon instead of a manual double-click.
                key.SetValue(ValueName, $"\"{exe}\" --startup");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("Could not update startup registry value.", ex);
            error = "设置开机启动失败：" + ex.Message;
            return false;
        }
    }

    public static void SyncIfEnabled(bool enabled)
    {
        if (enabled)
        {
            TrySetEnabled(true, out _);
        }
    }
}
