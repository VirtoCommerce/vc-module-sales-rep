using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.CustomerModule.Core.Model;
using VirtoCommerce.Platform.Caching;
using VirtoCommerce.Platform.Core.Caching;
using VirtoCommerce.Platform.Core.Modularity;
using VirtoCommerce.SalesRep.Core;
using VirtoCommerce.SalesRep.Core.Models;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services;
using VirtoCommerce.SalesRep.Core.Services.Assistant;
using VirtoCommerce.SalesRep.Core.Services.Statistics;

namespace VirtoCommerce.SalesRep.Tests.UnitTests.Assistant;

internal static class AssistantTestFakes
{
    public static IPlatformMemoryCache CreateMemoryCache(bool cacheEnabled = true) => new PlatformMemoryCache(
        new MemoryCache(Options.Create(new MemoryCacheOptions())),
        Options.Create(new CachingOptions { CacheEnabled = cacheEnabled }),
        NullLogger<PlatformMemoryCache>.Instance);

    public static OrganizationMembership Membership(string organizationId, DateTime createdDate, string userId = "rep-1") => new()
    {
        OrganizationId = organizationId,
        UserId = userId,
        CreatedDate = createdDate,
    };
}

internal sealed class StubOptionalDependency<T>(T value) : IOptionalDependency<T>
    where T : class
{
    public bool HasValue => value != null;

    public T Value => value;
}

internal sealed class FakeCurrencyService : ICurrencyService
{
    public IList<Currency> Currencies { get; } =
    [
        new Currency { Code = "USD", Name = "US Dollar", Symbol = "$", ExchangeRate = 1m, IsPrimary = true },
        new Currency { Code = "EUR", Name = "Euro", Symbol = "E", ExchangeRate = 1.25m },
    ];

    public Task<IEnumerable<Currency>> GetAllCurrenciesAsync() => Task.FromResult<IEnumerable<Currency>>(Currencies);

    public Task SaveChangesAsync(Currency[] currencies) => Task.CompletedTask;

    public Task DeleteCurrenciesAsync(string[] codes) => Task.CompletedTask;
}

// Orders as rows, aggregated the way the real statistics do: by period, by organization, in USD.
internal sealed class FakeOrderStore : ICustomerOrderStatisticsService, ISalesRepOrderHistoryService
{
    public List<SalesRepOrderHistoryEntry> Orders { get; } = [];

    public int HistoryReads { get; private set; }

    public void Add(string organizationId, DateTime createdDate, decimal total, string currency = "USD")
    {
        Orders.Add(new SalesRepOrderHistoryEntry { OrganizationId = organizationId, CreatedDate = createdDate, Total = total, Currency = currency });
    }

    public Task<CustomerOrderStatisticsPeriod> GetStatisticsAsync(CustomerOrderStatisticsCriteria criteria)
    {
        return Task.FromResult(ToPeriod(Filter(criteria.OrganizationIds, criteria.FromDate, criteria.ToDate)));
    }

    public Task<IDictionary<string, CustomerOrderStatisticsPeriod>> GetStatisticsByOrganizationAsync(CustomerOrderStatisticsCriteria criteria)
    {
        IDictionary<string, CustomerOrderStatisticsPeriod> result = Filter(criteria.OrganizationIds, criteria.FromDate, criteria.ToDate)
            .GroupBy(x => x.OrganizationId)
            .ToDictionary(g => g.Key, g => ToPeriod(g.ToList()), StringComparer.OrdinalIgnoreCase);
        return Task.FromResult(result);
    }

    public Task<IList<SalesRepOrderHistoryEntry>> GetOrderHistoryAsync(SalesRepScopeCriteria criteria)
    {
        HistoryReads++;
        IList<SalesRepOrderHistoryEntry> result = Orders
            .Where(x => criteria.OrganizationIds.Contains(x.OrganizationId))
            .Where(x => (criteria.FromDate == null || x.CreatedDate >= criteria.FromDate) && (criteria.ToDate == null || x.CreatedDate <= criteria.ToDate))
            .ToList();
        return Task.FromResult(result);
    }

    private List<SalesRepOrderHistoryEntry> Filter(IList<string> organizationIds, DateTime? from, DateTime? to)
    {
        return Orders
            .Where(x => x.Currency == "USD" && organizationIds.Contains(x.OrganizationId))
            .Where(x => (from == null || x.CreatedDate >= from) && (to == null || x.CreatedDate <= to))
            .ToList();
    }

