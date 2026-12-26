using System.Text;
using System.Threading.Channels;
using System.Net.Http;
using LiveCaptionTranslator.Core;

namespace LiveCaptionTranslator.App;

/// <summary>
/// Owns the long-lived Live Captions watcher and the current translation worker.
/// Captions availability follows the Live Captions window: on shows the overlay and
/// starts a fresh caption session; off cancels pending work and hides it. The watcher
/// itself keeps running while hidden so turning Live Captions back on resumes everything.
/// </summary>
internal sealed class TranslationController : IAsyncDisposable
{
    private const int UnreadableResetMilliseconds = 800;
    private const int MaxContextPairs = 3;

    private readonly LiveCaptionsReader _reader = new();
    private readonly CaptionStabilizer _stabilizer = new();
    private readonly ITranslator _online;
    private readonly ITranslator _local;
    private readonly int _pollIntervalMilliseconds;
    private readonly CancellationTokenSource _runCancellation = new();

    private Task? _runTask;
    private CancellationTokenSource? _workerCancellation;
    private Channel<string>? _queue;
    private Task? _workerTask;

    private volatile TranslationBackend _backend;
    private volatile SourceLanguage _sourceLanguage;
    private volatile bool _captionsAvailable;
    private int _reconfigureRequested;
    private int _clearScreenRequested;
    private bool _disposed;

    // Fields below are owned by the polling loop.
    private TranslationBackend _appliedBackend;
    private SourceLanguage _appliedLanguage;
    private bool _baselineInitialized;
    private string? _lastText;
    private DateTimeOffset? _unreadableSince;

    public TranslationController(
        ITranslator online,
        ITranslator local,
        TranslationBackend backend,
        SourceLanguage sourceLanguage,
        int pollIntervalMilliseconds = 120)
    {
        _online = online;
        _local = local;
        _backend = backend;
        _sourceLanguage = sourceLanguage;
        _appliedBackend = backend;
        _appliedLanguage = sourceLanguage;
        _pollIntervalMilliseconds = pollIntervalMilliseconds;
    }

    public event Action<bool>? CaptionsAvailabilityChanged;

    public event Action<bool>? LocalModelLoadingChanged;

    public event Action? HistoryCleared;

    public event Action<string>? TranslationStarted;

    /// <summary>First argument is the source sentence, second is the text accumulated so far.</summary>
    public event Action<string, string>? TranslationDelta;

    public event Action<string, TranslationResult>? TranslationCompleted;

    public event Action<string, string>? TranslationFailed;

    public event Action<string>? BackgroundError;

    public bool IsCaptionsAvailable => _captionsAvailable;

    public void Start()
    {
        if (_disposed || _runTask is not null)
        {
            return;
        }

        _runTask = Task.Run(() => RunAsync(_runCancellation.Token));
    }

    /// <summary>
    /// Change the translation backend or source language. The change is applied by the
    /// polling loop: in-flight work is cancelled, old context is discarded, history is
    /// cleared and the next stable sentence is translated with the new settings.
    /// </summary>
    public void UpdateTranslationSettings(TranslationBackend backend, SourceLanguage sourceLanguage)
    {
        if (backend == _backend && sourceLanguage == _sourceLanguage)
        {
            return;
        }

        _backend = backend;
        _sourceLanguage = sourceLanguage;
        Interlocked.Exchange(ref _reconfigureRequested, 1);
    }

