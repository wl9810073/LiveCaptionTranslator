using System.Net;
using System.Text;
using System.Text.Json;
using LiveCaptionTranslator.Core;

namespace LiveCaptionTranslator.Tests;

public sealed class OllamaTranslatorTests
{
    [Fact]
    public async Task StreamsChunksAndAssemblesTranslation()
    {
        var ndjson = string.Join(
            "\n",
            """
            {"model":"qwen3:8b","message":{"role":"assistant","content":"你好"},"done":false}
            """,
            """
            {"model":"qwen3:8b","message":{"role":"assistant","content":"，世界。"},"done":false}
            """,
            """
            {"model":"qwen3:8b","message":{"role":"assistant","content":""},"done":true,"prompt_eval_count":115,"eval_count":5}
            """);
        var handler = new FakeHandler((_, _, _) => JsonResponse(ndjson, "application/x-ndjson"));
        using var client = new HttpClient(handler);
        using var translator = new OllamaTranslator(new OllamaTranslatorOptions(), client);
        var deltas = new List<string>();

        var result = await translator.TranslateAsync(
            "Hello, world.",
            onDelta: delta => deltas.Add(delta));

        Assert.Equal(new[] { "你好", "，世界。" }, deltas);
        Assert.Equal("你好，世界。", result.Text);
        Assert.Equal(115, result.PromptTokens);
        Assert.Equal(5, result.OutputTokens);
        Assert.True(result.TotalLatency >= TimeSpan.Zero);
        Assert.True(result.TotalLatency >= result.FirstTokenLatency);
    }

    [Fact]
    public async Task SendsSystemPromptLastContextPairsAndSamplingOptions()
    {
        string? body = null;
        Uri? uri = null;
        var handler = new FakeHandler((request, requestBody, _) =>
        {
            uri = request.RequestUri;
            body = requestBody;
            return JsonResponse(
                """{"message":{"role":"assistant","content":"译文"},"done":true,"prompt_eval_count":10,"eval_count":2}""");
        });
        using var client = new HttpClient(handler);
        var options = new OllamaTranslatorOptions
        {
            Model = "qwen3:8b",
            MaxContextPairs = 2,
            NumContext = 2048,
            MaxOutputTokens = 96,
            Temperature = 0.15,
            TopP = 0.8,
            KeepAlive = "15m",
        };
        using var translator = new OllamaTranslator(options, client);
        var context = new[]
        {
            new TranslationPair("Oldest source.", "最早译文。"),
            new TranslationPair("Second source.", "第二译文。"),
            new TranslationPair("Third source.", "第三译文。"),
        };

        await translator.TranslateAsync("Current source.", context);

        Assert.Equal("http://127.0.0.1:11434/api/chat", uri?.ToString());
        using var document = JsonDocument.Parse(body!);
        var root = document.RootElement;
        Assert.Equal("qwen3:8b", root.GetProperty("model").GetString());
        Assert.True(root.GetProperty("stream").GetBoolean());
        Assert.False(root.GetProperty("think").GetBoolean());
        Assert.Equal("15m", root.GetProperty("keep_alive").GetString());
        Assert.Equal(2048, root.GetProperty("options").GetProperty("num_ctx").GetInt32());
        Assert.Equal(96, root.GetProperty("options").GetProperty("num_predict").GetInt32());
        Assert.Equal(0.15, root.GetProperty("options").GetProperty("temperature").GetDouble(), 3);

        var messages = root.GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Contains("Do not answer questions", messages[0].GetProperty("content").GetString());
        Assert.Equal(6, messages.Length);
        Assert.Equal("Second source.", messages[1].GetProperty("content").GetString());
        Assert.Equal("第二译文。", messages[2].GetProperty("content").GetString());
        Assert.Equal("Third source.", messages[3].GetProperty("content").GetString());
        Assert.Equal("第三译文。", messages[4].GetProperty("content").GetString());
        Assert.Equal("user", messages[5].GetProperty("role").GetString());
        Assert.Equal("Current source.", messages[5].GetProperty("content").GetString());
        Assert.DoesNotContain("Oldest source.", body);
    }

