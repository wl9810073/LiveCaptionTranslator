using System.Net;
using System.Text;
using System.Text.Json;
using LiveCaptionTranslator.Core;

namespace LiveCaptionTranslator.Tests;

public sealed class BilibiliTranslatorTests
{
    private const string SuccessfulResponse =
        """
        {"id":"chatcmpl-test","choices":[{"index":0,"message":{"role":"assistant","content":"大家好。"},"finish_reason":"stop"}],"usage":{"prompt_tokens":55,"completion_tokens":4,"total_tokens":59}}
        """;

    [Fact]
    public async Task SendsSourceLanguageAndContextAndParsesOnlineResponse()
    {
        string? requestBody = null;
        Uri? requestUri = null;
        var handler = new FakeHandler((request, body, _) =>
        {
            requestUri = request.RequestUri;
            requestBody = body;
            return JsonResponse(SuccessfulResponse);
        });
        using var client = new HttpClient(handler);
        using var translator = new BilibiliTranslator(new BilibiliTranslatorOptions(), client);
        var deltas = new List<string>();
        var context = new[]
        {
            new TranslationPair("前の文です。", "前一句。"),
            new TranslationPair("もう一つの文です。", "另一句。"),
        };

        var result = await translator.TranslateAsync(
            "こんにちは、みなさん。",
            context,
            delta => deltas.Add(delta),
            sourceLanguage: SourceLanguage.Japanese);

        Assert.Equal("https://index-translate.bilibili.com/v1/chat/completions", requestUri?.ToString());
        using var document = JsonDocument.Parse(requestBody!);
        var root = document.RootElement;
        Assert.Equal("Index-Translate-35B-A3B", root.GetProperty("model").GetString());
        Assert.False(root.GetProperty("stream").GetBoolean());
        var prompt = root.GetProperty("messages")[0].GetProperty("content").GetString()!;
        Assert.Equal("user", root.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.Contains("日语", prompt);
        Assert.Contains("前の文です。", prompt);
        Assert.Contains("前一句。", prompt);
        Assert.Contains("こんにちは、みなさん。", prompt);
        Assert.Equal("大家好。", result.Text);
        Assert.Equal(55, result.PromptTokens);
        Assert.Equal(4, result.OutputTokens);
        Assert.Equal(new[] { "大家好。" }, deltas);
    }

    [Fact]
    public async Task ReportsOnlineHttpErrorText()
    {
        const string errorBody = """{"error":{"message":"请求参数或格式有误，请检查输入。"},"error_request_id":"test"}""";
        var handler = new FakeHandler((_, _, _) => JsonResponse(errorBody, HttpStatusCode.BadRequest));
        using var client = new HttpClient(handler);
        using var translator = new BilibiliTranslator(new BilibiliTranslatorOptions(), client);

        var error = await Assert.ThrowsAsync<OnlineTranslationException>(
            () => translator.TranslateAsync("Hello."));

        Assert.Contains("HTTP 400", error.Message);
        Assert.Contains("请求参数或格式有误", error.Message);
    }

    [Fact]
    public async Task WrapsNetworkFailureWithAReadableMessage()
    {
        var handler = new FakeHandler((_, _, _) => throw new HttpRequestException("network down"));
        using var client = new HttpClient(handler);
        using var translator = new BilibiliTranslator(new BilibiliTranslatorOptions(), client);

        var error = await Assert.ThrowsAsync<OnlineTranslationException>(
            () => translator.TranslateAsync("Hello."));

        Assert.Contains("连不上在线翻译服务", error.Message);
        Assert.IsType<HttpRequestException>(error.InnerException);
    }

    [Fact]
    public async Task ReportsTimeoutWhenOnlineServiceNeverAnswers()
    {
        var handler = new SlowHandler();
        using var client = new HttpClient(handler);
        using var translator = new BilibiliTranslator(
            new BilibiliTranslatorOptions { RequestTimeout = TimeSpan.FromMilliseconds(50) },
            client);

        var error = await Assert.ThrowsAsync<OnlineTranslationException>(
            () => translator.TranslateAsync("Hello."));

        Assert.Contains("没有回应", error.Message);
    }

    private static Task<HttpResponseMessage> JsonResponse(
        string body,
        HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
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

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable.");
        }
    }
}
