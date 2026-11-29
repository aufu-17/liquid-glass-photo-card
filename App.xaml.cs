using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using DesktopImageDisplay.Services;

namespace DesktopImageDisplay;

public partial class App : Application
{
    private const string MutexName = @"Local\LiquidGlassPhotoCard.SingleInstance";
    private Mutex? _mutex;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var store = new ConfigStore();
        Logger.Initialize(store.LogPath);
        Logger.Info("Application starting.");

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        _ownsMutex = createdNew;

        if (!createdNew)
        {
            NativeMethods.ActivateExistingWindow(DesktopImageDisplay.MainWindow.WindowTitle);
            Logger.Info("Another instance is already running; exiting.");
            Shutdown(0);
            return;
        }

        try
        {
            var config = store.Load();
            StartupManager.SyncIfEnabled(config.StartWithWindows);

            var startedFromWindows = e.Args.Any(
                argument => string.Equals(argument, "--startup", StringComparison.OrdinalIgnoreCase));
            if (startedFromWindows)
            {
                Logger.Info("Started from the Windows logon startup entry.");
            }

            var window = new MainWindow(store, config, startedFromWindows);
            MainWindow = window;
            window.Show();
            Logger.Info($"Main window shown at {window.Left:0},{window.Top:0}; {config.Width}x{config.Height}.");

            if (e.Args.Any(argument => string.Equals(argument, "--settings", StringComparison.OrdinalIgnoreCase)))
            {
                Dispatcher.BeginInvoke(new Action(window.OpenSettings), DispatcherPriority.ApplicationIdle);
            }
        }
        catch (Exception ex)
        {
            Logger.Error("Fatal error while starting the application.", ex);
            MessageBox.Show(
                "照片卡片启动失败：\n" + ex.Message,
                "液态玻璃照片卡片",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Logger.Info("Application exiting.");
        if (_ownsMutex)
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // The mutex was not owned by this thread anymore.
            }
        }

        _mutex?.Dispose();
        _mutex = null;
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Logger.Error("Unhandled UI exception.", e.Exception);
        e.Handled = true;

        MessageBox.Show(
            "发生了意外错误，卡片将退出。\n\n" + e.Exception.Message,
            "液态玻璃照片卡片",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        Shutdown(1);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            Logger.Error("Unhandled domain exception.", ex);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        Logger.Info("Windows session ending.");
        if (MainWindow is DesktopImageDisplay.MainWindow card)
        {
            card.PrepareForSystemShutdown();
        }
        base.OnSessionEnding(e);
    }
}
