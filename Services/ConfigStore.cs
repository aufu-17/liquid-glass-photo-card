using System.Text.Json;

namespace DesktopImageDisplay.Services;

public sealed class ConfigStore
{
    private readonly string _dataDirectory;
    private readonly string _configPath;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public ConfigStore()
    {
        _dataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
        _configPath = Path.Combine(_dataDirectory, "config.json");
        LogPath = Path.Combine(_dataDirectory, "photo-card.log");
    }

    public string DataDirectory => _dataDirectory;
    public string ConfigPath => _configPath;
    public string LogPath { get; }

    public AppConfig Load()
    {
        try
        {
            if (!File.Exists(_configPath))
            {
                var fresh = new AppConfig();
                Save(fresh);
                return fresh;
            }

            var json = File.ReadAllText(_configPath);
            var config = JsonSerializer.Deserialize<AppConfig>(json, _jsonOptions) ?? new AppConfig();
            config.Sanitize();
            return config;
        }
        catch (Exception ex)
        {
            Logger.Error("Could not read config.json; using defaults.", ex);
            TryBackupBrokenConfig();
            var fallback = new AppConfig();
            Save(fallback);
            return fallback;
        }
    }

    public void Save(AppConfig config)
    {
        try
        {
            Directory.CreateDirectory(_dataDirectory);
            var json = JsonSerializer.Serialize(config, _jsonOptions);
            var tempPath = _configPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _configPath, overwrite: true);
        }
        catch (Exception ex)
        {
            Logger.Error("Could not save config.json.", ex);
        }
    }

    public string ResolveImagesFolder(AppConfig config)
    {
        var folder = config.ImagesFolder;
        return Path.IsPathFullyQualified(folder)
            ? folder
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, folder));
    }

    private void TryBackupBrokenConfig()
    {
        try
        {
            if (!File.Exists(_configPath))
            {
                return;
            }

            var backup = Path.Combine(_dataDirectory, $"config.broken-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Move(_configPath, backup, overwrite: true);
            Logger.Info($"Broken config backed up to {backup}");
        }
        catch
        {
            // Best effort only.
        }
    }
}
