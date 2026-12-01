using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VirtoCommerce.AnalyticsModule.Core.Models;
using VirtoCommerce.AnalyticsModule.Core.Services;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.SalesRep.Core;
using VirtoCommerce.SalesRep.Core.Extensions;
using VirtoCommerce.SalesRep.Core.Models;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services;
using VirtoCommerce.SalesRep.Core.Services.Assistant;
using ActivitySources = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant.ActivitySources;
using PlatformEventNames = VirtoCommerce.SalesRep.Core.ModuleConstants.Analytics.PlatformEventNames;

namespace VirtoCommerce.SalesRep.Data.Assistant;

public class SalesRepSiteSignalsReader : ISalesRepSiteSignalsReader
{
    public const int SiteWindowDays = 30;

    private readonly ISalesRepPlatformAnalytics _platformAnalytics;
    private readonly ILogger<SalesRepSiteSignalsReader> _logger;

    public SalesRepSiteSignalsReader(ISalesRepPlatformAnalytics platformAnalytics, ILogger<SalesRepSiteSignalsReader> logger)
    {
        _platformAnalytics = platformAnalytics;
        _logger = logger;
    }

    public virtual async Task<string> GetActivitySourceAsync(string storeId)
    {
        return await _platformAnalytics.GetSearchServiceAsync(storeId) == null ? ActivitySources.None : ActivitySources.Platform;
    }

    public virtual async Task<SalesRepSiteSignalsResult> ReadAsync(SalesRepSiteSignalsCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var result = AbstractTypeFactory<SalesRepSiteSignalsResult>.TryCreateInstance();
        result.ActivitySource = ActivitySources.None;

        var searchService = await _platformAnalytics.GetSearchServiceAsync(criteria.StoreId);
        if (searchService == null)
        {
            return result;
        }

        result.ActivitySource = ActivitySources.Platform;

        var organizationIds = (criteria.OrganizationIds ?? []).ToList();
        var bookOrganizationIds = (criteria.BookOrganizationIds ?? []).ToList();
        var allOrganizationIds = bookOrganizationIds.Union(organizationIds, StringComparer.OrdinalIgnoreCase).ToList();
        if (allOrganizationIds.Count == 0)
        {
            return result;
        }

        AnalyticsEventSearchCriteria scope;
        try
        {
            // Once per snapshot: each read would otherwise look the reps of its organizations up again.
            scope = await _platformAnalytics.CreateCriteriaAsync(criteria.StoreId, allOrganizationIds, PlatformEventNames.SessionStart, from: null, to: null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Assistant site signals are unavailable for store {StoreId}", criteria.StoreId);
            result.FailedOrganizationIds = organizationIds;
            result.BookSearchTermsFailed = bookOrganizationIds.Count > 0;
            return result;
        }

        if (bookOrganizationIds.Count > 0 && criteria.BookSearchTermsTake > 0)
        {
            try
            {
                var terms = await searchService.GetSubjectSummariesAsync(
                    CreateCriteria(scope, bookOrganizationIds, [PlatformEventNames.Search], WindowStart(criteria.Now, ModuleConstants.Assistant.ActivityWindowDays), criteria.Now, withSubjectOnly: true),
                    AnalyticsSummarySort.Count, criteria.BookSearchTermsTake);
                result.BookSearchTerms = terms.Select(ToSearchTerm).ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Assistant book search terms are unavailable for store {StoreId}", criteria.StoreId);
                result.BookSearchTermsFailed = true;
            }
        }

        foreach (var organizationId in organizationIds)
        {
            try
            {
                result.ByOrganization[organizationId] = await ReadOrganizationAsync(searchService, scope, organizationId, criteria);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Assistant site signals are unavailable for organization {OrganizationId} in store {StoreId}",
                    organizationId, criteria.StoreId);
                result.FailedOrganizationIds.Add(organizationId);
            }
        }

        return result;
    }

