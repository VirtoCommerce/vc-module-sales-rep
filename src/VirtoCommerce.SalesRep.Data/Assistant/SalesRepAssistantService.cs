using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services;
using VirtoCommerce.SalesRep.Core.Services.Assistant;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using AssistantConstants = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant;
using AssistantSettings = VirtoCommerce.SalesRep.Core.ModuleConstants.Settings.Assistant;

namespace VirtoCommerce.SalesRep.Data.Assistant;

public partial class SalesRepAssistantService : ISalesRepAssistantService
{
    public const string DefaultCultureName = "en-US";

    private readonly ISalesRepOrganizationAccessService _organizationAccessService;
    private readonly ISalesRepStoreAccessService _storeAccessService;
    private readonly ISalesRepSnapshotService _snapshotService;
    private readonly ISalesRepAssistantPromptSource _promptSource;
    private readonly ISalesRepAdviceProvider _provider;
    private readonly SalesRepAssistantGenerator _generator;
    private readonly IStoreService _storeService;
    private readonly ISettingsManager _settingsManager;
    private readonly ILogger<SalesRepAssistantService> _logger;

    public SalesRepAssistantService(
        ISalesRepOrganizationAccessService organizationAccessService,
        ISalesRepStoreAccessService storeAccessService,
        ISalesRepSnapshotService snapshotService,
        ISalesRepAssistantPromptSource promptSource,
        ISalesRepAdviceProvider provider,
        SalesRepAssistantGenerator generator,
        IStoreService storeService,
        ISettingsManager settingsManager,
        ILogger<SalesRepAssistantService> logger)
    {
        _organizationAccessService = organizationAccessService;
        _storeAccessService = storeAccessService;
        _snapshotService = snapshotService;
        _promptSource = promptSource;
        _provider = provider;
        _generator = generator;
        _storeService = storeService;
        _settingsManager = settingsManager;
        _logger = logger;
    }

    public virtual async Task<SalesRepAssistantAdvice> GetAdviceAsync(SalesRepAssistantRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!AssistantConstants.Goals.All.Contains(request.Goal))
        {
            throw new ArgumentException($"Unknown assistant goal '{request.Goal}'.", nameof(request));
        }

        if (string.IsNullOrEmpty(request.UserId))
        {
            return null;
        }

        var memberships = await _organizationAccessService.GetVisibleGrantingMembershipsAsync(request.UserId, request.OrganizationId);
        if (memberships.Count == 0 || !await _storeAccessService.IsAllowedAsync(request.UserId, request.StoreId))
        {
            return null;
        }

        try
        {
            return await GetAuthorizedAdviceAsync(request, memberships, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Assistant failed for goal {Goal} in store {StoreId}", request.Goal, request.StoreId);
            return Unavailable(request, AssistantConstants.ActivitySources.None, AssistantConstants.UnavailableReasons.Unexpected);
        }
    }

    protected virtual async Task<SalesRepAssistantAdvice> GetAuthorizedAdviceAsync(
        SalesRepAssistantRequest request,
        IList<OrganizationMembership> memberships,
        CancellationToken cancellationToken)
    {
        var store = await GetStoreAsync(request.StoreId);
        if (!IsEnabled(store))
        {
            return Unavailable(request, AssistantConstants.ActivitySources.None, AssistantConstants.UnavailableReasons.Disabled);
        }

        if (!_provider.IsConfigured)
        {
            return Unavailable(request, AssistantConstants.ActivitySources.None, AssistantConstants.UnavailableReasons.NotConfigured);
        }

        request = NormalizeRequest(request, memberships, store);
        var cultureName = ResolveCultureName(request.CultureName, store);
        var cacheKey = BuildCacheKey(request, cultureName, memberships);

        // Before the cache: a poll after a refresh must wait for the new answer, not return the one it replaces.
        if (_generator.TryJoin(cacheKey, out var running, out var runningSource))
        {
            return await WaitAsync(running, request, runningSource, cancellationToken);
        }

        var hasCached = _generator.TryGetCached(cacheKey, out var cached);
        var failed = _generator.IsFailureRemembered(cacheKey);

        if (!request.Refresh && hasCached)
        {
            return cached;
        }

        if (failed)
        {
            return Unavailable(request, cached?.ActivitySource ?? AssistantConstants.ActivitySources.None, AssistantConstants.UnavailableReasons.RecentFailure);
        }

        if (hasCached && IsRecent(cached))
        {
            return cached;
        }

        var dailyRequestLimit = await GetIntSettingAsync(AssistantSettings.DailyRequestLimit);
        if (!_generator.HasCallsLeft(request.UserId, dailyRequestLimit))
        {
            return CreateAdvice(AssistantConstants.Statuses.LimitReached, request.Goal, cached?.ActivitySource);
        }

        SalesRepAssistantSnapshot snapshot;
        try
        {
            snapshot = await _snapshotService.GetSnapshotAsync(CreateSnapshotCriteria(request, memberships));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Assistant snapshot failed for goal {Goal} in store {StoreId}", request.Goal, request.StoreId);
            return Unavailable(request, AssistantConstants.ActivitySources.None, AssistantConstants.UnavailableReasons.SnapshotFailed);
        }

        if (!HasDataToAnalyse(snapshot, request.Goal))
        {
            // Without the terms that failed to load, "nothing searched" would be a claim the data does not support.
            return request.Goal == AssistantConstants.Goals.SearchGaps && snapshot.SearchTermsFailed
                ? Unavailable(request, snapshot.ActivitySource, AssistantConstants.UnavailableReasons.AnalyticsFailed)
                : CreateAdvice(AssistantConstants.Statuses.NoData, request.Goal, snapshot.ActivitySource);
        }

        var systemPrompt = await _promptSource.GetPromptAsync(AssistantConstants.Prompts.System);
        var goalPrompt = await _promptSource.GetPromptAsync(AssistantConstants.Prompts.Goal(request.Goal));
        if (systemPrompt == null || goalPrompt == null)
        {
            return Unavailable(request, snapshot.ActivitySource, AssistantConstants.UnavailableReasons.PromptMissing);
        }

        var generation = AbstractTypeFactory<SalesRepAssistantGeneration>.TryCreateInstance();
        generation.CacheKey = cacheKey;
        generation.UserId = request.UserId;
        generation.Refresh = request.Refresh;
        generation.CacheExpirationMinutes = await GetIntSettingAsync(AssistantSettings.CacheExpirationMinutes);
        generation.DailyRequestLimit = dailyRequestLimit;
        generation.AnswerContext = CreateAnswerContext(request, snapshot);
        generation.ProviderRequest = CreateProviderRequest(request, systemPrompt, goalPrompt, cultureName, snapshot);

        return await WaitAsync(_generator.GetOrStart(generation), request, snapshot.ActivitySource, cancellationToken);
    }

