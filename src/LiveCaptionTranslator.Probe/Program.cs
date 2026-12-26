using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading.Channels;
using LiveCaptionTranslator.Core;

namespace LiveCaptionTranslator.Probe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        ProbeOptions options;
        try
        {
            options = ProbeOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine("参数错误：" + ex.Message);
            PrintHelp();
            return 2;
        }

        if (options.ShowHelp)
        {
            PrintHelp();
            return 0;
        }

        if (options.OnceText is not null)
        {
            return RunOnce(options);
        }

        var reader = new LiveCaptionsReader();
        var stabilizer = new CaptionStabilizer(options.Stabilizer);
        var stopwatch = Stopwatch.StartNew();
        using var stop = new CancellationTokenSource();
        using var translator = options.Translate
            ? new OllamaTranslator(new OllamaTranslatorOptions
            {
                Endpoint = options.OllamaEndpoint,
                Model = options.Model,
            })
            : null;
        TranslationWorker? translationWorker = null;

        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            stop.Cancel();
        };

        Console.WriteLine("实时字幕稳定句探针");
        Console.WriteLine("请先确认：实时字幕已开启（Win+Ctrl+L），识别语言设为英语。");
        Console.WriteLine(
            "轮询 {0}ms；句中句末等待 {1}ms；句尾句末等待 {2}ms；无标点停顿 {3}ms。按 Ctrl+C 停止。",
            options.IntervalMilliseconds,
            options.Stabilizer.InternalSentenceStableMilliseconds,
            options.Stabilizer.EndSentenceStableMilliseconds,
            options.Stabilizer.PauseStableMilliseconds);

        if (translator is not null)
        {
            translationWorker = new TranslationWorker(translator, maxContextPairs: 3);
            Console.WriteLine("离线翻译已开启：模型 {0}，服务 {1}。首次加载模型可能需要几秒。", options.Model, options.OllamaEndpoint);
        }

        Console.WriteLine();

        string? lastNotice = null;
        DateTimeOffset? unreadableSince = null;
        DateTimeOffset nextNoticeAt = DateTimeOffset.MinValue;
        var snapshots = 0;
        var commits = 0;
        string? previousSnapshot = null;
        var baselineInitialized = false;

        while (!stop.IsCancellationRequested
            && (options.Seconds <= 0 || stopwatch.Elapsed.TotalSeconds < options.Seconds))
        {
            var now = DateTimeOffset.UtcNow;
            var result = reader.Poll();

            if (result.Status == CaptionReadStatus.Text)
            {
                unreadableSince = null;
                snapshots++;

                if (options.TraceSnapshots && result.Text != previousSnapshot)
                {
                    Console.WriteLine(
                        "[{0:HH:mm:ss.fff}] SNAP {1}",
                        now.ToLocalTime(),
                        result.Text.Replace("\r", "\\r").Replace("\n", "\\n"));
                }

                previousSnapshot = result.Text;

                if (!baselineInitialized)
                {
                    // Don't translate a long transcript that was already on screen before
                    // the probe started. Keep only an unfinished trailing sentence.
                    stabilizer.SeedExistingText(result.Text);
                    baselineInitialized = true;
                }

                if (lastNotice != "connected")
                {
                    Console.WriteLine(
                        "[{0:HH:mm:ss.fff}] 已连接实时字幕（进程 {1}），开始等待英文句子…",
                        now.ToLocalTime(),
                        result.ProcessId);
                    lastNotice = "connected";
                }

                foreach (var sentence in stabilizer.Push(result.Text, now))
                {
                    commits++;
                    Console.WriteLine("[{0:HH:mm:ss.fff}] EN  {1}", now.ToLocalTime(), sentence);
                    translationWorker?.Enqueue(sentence);
                }
            }
            else
            {
                unreadableSince ??= now;
                if ((now - unreadableSince.Value).TotalMilliseconds >= 1500)
                {
                    stabilizer.Reset();
                    baselineInitialized = false;
                }

                if (lastNotice != result.Detail && now >= nextNoticeAt)
                {
                    Console.WriteLine(
                        "[{0:HH:mm:ss.fff}] 暂时读不到字幕：{1}",
                        now.ToLocalTime(),
                        result.Detail ?? result.Status.ToString());
                    lastNotice = result.Detail;
                    nextNoticeAt = now.AddSeconds(3);
                }
            }

            stop.Token.WaitHandle.WaitOne(options.IntervalMilliseconds);
        }

        if (translationWorker is not null)
        {
            translationWorker.CompleteAsync(cancel: stop.IsCancellationRequested).GetAwaiter().GetResult();
        }

        if (translator is not null && options.UnloadAfter)
        {
            try
            {
                translator.UnloadAsync().GetAwaiter().GetResult();
                Console.WriteLine("已请求 Ollama 卸载模型并释放显存。");
            }
            catch (Exception ex)
            {
                Console.WriteLine("卸载模型失败：" + ex.Message);
            }
        }

        Console.WriteLine();
        Console.WriteLine(
            "结束：读取快照 {0} 次，提交英文 {1} 句，用时 {2:F1} 秒。",
            snapshots,
            commits,
            stopwatch.Elapsed.TotalSeconds);
        if (translationWorker is not null)
        {
            Console.WriteLine(
                "翻译：完成 {0} 句，失败 {1} 句。",
                translationWorker.Completed,
                translationWorker.Failed);
        }

        return 0;
    }

    private static int RunOnce(ProbeOptions options)
    {
        Console.WriteLine("用本机 Ollama 模型 {0} 翻译一句话…", options.Model);
        try
        {
            using var translator = new OllamaTranslator(new OllamaTranslatorOptions
            {
                Endpoint = options.OllamaEndpoint,
                Model = options.Model,
            });
            var result = translator.TranslateAsync(
                options.OnceText!,
                onDelta: chunk => Console.Write(chunk)).GetAwaiter().GetResult();
            Console.WriteLine();
            Console.WriteLine(
                "[首字 {0:0.00}s，完成 {1:0.00}s，输出 {2} tokens]",
                result.FirstTokenLatency.TotalSeconds,
                result.TotalLatency.TotalSeconds,
                result.OutputTokens);

            if (options.UnloadAfter)
            {
                translator.UnloadAsync().GetAwaiter().GetResult();
                Console.WriteLine("已请求 Ollama 卸载模型并释放显存。");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("翻译失败：" + ex.Message);
            return 1;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            用法：tools\probe.cmd [选项]

              --translate                   把稳定句发给本机 Ollama，显示中文译文
              --model <名字>                 Ollama 模型，默认 qwen3:8b
              --ollama-url <地址>            Ollama 服务地址，默认 http://127.0.0.1:11434/
              --unload-after                退出前让 Ollama 卸载模型、释放显存
              --once "<英文句子>"            不读实时字幕，只翻译这一句，用来快速检查 Ollama
              --trace-snapshots             每次字幕文本变化时打印原始快照（排查切句问题用）
              --seconds <秒>                 运行指定秒数后自动结束；0 表示手动停止（默认）
              --interval-ms <毫秒>           读取字幕的间隔，默认 120
              --internal-stable-ms <毫秒>    句末后面已经出现新词时，再稳定多久，默认 500
              --end-stable-ms <毫秒>         句末在字幕最末尾时，再稳定多久，默认 1400
              --pause-stable-ms <毫秒>       没有标点时等待多久作为停顿，默认 5000
              --help                         显示这份帮助

            需要 Windows 11 的“实时辅助字幕”已经开启，并且识别语言设为英语。
            """);
    }
}

internal sealed class TranslationWorker
{
    private readonly OllamaTranslator _translator;
    private readonly int _maxContextPairs;
    private readonly Channel<string> _queue = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource _cancellation = new();
    private readonly List<TranslationPair> _context = new();
    private readonly Task _task;
    private int _completed;
    private int _failed;

    public TranslationWorker(OllamaTranslator translator, int maxContextPairs)
    {
        _translator = translator;
        _maxContextPairs = maxContextPairs;
        _task = Task.Run(RunAsync);
    }

    public int Completed => Volatile.Read(ref _completed);

    public int Failed => Volatile.Read(ref _failed);

    public void Enqueue(string sentence)
    {
        _queue.Writer.TryWrite(sentence);
    }

    public async Task CompleteAsync(bool cancel)
    {
        _queue.Writer.TryComplete();
        if (cancel)
        {
            _cancellation.Cancel();
        }

        try
        {
            await _task.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C while a translation was in flight.
        }
    }

    private async Task RunAsync()
    {
        await foreach (var sentence in _queue.Reader.ReadAllAsync(_cancellation.Token).ConfigureAwait(false))
        {
            try
            {
                var result = await _translator.TranslateAsync(
                    sentence,
                    _context,
                    cancellationToken: _cancellation.Token).ConfigureAwait(false);

                Console.WriteLine(
                    "[{0:HH:mm:ss.fff}] ZH  {1}  [{2:0.00}s 首字 / {3:0.00}s 完成, {4} tokens]",
                    DateTimeOffset.Now,
                    result.Text,
                    result.FirstTokenLatency.TotalSeconds,
                    result.TotalLatency.TotalSeconds,
                    result.OutputTokens);

                if (_maxContextPairs > 0)
                {
                    _context.Add(new TranslationPair(sentence, result.Text));
                    while (_context.Count > _maxContextPairs)
                    {
                        _context.RemoveAt(0);
                    }
                }

                Interlocked.Increment(ref _completed);
            }
            catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _failed);
                Console.WriteLine("[{0:HH:mm:ss.fff}] 翻译失败：{1}", DateTimeOffset.Now, ex.Message);
            }
        }
    }
}

internal sealed class ProbeOptions
{
    public int Seconds { get; private set; }
    public int IntervalMilliseconds { get; private set; } = 120;
    public bool ShowHelp { get; private set; }
    public bool Translate { get; private set; }
    public bool UnloadAfter { get; private set; }
    public bool TraceSnapshots { get; private set; }
    public string? OnceText { get; private set; }
    public string Model { get; private set; } = OllamaTranslatorOptions.DefaultModel;
    public Uri OllamaEndpoint { get; private set; } = new("http://127.0.0.1:11434/");
    public CaptionStabilizerOptions Stabilizer { get; private set; } = new();

    public static ProbeOptions Parse(string[] args)
    {
        var result = new ProbeOptions();

        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            switch (name)
            {
                case "--help":
                case "-h":
                    result.ShowHelp = true;
                    break;
                case "--translate":
                    result.Translate = true;
                    break;
                case "--unload-after":
                    result.UnloadAfter = true;
                    break;
                case "--once":
                    result.OnceText = ParseString(name, ref i, args);
                    break;
                case "--trace-snapshots":
                    result.TraceSnapshots = true;
                    break;
                case "--model":
                    result.Model = ParseString(name, ref i, args);
                    break;
                case "--ollama-url":
                    var address = ParseString(name, ref i, args);
                    if (!Uri.TryCreate(address, UriKind.Absolute, out var endpoint)
                        || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
                    {
                        throw new ArgumentException("--ollama-url 必须是 HTTP 地址：" + address);
                    }

                    result.OllamaEndpoint = endpoint;
                    break;
                case "--seconds":
                    result.Seconds = ParsePositive(name, ref i, args, allowZero: true);
                    break;
                case "--interval-ms":
                    result.IntervalMilliseconds = ParsePositive(name, ref i, args);
                    break;
                case "--internal-stable-ms":
                    result.Stabilizer = result.Stabilizer with
                    {
                        InternalSentenceStableMilliseconds = ParsePositive(name, ref i, args),
                    };
                    break;
                case "--end-stable-ms":
                    result.Stabilizer = result.Stabilizer with
                    {
                        EndSentenceStableMilliseconds = ParsePositive(name, ref i, args),
                    };
                    break;
                case "--pause-stable-ms":
                    result.Stabilizer = result.Stabilizer with
                    {
                        PauseStableMilliseconds = ParsePositive(name, ref i, args),
                    };
                    break;
                default:
                    throw new ArgumentException("不认识的选项：" + name);
            }
        }

        return result;
    }

    private static string ParseString(string name, ref int index, string[] args)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException(name + " 后面要写一个值。");
        }

        index++;
        if (args[index].Length == 0)
        {
            throw new ArgumentException(name + " 的值不能为空。");
        }

        return args[index];
    }

    private static int ParsePositive(string name, ref int index, string[] args, bool allowZero = false)
    {
        var value = ParseString(name, ref index, args);
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || number < 0
            || (number == 0 && !allowZero))
        {
            throw new ArgumentException(name + " 的值不正确：" + value);
        }

        return number;
    }
}
