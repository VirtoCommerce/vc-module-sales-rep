using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Anthropic;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Data.Assistant;
using VirtoCommerce.SalesRep.Data.Assistant.Anthropic;
using Xunit;
using Reasons = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant.UnavailableReasons;
using Statuses = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant.Statuses;

namespace VirtoCommerce.SalesRep.Tests.UnitTests.Assistant;

// The real SDK with the HTTP exchange answered in-process: what goes on the wire, and how each answer maps to a status.
[Trait("Category", "Unit")]
public class AnthropicAdviceProviderTests
{
    private const string AnswerJson = """{"summary":"s","recommendations":[],"missingData":[]}""";

    private readonly FakeHandler _handler = new();

    [Fact]
    public async Task Request_IsOneBetaMessagesCallWithCachedSystemStructuredOutputMediumEffortAndFallbacks()
    {
        _handler.Respond(HttpStatusCode.OK, Message("end_turn", AnswerJson));

        await CreateProvider().GetAdviceAsync(CreateRequest(), CancellationToken.None);

        _handler.Requests.Should().ContainSingle();
        var request = _handler.Requests[0];
        request.Method.Should().Be(HttpMethod.Post);
        request.Uri.AbsolutePath.Should().Be("/v1/messages");
        request.Headers.Should().Contain(x => x.Key == "anthropic-beta" && x.Value.Contains("server-side-fallback-2026-07-01"));
        request.Headers.Should().Contain(x => (x.Key == "x-api-key" && x.Value == "test-key") || (x.Key == "authorization" && x.Value == "Bearer test-key"));

        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        root.GetProperty("model").GetString().Should().Be("claude-opus-5-5");
        root.GetProperty("max_tokens").GetInt32().Should().Be(16000);
        (root.TryGetProperty("stream", out var stream) && stream.GetBoolean()).Should().BeFalse("the call is not streamed");
        root.GetProperty("fallbacks").GetString().Should().Be("default");
        root.TryGetProperty("thinking", out _).Should().BeFalse("Opus 5.5 thinks adaptively; effort is the control");

        var system = root.GetProperty("system");
        system.GetArrayLength().Should().Be(1);
        system[0].GetProperty("text").GetString().Should().Be("SYSTEM PROMPT");
        system[0].GetProperty("cache_control").GetProperty("type").GetString().Should().Be("ephemeral");

        var messages = root.GetProperty("messages");
        messages.GetArrayLength().Should().Be(1);
        messages[0].GetProperty("role").GetString().Should().Be("user");
        messages[0].GetProperty("content").ToString().Should().Contain("USER PROMPT");

        var outputConfig = root.GetProperty("output_config");
        outputConfig.GetProperty("effort").GetString().Should().Be("medium");
        outputConfig.GetProperty("format").GetProperty("type").GetString().Should().Be("json_schema");
        outputConfig.GetProperty("format").GetProperty("schema").GetProperty("required").EnumerateArray().Select(x => x.GetString())
            .Should().Equal("summary", "recommendations", "missingData");
    }

    [Fact]
    public async Task WithoutTheFallbackModel_NeitherTheBetaFlagNorTheParameterIsSent_AndStructuredOutputStays()
    {
        _handler.Respond(HttpStatusCode.OK, Message("end_turn", AnswerJson));

        var result = await CreateProvider(useFallbackModel: false).GetAdviceAsync(CreateRequest(), CancellationToken.None);

        result.Status.Should().Be(Statuses.Ok);
        var request = _handler.Requests.Single();
        request.Headers.Should().NotContain(x => x.Key == "anthropic-beta" && x.Value.Contains("server-side-fallback"));
        using var body = JsonDocument.Parse(request.Body);
        body.RootElement.TryGetProperty("fallbacks", out _).Should().BeFalse();
        body.RootElement.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString().Should().Be("json_schema");
        body.RootElement.GetProperty("output_config").GetProperty("effort").GetString().Should().Be("medium");
    }

    [Fact]
    public async Task EndTurn_ReturnsTheAnswerTextAndUsage()
    {
        _handler.Respond(HttpStatusCode.OK, Message("end_turn", AnswerJson));

        var result = await CreateProvider().GetAdviceAsync(CreateRequest(), CancellationToken.None);

        result.Status.Should().Be(Statuses.Ok);
        result.AnswerJson.Should().Be(AnswerJson);
        result.InputTokens.Should().Be(10);
        result.OutputTokens.Should().Be(20);
        result.CacheReadInputTokens.Should().Be(5);
        result.Model.Should().Be("claude-opus-5-5");
    }

