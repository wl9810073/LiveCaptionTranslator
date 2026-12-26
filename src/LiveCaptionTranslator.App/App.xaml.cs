using System.Windows;
using System.Windows.Threading;
using LiveCaptionTranslator.Core;
using MessageBox = System.Windows.MessageBox;

namespace LiveCaptionTranslator.App;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceName = "Local\\LiveCaptionTranslator.SingleInstance";

    private readonly SettingsStore _settingsStore = new();
    private AppSettings _settings = new();
    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private TranslationController? _controller;
    private OverlayWindow? _overlay;
    private TrayIcon? _tray;
    private bool _isExiting;
    private volatile bool _captionsAvailable;
    private volatile bool _translationActive;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            StartApplication();
        }
        catch (Exception ex)
        {
            Log.Error("Startup", ex);
            MessageBox.Show(
                "实时字幕翻译器启动失败：\n" + ex.Message,
                "实时字幕翻译器",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void StartApplication()
    {
        _singleInstanceMutex = new Mutex(true, SingleInstanceName, out var createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            // The already-running instance owns the overlay and Live Captions watcher.
            // Launching again must not block behind a modal dialog.
            Shutdown();
            return;
        }

        AutoStart.EnsureRegistered();
        _settings = _settingsStore.Load();
        _settingsStore.Save(_settings);
        _overlay = new OverlayWindow(_settings);
        _overlay.SettingsChanged += OnOverlaySettingsChanged;
        _overlay.ExitRequested += OnExitRequested;
        _overlay.ClearScreenRequested += OnClearScreenRequested;

        _controller = new TranslationController(
            new BilibiliTranslator(),
            new OllamaTranslator(),
            _settings.TranslationBackend,
            _settings.SourceLanguage);
        _controller.CaptionsAvailabilityChanged += OnCaptionsAvailabilityChanged;
        _controller.LocalModelLoadingChanged += OnLocalModelLoadingChanged;
        _controller.HistoryCleared += OnHistoryCleared;
        _controller.TranslationStarted += OnTranslationStarted;
        _controller.TranslationDelta += OnTranslationDelta;
        _controller.TranslationCompleted += OnTranslationCompleted;
        _controller.TranslationFailed += OnTranslationFailed;
        _controller.BackgroundError += OnBackgroundError;

        _tray = new TrayIcon();
        _tray.ExitRequested += OnExitRequested;

        _controller.Start();
        UpdateTrayUi();
    }

    private void OnOverlaySettingsChanged(AppSettings updated)
    {
        _settings = updated.Normalize();
        _settingsStore.Save(_settings);
        _controller?.UpdateTranslationSettings(_settings.TranslationBackend, _settings.SourceLanguage);
    }

    private void OnCaptionsAvailabilityChanged(bool available)
    {
        _captionsAvailable = available;
        if (!available)
        {
            _translationActive = false;
        }

        PostUi(() =>
        {
            if (available)
            {
                _overlay?.ShowWaiting();
            }
            else
            {
                _overlay?.ClearHistory();
                _overlay?.HideOverlay();
            }

            UpdateTrayUi();
        });
    }

    private void OnHistoryCleared()
    {
        _translationActive = false;
        PostUi(() =>
        {
            _overlay?.ClearHistory();
            UpdateTrayUi();
        });
    }

    private void OnLocalModelLoadingChanged(bool loading)
    {
        PostUi(() => _overlay?.SetLocalModelLoading(loading));
    }

    private void OnClearScreenRequested()
    {
        _controller?.ClearScreen();
    }

    private void OnTranslationStarted(string source)
    {
        _translationActive = true;
        PostUi(() =>
        {
            _overlay?.BeginTranslation();
            UpdateTrayUi();
        });
    }

    private void OnTranslationDelta(string source, string accumulatedText)
    {
        PostUi(() => _overlay?.UpdateStreaming(accumulatedText));
    }

    private void OnTranslationCompleted(string source, TranslationResult result)
    {
        _translationActive = false;
        PostUi(() =>
        {
            _overlay?.CompleteTranslation(result.Text);
            UpdateTrayUi();
        });
    }

    private void OnTranslationFailed(string source, string message)
    {
        _translationActive = false;
        PostUi(() =>
        {
            _overlay?.CancelTranslation();
            _tray?.ShowBalloon("翻译失败", message, warning: true);
            UpdateTrayUi();
        });
    }

    private void OnBackgroundError(string message)
    {
        PostUi(() => _tray?.ShowBalloon("翻译器出错", message, warning: true));
    }

    private void UpdateTrayUi()
    {
        _tray?.Update(BuildTrayTooltip());
    }

    private string BuildTrayTooltip()
    {
        if (!_captionsAvailable)
        {
            return "字幕翻译 · 等待实时字幕";
        }

        return _translationActive
            ? "字幕翻译 · 正在翻译…"
            : "字幕翻译 · 已连接";
    }

    private void PostUi(Action action)
    {
        if (Dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.BeginInvoke(action);
        }
    }

    private async void OnExitRequested()
    {
        await ExitApplicationAsync();
    }

    private async Task ExitApplicationAsync()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        try
        {
            _tray?.Dispose();
            _tray = null;
        }
        catch (Exception ex)
        {
            Log.Error("Disposing tray icon", ex);
        }

        if (_controller is not null)
        {
            try
            {
                await _controller.DisposeAsync();
            }
            catch (Exception ex)
            {
                Log.Error("Disposing controller", ex);
            }

            _controller = null;
        }

        try
        {
            _overlay?.CloseForExit();
        }
        catch (Exception ex)
        {
            Log.Error("Closing overlay", ex);
        }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_controller is not null)
        {
            try
            {
                _controller.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Log.Error("Final disposal", ex);
            }

            _controller = null;
        }

        _tray?.Dispose();
        _tray = null;

        if (_ownsMutex)
        {
            try
            {
                _singleInstanceMutex?.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // The mutex was not owned on this thread; nothing useful to do while exiting.
            }

            _ownsMutex = false;
        }

        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("UI exception", e.Exception);
        e.Handled = true;
        MessageBox.Show(
            "程序遇到了一个问题，已记录错误日志。\n\n" + e.Exception.Message,
            "实时字幕翻译器",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Error("Unobserved task exception", e.Exception);
        e.SetObserved();
    }
}
