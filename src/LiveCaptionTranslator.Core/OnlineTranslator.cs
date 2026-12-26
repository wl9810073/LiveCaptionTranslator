using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LiveCaptionTranslator.Core;

public sealed record OnlineTranslatorOptions
{
    public const string DefaultModel = "Index-Translate-35B-A3B";

    // Default endpoint is stored encoded to keep the public service details out of source.
    // Override with the LCT_ONLINE_ENDPOINT environment variable if the service moves.
    private const string EncodedDefaultEndpoint =
        "aHR0cHM6Ly9pbmRleC10cmFuc2xhdGUuYmlsaWJpbGkuY29tL3YxL2NoYXQvY29tcGxldGlvbnM=";

    public Uri Endpoint { get; init; } = ResolveDefaultEndpoint();

    private static Uri ResolveDefaultEndpoint()
    {
        var custom = Environment.GetEnvironmentVariable("LCT_ONLINE_ENDPOINT");
        return !string.IsNullOrWhiteSpace(custom)
            ? new Uri(custom)
            : new Uri(Encoding.UTF8.GetString(Convert.FromBase64String(EncodedDefaultEndpoint)));
    }

    public string Model { get; init; } = DefaultModel;

    public int MaxContextPairs { get; init; } = 3;

    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(20);

    internal void Validate()
    {
        if (!Endpoint.IsAbsoluteUri || (Endpoint.Scheme != Uri.UriSchemeHttp && Endpoint.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Online translation endpoint must be an absolute HTTP(S) address.", nameof(Endpoint));
        }

        if (string.IsNullOrWhiteSpace(Model))
        {
            throw new ArgumentException("Model must not be empty.", nameof(Model));
        }

        if (MaxContextPairs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxContextPairs));
        }

        if (RequestTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(RequestTimeout));
        }
    }
}

public sealed class OnlineTranslationException : Exception
{
    public OnlineTranslationException(string message)
        : base(message)
    {
    }

    public OnlineTranslationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Sends stable subtitle sentences to a free public online translation endpoint.
/// No account or API key is used. Subtitle text leaves the computer when this backend
/// is selected.
/// </summary>
public sealed class OnlineTranslator : ITranslator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly OnlineTranslatorOptions _options;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;

    public OnlineTranslator(OnlineTranslatorOptions? options = null, HttpClient? httpClient = null)
    {
        _options = options ?? new OnlineTranslatorOptions();
        _options.Validate();
        _ownsClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
    }

    public OnlineTranslatorOptions Options => _options;

    public async Task<TranslationResult> TranslateAsync(
        string sourceText,
        IReadOnlyList<TranslationPair>? context = null,
        Action<string>? onDelta = null,
        CancellationToken cancellationToken = default,
        SourceLanguage sourceLanguage = SourceLanguage.English)
    {
        if (string.IsNullOrWhiteSpace(sourceText))
        {
            throw new ArgumentException("Source text must not be empty.", nameof(sourceText));
        }

        var payload = new
        {
            model = _options.Model,
            stream = false,
            messages = new[] { new ChatMessage("user", BuildPrompt(sourceText.Trim(), context, sourceLanguage)) },
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.RequestTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, _options.Endpoint);
        request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions));
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };

        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token)
                .ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new OnlineTranslationException(
                    $"在线翻译失败（HTTP {(int)response.StatusCode}）：{ExtractError(body, response.ReasonPhrase)}");
            }

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (!root.TryGetProperty("choices", out var choices)
                || choices.ValueKind != JsonValueKind.Array
                || choices.GetArrayLength() == 0
                || !choices[0].TryGetProperty("message", out var message)
                || !message.TryGetProperty("content", out var content)
                || content.ValueKind != JsonValueKind.String)
            {
                throw new OnlineTranslationException("在线翻译返回了看不懂的数据。");
            }

            var translation = (content.GetString() ?? string.Empty).Trim();
            if (translation.Length == 0)
            {
                throw new OnlineTranslationException("在线翻译没有返回译文。");
            }

            var promptTokens = 0;
            var outputTokens = 0;
            if (root.TryGetProperty("usage", out var usage))
            {
                if (usage.TryGetProperty("prompt_tokens", out var prompt) && prompt.TryGetInt32(out var parsedPrompt))
                {
                    promptTokens = parsedPrompt;
                }

                if (usage.TryGetProperty("completion_tokens", out var completion)
                    && completion.TryGetInt32(out var parsedCompletion))
                {
                    outputTokens = parsedCompletion;
                }
            }

            stopwatch.Stop();
            onDelta?.Invoke(translation);
            return new TranslationResult(
                translation,
                stopwatch.Elapsed,
                stopwatch.Elapsed,
                promptTokens,
                outputTokens);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OnlineTranslationException(
                $"在线翻译超过 {_options.RequestTimeout.TotalSeconds:0} 秒没有回应。");
        }
        catch (HttpRequestException ex)
        {
            throw new OnlineTranslationException("连不上在线翻译服务，请检查网络；也可以切到本地模型。", ex);
        }
        catch (JsonException ex)
        {
            throw new OnlineTranslationException("在线翻译返回的数据格式不对。", ex);
        }
    }

    public Task UnloadAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task LoadAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    private string BuildPrompt(
        string sourceText,
        IReadOnlyList<TranslationPair>? context,
        SourceLanguage sourceLanguage)
    {
        var builder = new StringBuilder();
        builder.Append("请把下面的")
            .Append(SourceLanguageCatalog.GetDisplayName(sourceLanguage))
            .Append("字幕翻译成自然、简洁的简体中文，只输出译文，不要解释，不要引号。");

        if (context is not null && _options.MaxContextPairs > 0)
        {
            var start = Math.Max(0, context.Count - _options.MaxContextPairs);
            var wroteHeader = false;
            for (var i = start; i < context.Count; i++)
            {
                var pair = context[i];
                if (string.IsNullOrWhiteSpace(pair.Source) || string.IsNullOrWhiteSpace(pair.Translation))
                {
                    continue;
                }

                if (!wroteHeader)
                {
                    builder.Append("\n\n最近已翻译的上下文（只用来保持连贯，不要重复翻译）：");
                    wroteHeader = true;
                }

                builder.Append("\n原文：").Append(pair.Source);
                builder.Append("\n译文：").Append(pair.Translation);
            }
        }

        builder.Append("\n\n需要翻译的字幕：\n").Append(sourceText);
        return builder.ToString();
    }

    private static string ExtractError(string body, string? fallback)
    {
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (root.TryGetProperty("error", out var error))
                {
                    if (error.ValueKind == JsonValueKind.String)
                    {
                        return error.GetString() ?? string.Empty;
                    }

                    if (error.ValueKind == JsonValueKind.Object
                        && error.TryGetProperty("message", out var errorMessage)
                        && errorMessage.ValueKind == JsonValueKind.String)
                    {
                        return errorMessage.GetString() ?? string.Empty;
                    }
                }

                if (root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
                {
                    return message.GetString() ?? string.Empty;
                }
            }
            catch (JsonException)
            {
                // Fall through to raw text.
            }

            return body.Length > 240 ? body[..240] : body;
        }

        return fallback ?? "未知错误";
    }

    private sealed record ChatMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] string Content);
}
