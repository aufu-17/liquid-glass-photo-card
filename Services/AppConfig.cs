namespace DesktopImageDisplay.Services;

/// <summary>
/// Everything that is persisted between runs. Sizes and positions are in WPF
/// device-independent pixels so the card stays where the user put it.
/// </summary>
public sealed class AppConfig
{
    public int Width { get; set; } = 660;
    public int Height { get; set; } = 520;

    /// <summary>Screen position of the visible card (not of the transparent shadow margin).</summary>
    public double? X { get; set; }
    public double? Y { get; set; }

    public int IntervalMinutes { get; set; } = 30;
    public bool ShowInfo { get; set; } = true;
    public bool Shuffle { get; set; } = false;
    public bool ClickToSwitch { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;

    /// <summary>Relative paths are resolved against the application directory.</summary>
    public string ImagesFolder { get; set; } = "pic";

    public bool HasShownHint { get; set; } = false;

    public AppConfig Clone() => (AppConfig)MemberwiseClone();

    public void Sanitize()
    {
        Width = Math.Clamp(Width, 320, 1600);
        Height = Math.Clamp(Height, 260, 1200);
        IntervalMinutes = IntervalMinutes switch
        {
            <= 0 => 0,
            5 => 5,
            10 => 10,
            15 => 15,
            30 => 30,
            60 => 60,
            120 => 120,
            _ => 30
        };
        if (string.IsNullOrWhiteSpace(ImagesFolder))
        {
            ImagesFolder = "pic";
        }
    }
}