    private static CustomerOrderStatisticsPeriod ToPeriod(IList<SalesRepOrderHistoryEntry> orders) => new()
    {
        Count = orders.Count,
        Total = orders.Sum(x => x.Total),
        Average = orders.Count == 0 ? 0m : Math.Round(orders.Sum(x => x.Total) / orders.Count, 2),
        CurrencyCode = "USD",
    };
}

internal sealed class FakeCustomerCountsService : ISalesRepCustomerCountsService
{
    public Task<SalesRepCustomerCountsPeriod> GetCountsAsync(SalesRepCustomerCountsCriteria criteria) =>
        Task.FromResult(new SalesRepCustomerCountsPeriod { OrderingCustomers = 1 });
}

internal sealed class FakeCartStatisticsService : ICustomerCartStatisticsService
{
    public Dictionary<string, int> UnitsByOrganization { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int Reads { get; private set; }

    public Task<CustomerCartStatisticsPeriod> GetStatisticsAsync(CustomerCartStatisticsCriteria criteria)
    {
        Reads++;
        var units = criteria.OrganizationIds.Sum(x => UnitsByOrganization.GetValueOrDefault(x));
        return Task.FromResult(new CustomerCartStatisticsPeriod { SelectedItemQuantity = units });
    }
}

internal sealed class FakeSiteSignalsReader : ISalesRepSiteSignalsReader
{
    public string ActivitySource { get; set; } = ModuleConstants.Assistant.ActivitySources.Platform;