    protected virtual bool IsRecent(SalesRepAssistantAdvice advice)
    {
        return advice.GeneratedAt != null &&
            _generator.GetUtcNow() - advice.GeneratedAt.Value < TimeSpan.FromSeconds(AssistantConstants.RefreshMinimumAgeSeconds);
    }

    // Case variants of the caller's values must land on the same cached answer and snapshot.
    protected virtual SalesRepAssistantRequest NormalizeRequest(SalesRepAssistantRequest request, IList<OrganizationMembership> memberships, Store store)
    {
        var result = AbstractTypeFactory<SalesRepAssistantRequest>.TryCreateInstance();
        result.UserId = request.UserId;
        result.MemberId = request.MemberId;
        result.StoreId = store?.Id ?? request.StoreId;
        result.Goal = request.Goal;
        result.OrganizationId = string.IsNullOrEmpty(request.OrganizationId)
            ? null
            : memberships.Select(x => x.OrganizationId).FirstOrDefault(x => x.EqualsIgnoreCase(request.OrganizationId)) ?? request.OrganizationId;
        result.CultureName = request.CultureName;
        result.CurrencyCode = request.CurrencyCode?.ToUpperInvariant();
        result.Refresh = request.Refresh;
        return result;
    }

    // Past the timeout the query answers "pending"; the call keeps running and fills the cache for the next ask.
    protected virtual async Task<SalesRepAssistantAdvice> WaitAsync(
        Task<SalesRepAssistantAdvice> generation,
        SalesRepAssistantRequest request,
        string activitySource,
        CancellationToken cancellationToken)
    {
        var timeoutSeconds = await GetIntSettingAsync(AssistantSettings.RequestTimeoutSeconds);

        using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var delay = Task.Delay(TimeSpan.FromSeconds(Math.Max(0, timeoutSeconds)), delayCancellation.Token);

        if (await Task.WhenAny(generation, delay) == generation)
        {
            await delayCancellation.CancelAsync();
            return await generation;
        }

        cancellationToken.ThrowIfCancellationRequested();

        return CreateAdvice(AssistantConstants.Statuses.Pending, request.Goal, activitySource);
    }

    protected virtual Task<int> GetIntSettingAsync(SettingDescriptor descriptor)
    {
        return _settingsManager.GetValueAsync<int>(descriptor);
    }

    protected virtual async Task<Store> GetStoreAsync(string storeId)
    {
        if (string.IsNullOrEmpty(storeId))
        {
            return null;
        }

        return (await _storeService.GetAsync([storeId], responseGroup: null, clone: false)).FirstOrDefault();
    }

    protected virtual bool IsEnabled(Store store)
    {
        return store?.Settings != null && store.Settings.GetValue<bool>(AssistantSettings.Enabled);
    }

    // The culture goes into the prompt, so only a well-formed name is taken from the caller.
    protected virtual string ResolveCultureName(string requested, Store store)
    {
        foreach (var candidate in new[] { requested, store?.DefaultLanguage })
        {
            if (!string.IsNullOrEmpty(candidate) && CultureNameRegex().IsMatch(candidate))
            {
                return candidate;
            }
        }

        return DefaultCultureName;
    }