    /// <summary>
    /// Clear the displayed history, cancel any translation in flight, and treat what is
    /// currently on the Live Captions transcript as already seen so it does not pop back.
    /// Translation keeps running for whatever is said next.
    /// </summary>
    public void ClearScreen()
    {
        Interlocked.Exchange(ref _clearScreenRequested, 1);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await PollLoopAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal application exit.
        }
        catch (Exception ex)
        {
            BackgroundError?.Invoke("翻译后台出错：" + ex.Message);
        }
        finally
        {
            var wasAvailable = _captionsAvailable;
            _captionsAvailable = false;
            await StopWorkerAsync().ConfigureAwait(false);
            if (wasAvailable && !_disposed)
            {
                CaptionsAvailabilityChanged?.Invoke(false);
            }
        }
    }

    private async Task PollLoopAsync(CancellationToken cancellationToken)
    {
        if (_appliedBackend == TranslationBackend.Local)
        {
            // A local-mode app preloads its model as soon as it starts, even before a
            // Live Captions window appears.
            StartWorker();
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            if (Interlocked.Exchange(ref _reconfigureRequested, 0) == 1)
            {
                await ApplyReconfigurationAsync().ConfigureAwait(false);
            }

            if (Interlocked.Exchange(ref _clearScreenRequested, 0) == 1)
            {
                await ApplyClearScreenAsync().ConfigureAwait(false);
            }

            var now = DateTimeOffset.UtcNow;
            CaptionReadResult result;
            try
            {
                result = _reader.Poll();
            }
            catch (Exception ex)
            {
                result = new CaptionReadResult(CaptionReadStatus.Error, string.Empty, 0, ex.Message);
            }

            var windowExists = result.Status is CaptionReadStatus.Text or CaptionReadStatus.ElementUnavailable;
            if (windowExists)
            {
                _unreadableSince = null;

                if (!_captionsAvailable)
                {
                    _captionsAvailable = true;
                    _stabilizer.Reset();
                    _baselineInitialized = result.Status == CaptionReadStatus.ElementUnavailable;
                    if (_workerTask is null)
                    {
                        StartWorker();
                    }

                    CaptionsAvailabilityChanged?.Invoke(true);
                }

                if (result.Status == CaptionReadStatus.Text)
                {
                    _lastText = result.Text;

                    if (!_baselineInitialized)
                    {
                        // App started in the middle of an existing Live Captions session:
                        // skip complete old sentences, keep only an unfinished trailing sentence.
                        if (string.IsNullOrWhiteSpace(result.Text))
                        {
                            _stabilizer.Reset();
                        }
                        else
                        {
                            _stabilizer.SeedExistingText(result.Text);
                        }

                        _baselineInitialized = true;
                    }

                    foreach (var sentence in _stabilizer.Push(result.Text, now))
                    {
                        _queue?.Writer.TryWrite(sentence);
                    }
                }
            }
            else if (_captionsAvailable)
            {
                _unreadableSince ??= now;
                if ((now - _unreadableSince.Value).TotalMilliseconds >= UnreadableResetMilliseconds)
                {
                    _captionsAvailable = false;
                    await StopWorkerAsync().ConfigureAwait(false);
                    _stabilizer.Reset();
                    _baselineInitialized = false;
                    _lastText = null;
                    _unreadableSince = null;
                    CaptionsAvailabilityChanged?.Invoke(false);

                    if (_appliedBackend == TranslationBackend.Local)
                    {
                        await TryUnloadLocalAsync().ConfigureAwait(false);
                    }
                }
            }

            await Task.Delay(_pollIntervalMilliseconds, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ApplyReconfigurationAsync()
    {
        var backend = _backend;
        var language = _sourceLanguage;
        var backendChanged = backend != _appliedBackend;
        var languageChanged = language != _appliedLanguage;
        if (!backendChanged && !languageChanged)
        {
            return;
        }

        var previousBackend = _appliedBackend;
        _appliedBackend = backend;
        _appliedLanguage = language;

        await StopWorkerAsync().ConfigureAwait(false);
        _stabilizer.Reset();
        if (_captionsAvailable && !string.IsNullOrWhiteSpace(_lastText))
        {
            _stabilizer.SeedExistingText(_lastText);
        }

        _baselineInitialized = true;
        if (previousBackend == TranslationBackend.Local && backend == TranslationBackend.Online)
        {
            await TryUnloadLocalAsync().ConfigureAwait(false);
        }

        HistoryCleared?.Invoke();

        if (_captionsAvailable || backend == TranslationBackend.Local)
        {
            StartWorker();
        }
    }

    private async Task ApplyClearScreenAsync()
    {
        await StopWorkerAsync().ConfigureAwait(false);
        _stabilizer.Reset();
        if (_captionsAvailable && !string.IsNullOrWhiteSpace(_lastText))
        {
            // Unlike app startup, even a trailing unfinished sentence is already visible
            // on screen at this moment; mark everything there as seen.
            _stabilizer.SeedExistingText(_lastText, keepTrailingSentence: false);
        }

        _baselineInitialized = true;
        HistoryCleared?.Invoke();

        if (_captionsAvailable || _appliedBackend == TranslationBackend.Local)
        {
            StartWorker();
        }
    }

    private void StartWorker()
    {
        var translator = _appliedBackend == TranslationBackend.Online ? _online : _local;
        var language = _appliedLanguage;
        var cancellation = new CancellationTokenSource();
        var channel = Channel.CreateUnbounded<string>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

        _workerCancellation = cancellation;
        _queue = channel;
        _workerTask = Task.Run(
            () => TranslationLoopAsync(channel.Reader, translator, language, cancellation.Token));
    }

    private async Task StopWorkerAsync()
    {
        var cancellation = _workerCancellation;
        var queue = _queue;
        var task = _workerTask;

        _workerCancellation = null;
        _queue = null;
        _workerTask = null;

        if (cancellation is null)
        {
            return;
        }

        queue?.Writer.TryComplete();
        cancellation.Cancel();
        try
        {
            if (task is not null)
            {
                await task.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected while cancelling the current HTTP request.
        }
        catch (Exception ex)
        {
            BackgroundError?.Invoke(ex.Message);
        }
        finally
        {
            cancellation.Dispose();
        }
    }

    private async Task TranslationLoopAsync(
        ChannelReader<string> reader,
        ITranslator translator,
        SourceLanguage sourceLanguage,
        CancellationToken cancellationToken)
    {
        var context = new List<TranslationPair>();
        var loadingLocalModel = ReferenceEquals(translator, _local);
        if (loadingLocalModel)
        {
            LocalModelLoadingChanged?.Invoke(true);
        }

        try
        {
            try
            {
                // Starting a translation session (or switching back to local) loads the
                // local model immediately, so the first sentence does not wait for it.
                await translator.LoadAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                BackgroundError?.Invoke("加载本地模型失败：" + ex.Message);
            }
            finally
            {
                if (loadingLocalModel)
                {
                    LocalModelLoadingChanged?.Invoke(false);
                }
            }

            await foreach (var sentence in reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                TranslationStarted?.Invoke(sentence);

                TranslationResult result;
                var accumulated = new StringBuilder();
                try
                {
                    result = await translator.TranslateAsync(
                        sentence,
                        context,
                        chunk =>
                        {
                            accumulated.Append(chunk);
                            TranslationDelta?.Invoke(sentence, accumulated.ToString());
                        },
                        cancellationToken,
                        sourceLanguage).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    TranslationFailed?.Invoke(sentence, ex.Message);
                    continue;
                }

                context.Add(new TranslationPair(sentence, result.Text));
                while (context.Count > MaxContextPairs)
                {
                    context.RemoveAt(0);
                }

                TranslationCompleted?.Invoke(sentence, result);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal stop for a setting change, switching off captions, or app exit.
        }
    }

    private async Task TryUnloadLocalAsync()
    {
        try
        {
            await _local.UnloadAsync().ConfigureAwait(false);
        }
        catch (OllamaTranslationException ex) when (ex.InnerException is HttpRequestException)
        {
            // Ollama is not running, so there is no loaded model to unload.
        }
        catch (Exception ex)
        {
            BackgroundError?.Invoke("卸载本地模型失败：" + ex.Message);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _runCancellation.Cancel();
        if (_runTask is not null)
        {
            try
            {
                await _runTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Normal application exit.
            }
        }

        if (_appliedBackend == TranslationBackend.Local)
        {
            try
            {
                await _local.UnloadAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Error("Unloading local model while exiting", ex);
            }
        }

        _online.Dispose();
        _local.Dispose();
        _runCancellation.Dispose();
    }
}
