using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services.Assistant;
using AssistantSettings = VirtoCommerce.SalesRep.Core.ModuleConstants.Settings.Assistant;
using Reasons = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant.UnavailableReasons;
using Statuses = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant.Statuses;

namespace VirtoCommerce.SalesRep.Data.Assistant.Anthropic;

// A singleton: it holds one HTTP client, and a call outlives the request that started it.
public class AnthropicAdviceProvider : ISalesRepAdviceProvider, IDisposable
{
    public const int MaxTokens = 16000;
    public const int MaxRetries = 2;

    private readonly SalesRepAssistantOptions _options;
    private readonly ISettingsManager _settingsManager;
    private readonly ILogger<AnthropicAdviceProvider> _logger;
    private readonly Lazy<AnthropicClient> _client;

    public AnthropicAdviceProvider(IOptions<SalesRepAssistantOptions> options, ISettingsManager settingsManager, ILogger<AnthropicAdviceProvider> logger)
    {
        _options = options.Value;
        _settingsManager = settingsManager;
        _logger = logger;
        _client = new Lazy<AnthropicClient>(CreateClient, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public virtual bool IsConfigured => !string.IsNullOrWhiteSpace(_options.ApiKey);

    protected TimeSpan ProviderTimeout => TimeSpan.FromSeconds(Math.Max(1, _options.ProviderTimeoutSeconds));

    public virtual async Task<SalesRepAdviceProviderResult> GetAdviceAsync(SalesRepAdviceProviderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!IsConfigured)
        {
            return CreateResult(Statuses.Unavailable, Reasons.NotConfigured);
        }

        var model = await GetModelAsync();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProviderTimeout);

        try
        {
            var message = await _client.Value.Beta.Messages.Create(BuildParameters(request, model), timeout.Token);

            return ReadMessage(message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CreateResult(Statuses.Unavailable, Reasons.Timeout, model);
        }
        catch (AnthropicBadRequestException ex)
        {
            return Failure(ex, model, "bad request");
        }
        catch (AnthropicUnauthorizedException ex)
        {
            return Failure(ex, model, "the API key was refused");
        }
        catch (AnthropicForbiddenException ex)
        {
            return Failure(ex, model, "the API key may not use this model");
        }
        catch (AnthropicNotFoundException ex)
        {
            return Failure(ex, model, "unknown model");
        }
        catch (AnthropicRateLimitException ex)
        {
            return Failure(ex, model, "rate limited");
        }
        catch (Anthropic5xxException ex)
        {
            return Failure(ex, model, "provider error");
        }
        catch (AnthropicApiException ex)
        {
            return Failure(ex, model, "API error");
        }
        catch (AnthropicIOException ex)
        {
            return Failure(ex, model, "connection failed");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Failure(ex, model, "unexpected");
        }
    }

    protected virtual Task<string> GetModelAsync()
    {
        return _settingsManager.GetValueAsync<string>(AssistantSettings.Model);
    }

    protected virtual MessageCreateParams BuildParameters(SalesRepAdviceProviderRequest request, string model)
    {
        var parameters = new MessageCreateParams
        {
            Model = model,
            MaxTokens = MaxTokens,
            System = new List<BetaTextBlockParam>
            {
                new() { Text = request.SystemPrompt, CacheControl = new BetaCacheControlEphemeral() },
            },
            Messages = [new BetaUserMessageParam { Content = request.UserPrompt }],
            OutputConfig = new BetaOutputConfig
            {
                Effort = Effort.Medium,
                Format = new BetaJsonOutputFormat { Schema = ParseSchema(request.OutputSchema) },
            },
        };

        if (_options.UseFallbackModel)
        {
            // A refused request is retried server-side on the model Anthropic recommends for that refusal category.
            parameters = parameters with
            {
                Betas = [AnthropicBeta.ServerSideFallback2026_07_01],
                Fallbacks = new Default(),
            };
        }

        return parameters;
    }

    protected virtual SalesRepAdviceProviderResult ReadMessage(BetaMessage message)
    {
        var result = CreateResult(Statuses.Ok, reason: null, message.Model);
        result.InputTokens = message.Usage?.InputTokens;
        result.OutputTokens = message.Usage?.OutputTokens;
        result.CacheReadInputTokens = message.Usage?.CacheReadInputTokens;
        result.CacheCreationInputTokens = message.Usage?.CacheCreationInputTokens;

        // Before the content: a refused or cut-off answer has none, or only part of one.
        var stopReason = message.StopReason?.Raw();
        if (stopReason == "refusal")
        {
            result.Status = Statuses.Unavailable;
            result.Reason = Reasons.Refused;
            result.Detail = $"category {message.StopDetails?.Category?.Raw() ?? "none"}";
            return result;
        }

        if (stopReason == "max_tokens")
        {
            result.Status = Statuses.Unavailable;
            result.Reason = Reasons.MaxTokens;
            return result;
        }

        var text = new StringBuilder();
        foreach (var block in message.Content)
        {
            if (block.TryPickText(out var textBlock))
            {
                text.Append(textBlock.Text);
            }
        }

        if (text.Length == 0)
        {
            result.Status = Statuses.Unavailable;
            result.Reason = Reasons.InvalidAnswer;
            result.Detail = $"no text, stop reason {stopReason}";
            return result;
        }

        result.AnswerJson = text.ToString();
        return result;
    }

    protected virtual AnthropicClient CreateClient()
    {
        return new AnthropicClient
        {
            ApiKey = _options.ApiKey,
            Timeout = ProviderTimeout,
            MaxRetries = MaxRetries,
        };
    }

    protected virtual SalesRepAdviceProviderResult Failure(Exception exception, string model, string detail)
    {
        // Type and request id only, never the message: an SDK exception message may carry the response body, which can echo the prompt.
        _logger.LogWarning("Anthropic call failed ({Detail}): {ExceptionType} {RequestId}", detail, exception.GetType().Name,
            (exception as AnthropicApiException)?.RequestID);

        return CreateResult(Statuses.Unavailable, Reasons.ProviderError, model, detail);
    }

    protected static SalesRepAdviceProviderResult CreateResult(string status, string reason, string model = null, string detail = null)
    {
        var result = AbstractTypeFactory<SalesRepAdviceProviderResult>.TryCreateInstance();
        result.Status = status;
        result.Reason = reason;
        result.Model = model;
        result.Detail = detail;
        return result;
    }

    private static Dictionary<string, JsonElement> ParseSchema(string schema)
    {
        using var document = JsonDocument.Parse(schema);

        return document.RootElement.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.Clone());
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing && _client.IsValueCreated)
        {
            (_client.Value as IDisposable)?.Dispose();
        }
    }
}