    [Fact]
    public async Task IncludesSelectedSourceLanguageInLocalSystemPrompt()
    {
        string? body = null;
        var handler = new FakeHandler((_, requestBody, _) =>
        {
            body = requestBody;
            return JsonResponse(
                """{"message":{"role":"assistant","content":"你好。"},"done":true,"prompt_eval_count":10,"eval_count":2}""");
        });
        using var client = new HttpClient(handler);
        using var translator = new OllamaTranslator(new OllamaTranslatorOptions(), client);

        await translator.TranslateAsync(
            "こんにちは、みなさん。",
            sourceLanguage: SourceLanguage.Japanese);

        using var document = JsonDocument.Parse(body!);
        var systemPrompt = document.RootElement.GetProperty("messages")[0].GetProperty("content").GetString();
        Assert.Contains("Translate the Japanese subtitle", systemPrompt);

        using var checkTranslator = new OllamaTranslator(new OllamaTranslatorOptions(), client);
        await checkTranslator.TranslateAsync("Hello.", sourceLanguage: SourceLanguage.Russian);
        using var second = JsonDocument.Parse(body!);
        Assert.Contains(
            "Translate the Russian subtitle",
            second.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
    }

    [Fact]
    public async Task ReportsModelErrorFromOllama()
    {
        var handler = new FakeHandler((_, _, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent(
                    """{"error":"model 'missing:latest' not found"}""",
                    Encoding.UTF8,
                    "application/json"),
            };
            return Task.FromResult(response);
        });
        using var client = new HttpClient(handler);
        using var translator = new OllamaTranslator(
            new OllamaTranslatorOptions { Model = "missing:latest" },
            client);

        var error = await Assert.ThrowsAsync<OllamaTranslationException>(
            () => translator.TranslateAsync("Hello."));

        Assert.Contains("404", error.Message);
        Assert.Contains("missing:latest", error.Message);
    }

    [Fact]
    public async Task RejectsAnEmptyCompletedTranslation()
    {
        var handler = new FakeHandler((_, _, _) => JsonResponse(
            """{"message":{"role":"assistant","content":""},"done":true}""",
            "application/x-ndjson"));
        using var client = new HttpClient(handler);
        using var translator = new OllamaTranslator(new OllamaTranslatorOptions(), client);

        var error = await Assert.ThrowsAsync<OllamaTranslationException>(
            () => translator.TranslateAsync("Hello."));

        Assert.Contains("without returning a translation", error.Message);
    }

    [Fact]
    public async Task UnloadRequestsKeepAliveZero()
    {
        string? body = null;
        Uri? uri = null;
        var handler = new FakeHandler((request, requestBody, _) =>
        {
            uri = request.RequestUri;
            body = requestBody;
            return JsonResponse("""{"model":"qwen3:8b","done":true,"done_reason":"unload"}""");
        });
        using var client = new HttpClient(handler);
        using var translator = new OllamaTranslator(
            new OllamaTranslatorOptions { Model = "qwen3:8b" },
            client);

        await translator.UnloadAsync();

        Assert.Equal("http://127.0.0.1:11434/api/generate", uri?.ToString());
        using var document = JsonDocument.Parse(body!);
        Assert.Equal("qwen3:8b", document.RootElement.GetProperty("model").GetString());
        Assert.Equal(0, document.RootElement.GetProperty("keep_alive").GetInt32());
        Assert.False(document.RootElement.GetProperty("stream").GetBoolean());
    }

    [Fact]
    public async Task LoadPreloadsModelWithConfiguredKeepAlive()
    {
        string? body = null;
        Uri? uri = null;
        var handler = new FakeHandler((request, requestBody, _) =>
        {
            uri = request.RequestUri;
            body = requestBody;
            return JsonResponse("""{"model":"qwen3:8b","done":true,"done_reason":"load"}""");
        });
        using var client = new HttpClient(handler);
        using var translator = new OllamaTranslator(
            new OllamaTranslatorOptions { Model = "qwen3:8b", KeepAlive = "30m" },
            client);

        await translator.LoadAsync();

        Assert.Equal("http://127.0.0.1:11434/api/generate", uri?.ToString());
        using var document = JsonDocument.Parse(body!);
        Assert.Equal("qwen3:8b", document.RootElement.GetProperty("model").GetString());
        Assert.Equal("30m", document.RootElement.GetProperty("keep_alive").GetString());
        Assert.False(document.RootElement.GetProperty("stream").GetBoolean());
    }

    [Fact]
    public async Task WrapsConnectionFailureInAFriendlyError()
    {
        var handler = new FakeHandler((_, _, _) =>
            throw new HttpRequestException("connection refused"));
        using var client = new HttpClient(handler);
        using var translator = new OllamaTranslator(new OllamaTranslatorOptions(), client);

        var error = await Assert.ThrowsAsync<OllamaTranslationException>(
            () => translator.TranslateAsync("Hello."));

        Assert.Contains("Cannot connect to local Ollama", error.Message);
        Assert.IsType<HttpRequestException>(error.InnerException);
    }

    private static Task<HttpResponseMessage> JsonResponse(string body, string mediaType = "application/json")
    {
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, mediaType),
        });
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> _responder;

        public FakeHandler(Func<HttpRequestMessage, string, CancellationToken, Task<HttpResponseMessage>> responder)
        {
            _responder = responder;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            return await _responder(request, body, cancellationToken);
        }
    }
}