    [Theory]
    [InlineData("refusal", Reasons.Refused)]
    [InlineData("max_tokens", Reasons.MaxTokens)]
    public async Task StopReason_IsCheckedBeforeTheContent(string stopReason, string reason)
    {
        _handler.Respond(HttpStatusCode.OK, Message(stopReason, """{"summary":"partial"""));

        var result = await CreateProvider().GetAdviceAsync(CreateRequest(), CancellationToken.None);

        result.Status.Should().Be(Statuses.Unavailable);
        result.Reason.Should().Be(reason);
        result.AnswerJson.Should().BeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "invalid_request_error")]
    [InlineData(HttpStatusCode.Unauthorized, "authentication_error")]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limit_error")]
    [InlineData(HttpStatusCode.InternalServerError, "api_error")]
    public async Task ErrorResponses_AreUnavailable_NeverThrown(HttpStatusCode status, string errorType)
    {
        _handler.Respond(status, JsonSerializer.Serialize(new { type = "error", error = new { type = errorType, message = "nope" } }));

        var result = await CreateProvider().GetAdviceAsync(CreateRequest(), CancellationToken.None);

        result.Status.Should().Be(Statuses.Unavailable);
        result.Reason.Should().Be(Reasons.ProviderError);
    }

    [Fact]
    public async Task SlowProvider_TimesOut()
    {
        _handler.Hang = true;

        var result = await CreateProvider(timeoutSeconds: 1).GetAdviceAsync(CreateRequest(), CancellationToken.None);

        result.Status.Should().Be(Statuses.Unavailable);
        result.Reason.Should().Be(Reasons.Timeout);
    }

    [Fact]
    public async Task WithoutAnApiKey_IsNotConfigured_AndMakesNoCall()
    {
        var provider = new AnthropicAdviceProvider(Options.Create(new SalesRepAssistantOptions()), settingsManager: null, NullLogger<AnthropicAdviceProvider>.Instance);

        provider.IsConfigured.Should().BeFalse();
        var result = await provider.GetAdviceAsync(CreateRequest(), CancellationToken.None);

        result.Status.Should().Be(Statuses.Unavailable);
        result.Reason.Should().Be(Reasons.NotConfigured);
    }

    private TestProvider CreateProvider(int timeoutSeconds = 30, bool useFallbackModel = true)
    {
        return new TestProvider(_handler, new SalesRepAssistantOptions { ApiKey = "test-key", ProviderTimeoutSeconds = timeoutSeconds, UseFallbackModel = useFallbackModel });
    }

    private static SalesRepAdviceProviderRequest CreateRequest() => new()
    {
        Goal = "repeat-orders",
        SystemPrompt = "SYSTEM PROMPT",
        UserPrompt = "USER PROMPT",
        OutputSchema = SalesRepAssistantJson.CreateAnswerSchema(),
    };

    private static string Message(string stopReason, string text)
    {
        return JsonSerializer.Serialize(new
        {
            id = "msg_1",
            type = "message",
            role = "assistant",
            model = "claude-opus-5-5",
            content = new[] { new { type = "text", text } },
            stop_reason = stopReason,
            stop_sequence = (string)null,
            usage = new { input_tokens = 10, output_tokens = 20, cache_read_input_tokens = 5, cache_creation_input_tokens = 0 },
        });
    }

    private sealed class TestProvider(FakeHandler handler, SalesRepAssistantOptions options)
        : AnthropicAdviceProvider(Options.Create(options), settingsManager: null, NullLogger<AnthropicAdviceProvider>.Instance)
    {
        protected override Task<string> GetModelAsync() => Task.FromResult("claude-opus-5-5");

        // The SDK's own HTTP seam: every request is answered by the fake handler, so nothing reaches the network.
        protected override AnthropicClient CreateClient() => new()
        {
            ApiKey = options.ApiKey,
            HttpClient = new HttpClient(handler),
            MaxRetries = 0,
            Timeout = ProviderTimeout,
        };
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private HttpStatusCode _status = HttpStatusCode.OK;
        private string _body = "{}";

        public bool Hang { get; set; }

        public List<CapturedRequest> Requests { get; } = [];

        public void Respond(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
                .Select(x => new KeyValuePair<string, string>(x.Key.ToLowerInvariant(), string.Join(",", x.Value)))
                .ToList();
            var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new CapturedRequest(request.Method, request.RequestUri, headers, body));

            if (Hang)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, Encoding.UTF8, "application/json"),
                RequestMessage = request,
            };
        }
    }

    private sealed record CapturedRequest(HttpMethod Method, Uri Uri, List<KeyValuePair<string, string>> Headers, string Body);
}