    protected virtual async Task<SalesRepSiteSignals> ReadOrganizationAsync(
        IAnalyticsEventSearchService searchService,
        AnalyticsEventSearchCriteria scope,
        string organizationId,
        SalesRepSiteSignalsCriteria criteria)
    {
        var now = criteria.Now;
        var siteFrom = WindowStart(now, SiteWindowDays);
        var previousFrom = siteFrom.AddDays(-SiteWindowDays);
        var insightsFrom = WindowStart(now, ModuleConstants.Assistant.ActivityWindowDays);

        var recent = await searchService.GetNameCountsAsync(
            CreateCriteria(scope, [organizationId], [PlatformEventNames.SessionStart, PlatformEventNames.Search, PlatformEventNames.ViewItem], siteFrom, now));
        var recentVisits = Find(recent, PlatformEventNames.SessionStart);

        // The windows meet at one instant, which both would count; a millisecond is the precision every provider keeps.
        var previous = await searchService.GetNameCountsAsync(
            CreateCriteria(scope, [organizationId], [PlatformEventNames.SessionStart], previousFrom, siteFrom.AddMilliseconds(-1)));
        var previousVisits = Find(previous, PlatformEventNames.SessionStart);

        var result = AbstractTypeFactory<SalesRepSiteSignals>.TryCreateInstance();
        result.VisitsLast30d = recentVisits?.Count ?? 0;
        result.VisitsPrev30d = previousVisits?.Count ?? 0;
        result.SearchesLast30d = Find(recent, PlatformEventNames.Search)?.Count ?? 0;
        result.ProductViewsLast30d = Find(recent, PlatformEventNames.ViewItem)?.Count ?? 0;
        result.LastVisit = await GetLastVisitAsync(searchService, scope, organizationId, recentVisits, previousVisits, previousFrom);

        if (criteria.SearchTermsTake > 0)
        {
            var terms = await searchService.GetSubjectSummariesAsync(
                CreateCriteria(scope, [organizationId], [PlatformEventNames.Search], insightsFrom, now, withSubjectOnly: true),
                AnalyticsSummarySort.Count, criteria.SearchTermsTake);
            result.SearchTerms = terms.Select(ToSearchTerm).ToList();
        }

        if (criteria.ViewedProductsTake > 0)
        {
            var products = await searchService.GetSubjectSummariesAsync(
                CreateCriteria(scope, [organizationId], [PlatformEventNames.ViewItem], insightsFrom, now, withSubjectOnly: true),
                AnalyticsSummarySort.Count, criteria.ViewedProductsTake);
            result.ViewedProducts = products.Select(ToBrowsedProduct).ToList();
        }

        return result;
    }

    // The two windows answer it for an active customer; only a customer quiet for both costs one more read.
    protected virtual async Task<DateTime?> GetLastVisitAsync(
        IAnalyticsEventSearchService searchService,
        AnalyticsEventSearchCriteria scope,
        string organizationId,
        AnalyticsNameCount recentVisits,
        AnalyticsNameCount previousVisits,
        DateTime previousFrom)
    {
        if (recentVisits is { Count: > 0 })
        {
            return recentVisits.LastOccurredAt;
        }

        if (previousVisits is { Count: > 0 })
        {
            return previousVisits.LastOccurredAt;
        }

        var older = await searchService.GetNameCountsAsync(
            CreateCriteria(scope, [organizationId], [PlatformEventNames.SessionStart], from: null, previousFrom.AddMilliseconds(-1)));
        var olderVisits = Find(older, PlatformEventNames.SessionStart);

        return olderVisits is { Count: > 0 } ? olderVisits.LastOccurredAt : null;
    }

    protected virtual AnalyticsEventSearchCriteria CreateCriteria(
        AnalyticsEventSearchCriteria scope,
        IList<string> organizationIds,
        IList<string> eventNames,
        DateTime? from,
        DateTime? to,
        bool withSubjectOnly = false)
    {
        var result = AbstractTypeFactory<AnalyticsEventSearchCriteria>.TryCreateInstance();
        result.StoreId = scope.StoreId;
        result.OrganizationIds = organizationIds.ToList();
        result.SessionKinds = scope.SessionKinds.ToList();
        result.ExcludedUserIds = scope.ExcludedUserIds.ToList();
        result.Names = eventNames.ToList();
        result.WithSubjectOnly = withSubjectOnly;
        result.From = from;
        result.To = to;
        return result;
    }

    protected virtual SalesRepSearchTerm ToSearchTerm(AnalyticsSubjectSummary summary)
    {
        var result = AbstractTypeFactory<SalesRepSearchTerm>.TryCreateInstance();
        result.Term = summary.Subject;
        result.Count = summary.Count;
        result.LastSearchedDate = summary.LastOccurredAt;
        result.MinResults = summary.GetMinResults();
        return result;
    }

    protected virtual SalesRepBrowsedProduct ToBrowsedProduct(AnalyticsSubjectSummary summary)
    {
        var result = AbstractTypeFactory<SalesRepBrowsedProduct>.TryCreateInstance();
        result.Code = summary.Subject;
        result.ViewCount = summary.Count;
        result.LastViewedDate = summary.LastOccurredAt;
        return result;
    }

    // "The last N days" is today and the N - 1 days before it, in UTC.
    public static DateTime WindowStart(DateTime now, int days)
    {
        return DateTime.SpecifyKind(now.Date, DateTimeKind.Utc).AddDays(-(days - 1));
    }

    private static AnalyticsNameCount Find(IList<AnalyticsNameCount> counts, string eventName)
    {
        return counts?.FirstOrDefault(x => x.Name.EqualsIgnoreCase(eventName));
    }
}
