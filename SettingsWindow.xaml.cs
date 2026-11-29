using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopImageDisplay.Services;

namespace DesktopImageDisplay;

public partial class SettingsWindow : Window
{
    private readonly AppConfig _working;
    private readonly string _folder;

    public SettingsWindow(AppConfig working)
    {
        _working = working;
        _folder = Path.IsPathFullyQualified(working.ImagesFolder)
            ? working.ImagesFolder
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, working.ImagesFolder));

        InitializeComponent();

        foreach (var radio in IntervalPanel.Children.OfType<RadioButton>())
        {
            if (int.TryParse(radio.Tag?.ToString(), out var minutes) &&
                minutes == _working.IntervalMinutes)
            {
                radio.IsChecked = true;
                break;
            }
        }

        WidthBox.Text = _working.Width.ToString(CultureInfo.InvariantCulture);
        HeightBox.Text = _working.Height.ToString(CultureInfo.InvariantCulture);
        var x = _working.X ?? SystemParameters.VirtualScreenLeft +
            (SystemParameters.VirtualScreenWidth - _working.Width) / 2;
        var y = _working.Y ?? SystemParameters.VirtualScreenTop +
            (SystemParameters.VirtualScreenHeight - _working.Height) / 2;
        XBox.Text = Math.Round(x).ToString(CultureInfo.InvariantCulture);
        YBox.Text = Math.Round(y).ToString(CultureInfo.InvariantCulture);

        InfoCheck.IsChecked = _working.ShowInfo;
        ShuffleCheck.IsChecked = _working.Shuffle;
        ClickCheck.IsChecked = _working.ClickToSwitch;
        StartupCheck.IsChecked = _working.StartWithWindows;
        FolderText.Text = _folder;
    }

    public AppConfig? ResultConfig { get; private set; }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        HideError();

        if (!TryReadInt(WidthBox, 320, 1600, "宽度", out var width) ||
            !TryReadInt(HeightBox, 260, 1200, "高度", out var height) ||
            !TryReadInt(XBox, -20000, 20000, "X 坐标", out var x) ||
            !TryReadInt(YBox, -20000, 20000, "Y 坐标", out var y))
        {
            return;
        }

        var interval = 30;
        var selected = IntervalPanel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true);
        if (selected is not null && int.TryParse(selected.Tag?.ToString(), out var minutes))
        {
            interval = minutes;
        }

        var startWithWindows = StartupCheck.IsChecked == true;
        if (!StartupManager.TrySetEnabled(startWithWindows, out var startupError))
        {
            ShowError(startupError ?? "设置开机启动失败。");
            return;
        }

        var updated = _working.Clone();
        updated.Width = width;
        updated.Height = height;
        updated.X = x;
        updated.Y = y;
        updated.IntervalMinutes = interval;
        updated.ShowInfo = InfoCheck.IsChecked == true;
        updated.Shuffle = ShuffleCheck.IsChecked == true;
        updated.ClickToSwitch = ClickCheck.IsChecked == true;
        updated.StartWithWindows = startWithWindows;
        updated.Sanitize();

        ResultConfig = updated;
        DialogResult = true;
    }

    private bool TryReadInt(TextBox box, int min, int max, string label, out int value)
    {
        if (!int.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            ShowError($"{label}必须是整数。");
            box.Focus();
            box.SelectAll();
            return false;
        }

        if (value < min || value > max)
        {
            ShowError($"{label}需要在 {min} 到 {max} 之间。");
            box.Focus();
            box.SelectAll();
            return false;
        }

        return true;
    }

    private void CenterButton_Click(object sender, RoutedEventArgs e)
    {
        var width = int.TryParse(WidthBox.Text.Trim(), out var parsedWidth) ? parsedWidth : _working.Width;
        var height = int.TryParse(HeightBox.Text.Trim(), out var parsedHeight) ? parsedHeight : _working.Height;
        var x = SystemParameters.VirtualScreenLeft +
                (SystemParameters.VirtualScreenWidth - width) / 2;
        var y = SystemParameters.VirtualScreenTop +
                (SystemParameters.VirtualScreenHeight - height) / 2;
        XBox.Text = Math.Round(x).ToString(CultureInfo.InvariantCulture);
        YBox.Text = Math.Round(y).ToString(CultureInfo.InvariantCulture);
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_folder);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{_folder}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Logger.Error("Could not open photo folder from settings.", ex);
            ShowError("无法打开图片文件夹：" + ex.Message);
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed ||
            e.OriginalSource is DependencyObject source && FindAncestor<Button>(source) is not null)
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // The mouse may have been released between the event and DragMove.
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void HideError()
    {
        ErrorText.Text = string.Empty;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }
            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}