    public Dictionary<string, SalesRepSiteSignals> Signals { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Failing { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<SalesRepSearchTerm> BookSearchTerms { get; } = [];

    public bool BookSearchTermsFail { get; set; }

    public SalesRepSiteSignalsCriteria LastCriteria { get; private set; }

    public Task<string> GetActivitySourceAsync(string storeId) => Task.FromResult(ActivitySource);

    public Task<SalesRepSiteSignalsResult> ReadAsync(SalesRepSiteSignalsCriteria criteria)
    {
        LastCriteria = criteria;
        var result = new SalesRepSiteSignalsResult { ActivitySource = ActivitySource };
        if (ActivitySource != ModuleConstants.Assistant.ActivitySources.Platform)
        {
            return Task.FromResult(result);
        }

        result.BookSearchTerms = criteria.BookOrganizationIds.Count > 0 && !BookSearchTermsFail ? BookSearchTerms : [];
        result.BookSearchTermsFailed = criteria.BookOrganizationIds.Count > 0 && BookSearchTermsFail;
        foreach (var organizationId in criteria.OrganizationIds)
        {
            if (Failing.Contains(organizationId))
            {
                result.FailedOrganizationIds.Add(organizationId);
            }
            else
            {
                result.ByOrganization[organizationId] = Signals.GetValueOrDefault(organizationId) ?? new SalesRepSiteSignals();
            }
        }

        return Task.FromResult(result);
    }
}

// The generator on a clock the test moves: refresh age, the UTC day of the limit.
internal sealed class TestGenerator(ISalesRepAdviceProvider provider, IPlatformMemoryCache cache)
    : VirtoCommerce.SalesRep.Data.Assistant.SalesRepAssistantGenerator(provider, new VirtoCommerce.SalesRep.Data.Assistant.SalesRepAssistantAnswerValidator(), cache, NullLogger<VirtoCommerce.SalesRep.Data.Assistant.SalesRepAssistantGenerator>.Instance)
{
    public DateTime Now { get; set; } = DateTime.UtcNow;

    public override DateTime GetUtcNow() => Now;
}

internal sealed class FakeProductNameResolver : ISalesRepProductNameResolver
{
    public Dictionary<string, string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<IList<string>> Lookups { get; } = [];

    public bool Fail { get; set; }

    public Task<IDictionary<string, string>> GetProductNamesAsync(string storeId, IList<string> productCodes)
    {
        Lookups.Add(productCodes);
        if (Fail)
        {
            throw new InvalidOperationException("catalog down");
        }

        IDictionary<string, string> result = productCodes.Where(Names.ContainsKey).ToDictionary(x => x, x => Names[x]);
        return Task.FromResult(result);
    }
}

internal sealed class FakeOrganizationAccessService : ISalesRepOrganizationAccessService
{
    public List<OrganizationMembership> Memberships { get; } = [];

    public Task<IList<OrganizationMembership>> GetGrantingMembershipsAsync(IList<string> userIds = null, IList<string> organizationIds = null) =>
        Task.FromResult<IList<OrganizationMembership>>(Memberships
            .Where(x => userIds == null || userIds.Contains(x.UserId))
            .Where(x => organizationIds == null || organizationIds.Contains(x.OrganizationId, StringComparer.OrdinalIgnoreCase))
            .ToList());

    public async Task<bool> ServesOrganizationAsync(string userId, string organizationId) => (await GetGrantingMembershipsAsync([userId], [organizationId])).Count > 0;

    public Task<bool> ServesAllOrganizationsAsync(string userId, IList<string> organizationIds) => throw new NotSupportedException();

    public async Task<IList<string>> GetServedOrganizationIdsAsync(string userId) => (await GetGrantingMembershipsAsync([userId])).Select(x => x.OrganizationId).ToList();

    public async Task<IList<string>> GetVisibleOrganizationIdsAsync(string userId, string organizationId) =>
        (await GetVisibleGrantingMembershipsAsync(userId, organizationId)).Select(x => x.OrganizationId).ToList();

    public Task<IList<OrganizationMembership>> GetVisibleGrantingMembershipsAsync(string userId, string organizationId) =>
        string.IsNullOrEmpty(organizationId) ? GetGrantingMembershipsAsync([userId]) : GetGrantingMembershipsAsync([userId], [organizationId]);
}

internal sealed class FakeStoreAccessService(bool allowed = true) : ISalesRepStoreAccessService
{
    public bool Allowed { get; set; } = allowed;

    public Task<bool> IsAllowedAsync(string userId, string storeId) => Task.FromResult(Allowed);
}

internal sealed class FakeSnapshotService : ISalesRepSnapshotService
{
    public SalesRepAssistantSnapshot Snapshot { get; set; }

    public int Reads { get; private set; }

    public SalesRepSnapshotCriteria LastCriteria { get; private set; }

    public Task<SalesRepAssistantSnapshot> GetSnapshotAsync(SalesRepSnapshotCriteria criteria)
    {
        Reads++;
        LastCriteria = criteria;
        return Task.FromResult(Snapshot);
    }
}

internal sealed class FakePromptSource : ISalesRepAssistantPromptSource
{
    public Dictionary<string, string> Prompts { get; } = new()
    {
        [ModuleConstants.Assistant.Prompts.System] = "SYSTEM",
        [ModuleConstants.Assistant.Prompts.Goal(ModuleConstants.Assistant.Goals.RepeatOrders)] = "GOAL",
        [ModuleConstants.Assistant.Prompts.Goal(ModuleConstants.Assistant.Goals.WinBack)] = "GOAL",
        [ModuleConstants.Assistant.Prompts.Goal(ModuleConstants.Assistant.Goals.AverageOrderValue)] = "GOAL",
        [ModuleConstants.Assistant.Prompts.Goal(ModuleConstants.Assistant.Goals.SearchGaps)] = "GOAL",
    };

    public Task<string> GetPromptAsync(string name) => Task.FromResult(Prompts.GetValueOrDefault(name));
}

internal sealed class FakeAdviceProvider : ISalesRepAdviceProvider
{
    private int _calls;

    public bool IsConfigured { get; set; } = true;

    public Func<SalesRepAdviceProviderRequest, SalesRepAdviceProviderResult> Answer { get; set; }

    // Holds every call until released, to stand for a slow model.
    public TaskCompletionSource Gate { get; set; }

    public int Calls => _calls;

    // Set once a call has reached the provider.
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public SalesRepAdviceProviderRequest LastRequest { get; private set; }

    public async Task<SalesRepAdviceProviderResult> GetAdviceAsync(SalesRepAdviceProviderRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        LastRequest = request;
        Entered.TrySetResult();
        if (Gate != null)
        {
            await Gate.Task;
        }

        return Answer(request);
    }

    public static SalesRepAdviceProviderResult Ok(string answerJson) => new()
    {
        Status = ModuleConstants.Assistant.Statuses.Ok,
        AnswerJson = answerJson,
        Model = "fake",
    };

    public static SalesRepAdviceProviderResult Unavailable(string reason) => new()
    {
        Status = ModuleConstants.Assistant.Statuses.Unavailable,
        Reason = reason,
    };
}