    protected virtual string BuildCacheKey(SalesRepAssistantRequest request, string cultureName, IList<OrganizationMembership> memberships)
    {
        // The served organizations are part of the key: a changed assignment must not keep serving an answer about them.
        var organizations = string.Join(",", memberships
            .Select(x => x.OrganizationId)
            .Where(x => !string.IsNullOrEmpty(x))
            .Select(x => x.ToLowerInvariant())
            .Distinct()
            .OrderBy(x => x, StringComparer.Ordinal));
        var organizationsHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(organizations)))[..16];

        return string.Join("|", request.UserId, request.StoreId, request.Goal, request.OrganizationId ?? AssistantConstants.Scopes.Book,
            cultureName, request.CurrencyCode, organizationsHash);
    }

    protected virtual SalesRepSnapshotCriteria CreateSnapshotCriteria(SalesRepAssistantRequest request, IList<OrganizationMembership> memberships)
    {
        var result = AbstractTypeFactory<SalesRepSnapshotCriteria>.TryCreateInstance();
        result.UserId = request.UserId;
        result.MemberId = request.MemberId;
        result.StoreId = request.StoreId;
        result.CurrencyCode = request.CurrencyCode;
        result.Goal = request.Goal;
        result.OrganizationId = request.OrganizationId;
        result.Memberships = memberships;
        return result;
    }

    protected virtual SalesRepAssistantAnswerContext CreateAnswerContext(SalesRepAssistantRequest request, SalesRepAssistantSnapshot snapshot)
    {
        var result = AbstractTypeFactory<SalesRepAssistantAnswerContext>.TryCreateInstance();
        result.Goal = request.Goal;
        result.ActivitySource = snapshot.ActivitySource;
        result.CustomerOrganizationId = snapshot.Scope == AssistantConstants.Scopes.Customer ? snapshot.OrganizationIdsByRef.Values.FirstOrDefault() : null;
        result.OrganizationIdsByRef = new Dictionary<string, string>(snapshot.OrganizationIdsByRef, StringComparer.OrdinalIgnoreCase);
        return result;
    }

    protected virtual SalesRepAdviceProviderRequest CreateProviderRequest(
        SalesRepAssistantRequest request,
        string systemPrompt,
        string goalPrompt,
        string cultureName,
        SalesRepAssistantSnapshot snapshot)
    {
        var result = AbstractTypeFactory<SalesRepAdviceProviderRequest>.TryCreateInstance();
        result.Goal = request.Goal;
        result.SystemPrompt = systemPrompt;
        result.UserPrompt = BuildUserPrompt(goalPrompt, cultureName, SalesRepAssistantJson.SerializeSnapshot(snapshot));
        result.OutputSchema = SalesRepAssistantJson.CreateAnswerSchema();
        return result;
    }

    protected virtual string BuildUserPrompt(string goalPrompt, string cultureName, string snapshotJson)
    {
        return $"{goalPrompt.TrimEnd()}\n\nAnswer language: {cultureName}\n\n{snapshotJson}";
    }

    // A search-gaps answer without a single search term is always "nothing to analyse", so it is not worth a call.
    protected virtual bool HasDataToAnalyse(SalesRepAssistantSnapshot snapshot, string goal)
    {
        if (goal == AssistantConstants.Goals.SearchGaps)
        {
            return snapshot.Book?.SearchTerms.Count > 0 || snapshot.Customers.Any(x => x.SearchTerms.Count > 0);
        }

        var book = snapshot.Book;
        if (book != null && (book.OrdersYtd?.Count > 0 || book.OrdersLastYearSameDays?.Count > 0 || book.OrdersLast90d?.Count > 0 ||
            book.OpenCartUnits > 0 || book.OverdueTasks > 0 || book.SearchTerms.Count > 0))
        {
            return true;
        }

        return snapshot.Customers.Any(x =>
            x.Orders?.Count24m > 0 ||
            x.Orders?.Ytd?.Count > 0 ||
            x.Orders?.LastYearSameDays?.Count > 0 ||
            x.OpenCartUnits > 0 ||
            x.SearchTerms.Count > 0 ||
            x.ViewedProducts.Count > 0 ||
            (x.Site != null && (x.Site.VisitsLast30d > 0 || x.Site.VisitsPrev30d > 0 || x.Site.LastVisitDaysAgo != null)));
    }

    protected virtual SalesRepAssistantAdvice Unavailable(SalesRepAssistantRequest request, string activitySource, string reason)
    {
        _logger.LogInformation("Assistant answers unavailable for goal {Goal} in store {StoreId}: {Reason}", request.Goal, request.StoreId, reason);

        return CreateAdvice(AssistantConstants.Statuses.Unavailable, request.Goal, activitySource);
    }

    protected static SalesRepAssistantAdvice CreateAdvice(string status, string goal, string activitySource)
    {
        var result = AbstractTypeFactory<SalesRepAssistantAdvice>.TryCreateInstance();
        result.Status = status;
        result.Goal = goal;
        result.ActivitySource = activitySource ?? AssistantConstants.ActivitySources.None;
        return result;
    }

    [GeneratedRegex(@"^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8}){0,3}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex CultureNameRegex();
}
