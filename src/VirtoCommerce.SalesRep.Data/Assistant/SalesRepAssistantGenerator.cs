using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using VirtoCommerce.Platform.Core.Caching;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services.Assistant;
using AssistantConstants = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant;

namespace VirtoCommerce.SalesRep.Data.Assistant;

// Singleton dependencies only: a call keeps running after its request answered "pending". State is per instance.
public partial class SalesRepAssistantGenerator
{
    public const int MaxLoggedRules = 10;

    private readonly ConcurrentDictionary<string, Lazy<InFlightGeneration>> _inFlight = new(StringComparer.Ordinal);
    // Not in the platform cache: its entry options (or caching turned off) must never lift the limit.
    private readonly ConcurrentDictionary<(string UserId, DateTime Day), DailyCounter> _dailyCounters = new();
    private readonly ISalesRepAdviceProvider _provider;
    private readonly SalesRepAssistantAnswerValidator _validator;
    private readonly IPlatformMemoryCache _platformMemoryCache;
    private readonly ILogger<SalesRepAssistantGenerator> _logger;

    public SalesRepAssistantGenerator(
        ISalesRepAdviceProvider provider,
        SalesRepAssistantAnswerValidator validator,
        IPlatformMemoryCache platformMemoryCache,
        ILogger<SalesRepAssistantGenerator> logger)
    {
        _provider = provider;
        _validator = validator;
        _platformMemoryCache = platformMemoryCache;
        _logger = logger;
    }

    public virtual DateTime GetUtcNow()
    {
        return DateTime.UtcNow;
    }

    /// <summary>A kept answer, marked as cached.</summary>
    public virtual bool TryGetCached(string cacheKey, out SalesRepAssistantAdvice advice)
    {
        advice = null;

        if (!_platformMemoryCache.TryGetValue(CreateAdviceKey(cacheKey), out var value) || value is not SalesRepAssistantAdvice cached)
        {
            return false;
        }

        advice = CopyAsCached(cached);
        return true;
    }

    /// <summary>Whether a call for this key failed within the last minute.</summary>
    public virtual bool IsFailureRemembered(string cacheKey)
    {
        return _platformMemoryCache.TryGetValue(CreateFailureKey(cacheKey), out _);
    }

    public virtual bool TryJoin(string cacheKey, out Task<SalesRepAssistantAdvice> generation, out string activitySource)
    {
        generation = null;
        activitySource = null;

        if (!_inFlight.TryGetValue(cacheKey, out var entry))
        {
            return false;
        }

        generation = entry.Value.Task;
        activitySource = entry.Value.ActivitySource;
        return true;
    }

    /// <summary>Read only: whether the rep may still cause a model call today.</summary>
    public virtual bool HasCallsLeft(string userId, int dailyRequestLimit)
    {
        var used = _dailyCounters.TryGetValue((userId, GetUtcNow().Date), out var counter) ? counter.Count : 0;
        return used < dailyRequestLimit;
    }

    /// <summary>Starts the call, or joins the one already running for the same key.</summary>
    public virtual Task<SalesRepAssistantAdvice> GetOrStart(SalesRepAssistantGeneration generation)
    {
        ArgumentNullException.ThrowIfNull(generation);

        Lazy<InFlightGeneration> created = null;
        created = new Lazy<InFlightGeneration>(
            () => new InFlightGeneration(RunAsync(generation, created), generation.AnswerContext.ActivitySource),
            LazyThreadSafetyMode.ExecutionAndPublication);

        return _inFlight.GetOrAdd(generation.CacheKey, created).Value.Task;
    }

    private async Task<SalesRepAssistantAdvice> RunAsync(SalesRepAssistantGeneration generation, Lazy<InFlightGeneration> entry)
    {
        try
        {
            Task<SalesRepAssistantAdvice> call;

            // Detached from the request's ExecutionContext; only the registry cleanup below runs on the caller's side.
            if (ExecutionContext.IsFlowSuppressed())
            {
                call = Task.Run(() => GenerateAsync(generation));
            }
            else
            {
                using (ExecutionContext.SuppressFlow())
                {
                    call = Task.Run(() => GenerateAsync(generation));
                }
            }

            return await call;
        }
        finally
        {
            _inFlight.TryRemove(new(generation.CacheKey, entry));
        }
    }

    protected virtual async Task<SalesRepAssistantAdvice> GenerateAsync(SalesRepAssistantGeneration generation)
    {
        var context = generation.AnswerContext;

        try
        {
            // A call that finished between the caller's cache check and this start has already answered.
            if (!generation.Refresh && TryGetCached(generation.CacheKey, out var cached))
            {
                return cached;
            }

            if (!TryReserveCall(generation.UserId, generation.DailyRequestLimit))
            {
                _logger.LogInformation("Assistant daily limit reached for user {UserId}", generation.UserId);
                return CreateAdvice(AssistantConstants.Statuses.LimitReached, context);
            }

            var stopwatch = Stopwatch.StartNew();
            var result = await _provider.GetAdviceAsync(generation.ProviderRequest, CancellationToken.None);
            stopwatch.Stop();

            _logger.LogInformation(
                "Assistant call for goal {Goal}: {Status} {Reason} in {DurationMs} ms, model {Model}, tokens in {InputTokens} out {OutputTokens} cache read {CacheReadInputTokens} cache write {CacheCreationInputTokens}",
                context.Goal, result.Status, result.Reason, stopwatch.ElapsedMilliseconds, result.Model,
                result.InputTokens, result.OutputTokens, result.CacheReadInputTokens, result.CacheCreationInputTokens);

            if (result.Status != AssistantConstants.Statuses.Ok)
            {
                return Fail(generation, result.Reason ?? AssistantConstants.UnavailableReasons.ProviderError, result.Detail);
            }

            context.GeneratedAt = GetUtcNow();
            var advice = _validator.Validate(context, result.AnswerJson, out var reason, out var rules);
            if (advice == null)
            {
                return Fail(generation, reason, detail: null);
            }

            _logger.LogInformation("Assistant answer for goal {Goal} used rules {Rules}", context.Goal, string.Join(",", SelectLoggableRules(rules)));

            SetCached(CreateAdviceKey(generation.CacheKey), advice, TimeSpan.FromMinutes(Math.Max(0, generation.CacheExpirationMinutes)));
            _platformMemoryCache.Remove(CreateFailureKey(generation.CacheKey));
            return advice;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Assistant generation failed for goal {Goal}", context.Goal);
            return Fail(generation, AssistantConstants.UnavailableReasons.ProviderError, detail: null);
        }
    }

    // Under its own key, so a failed refresh never replaces a good answer that is still kept.
    protected virtual SalesRepAssistantAdvice Fail(SalesRepAssistantGeneration generation, string reason, string detail)
    {
        _logger.LogWarning("Assistant is unavailable for goal {Goal}: {Reason} {Detail}", generation.AnswerContext.Goal, reason, detail);

        SetCached(CreateFailureKey(generation.CacheKey), reason ?? AssistantConstants.UnavailableReasons.ProviderError, TimeSpan.FromSeconds(AssistantConstants.FailureMemorySeconds));
        return CreateAdvice(AssistantConstants.Statuses.Unavailable, generation.AnswerContext);
    }

    /// <summary>Counts a model call against the rep's limit for the UTC day; false when none is left.</summary>
    protected virtual bool TryReserveCall(string userId, int dailyRequestLimit)
    {
        var today = GetUtcNow().Date;

        foreach (var stale in _dailyCounters.Keys.Where(x => x.Day < today).ToList())
        {
            _dailyCounters.TryRemove(stale, out _);
        }

        return _dailyCounters.GetOrAdd((userId, today), _ => new DailyCounter()).TryIncrement(dailyRequestLimit);
    }

    // The ids come from the model: only the documented shape, a few of them, reach the log.
    protected virtual IList<string> SelectLoggableRules(IList<string> rules)
    {
        return (rules ?? [])
            .Where(x => x != null && x.Length <= 16 && RuleIdRegex().IsMatch(x))
            .Take(MaxLoggedRules)
            .ToList();
    }

    protected virtual void SetCached(string key, object value, TimeSpan expiration)
    {
        if (expiration <= TimeSpan.Zero)
        {
            return;
        }

        _platformMemoryCache.Set(key, value, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = expiration });
    }

    protected virtual string CreateAdviceKey(string cacheKey)
    {
        return CacheKey.With(GetType(), "Advice", cacheKey);
    }

    protected virtual string CreateFailureKey(string cacheKey)
    {
        return CacheKey.With(GetType(), "Failure", cacheKey);
    }

    public static SalesRepAssistantAdvice CreateAdvice(string status, SalesRepAssistantAnswerContext context)
    {
        var result = AbstractTypeFactory<SalesRepAssistantAdvice>.TryCreateInstance();
        result.Status = status;
        result.Goal = context.Goal;
        result.ActivitySource = context.ActivitySource;
        return result;
    }

    protected static SalesRepAssistantAdvice CopyAsCached(SalesRepAssistantAdvice advice)
    {
        var result = AbstractTypeFactory<SalesRepAssistantAdvice>.TryCreateInstance();
        result.Status = advice.Status;
        result.Goal = advice.Goal;
        result.GeneratedAt = advice.GeneratedAt;
        result.IsCached = true;
        result.ActivitySource = advice.ActivitySource;
        result.Summary = advice.Summary;
        result.Recommendations = advice.Recommendations;
        result.MissingData = advice.MissingData;
        return result;
    }

    [GeneratedRegex(@"^R\d+(\.\d+)*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex RuleIdRegex();

    private sealed record InFlightGeneration(Task<SalesRepAssistantAdvice> Task, string ActivitySource);

    private sealed class DailyCounter
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public bool TryIncrement(int limit)
        {
            while (true)
            {
                var current = Volatile.Read(ref _count);
                if (current >= limit)
                {
                    return false;
                }

                if (Interlocked.CompareExchange(ref _count, current + 1, current) == current)
                {
                    return true;
                }
            }
        }
    }
}
