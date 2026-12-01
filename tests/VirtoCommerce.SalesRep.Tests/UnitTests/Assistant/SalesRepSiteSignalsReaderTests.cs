using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using VirtoCommerce.AnalyticsModule.Core.Models;
using VirtoCommerce.AnalyticsModule.Core.Services;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services;
using VirtoCommerce.SalesRep.Data.Assistant;
using Xunit;
using ActivitySources = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant.ActivitySources;
using PlatformEventNames = VirtoCommerce.SalesRep.Core.ModuleConstants.Analytics.PlatformEventNames;

namespace VirtoCommerce.SalesRep.Tests.UnitTests.Assistant;

// Site signals from the platform's analytics store: windows, the one exclusion lookup, failures and minResults.
[Trait("Category", "Unit")]
public class SalesRepSiteSignalsReaderTests
{
    private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly FakeEventStore _store = new();
    private readonly FakePlatformAnalytics _analytics;

    public SalesRepSiteSignalsReaderTests()
    {
        _analytics = new FakePlatformAnalytics(_store);
    }

    [Fact]
    public async Task WithoutThePlatformSource_NothingIsReadAndTheSourceIsNone()
    {
        _analytics.Selected = false;

        var result = await CreateReader().ReadAsync(CreateCriteria(["org-1"]));

        result.ActivitySource.Should().Be(ActivitySources.None);
        result.ByOrganization.Should().BeEmpty();
        _store.Reads.Should().Be(0);
    }

    [Fact]
    public async Task Signals_CountTheTwoWindows_AndTheExclusionIsLookedUpOnce()
    {
        _store.Add(PlatformEventNames.SessionStart, null, "org-1", _now.AddDays(-2));
        _store.Add(PlatformEventNames.SessionStart, null, "org-1", _now.AddDays(-40));
        _store.Add(PlatformEventNames.SessionStart, null, "org-1", _now.AddDays(-45));
        _store.Add(PlatformEventNames.Search, "bolt", "org-1", _now.AddDays(-1), value: 0);
        _store.Add(PlatformEventNames.Search, "bolt", "org-1", _now.AddDays(-3), value: 7);
        _store.Add(PlatformEventNames.ViewItem, "SKU-1", "org-1", _now.AddDays(-4));
        _store.Add(PlatformEventNames.SessionStart, null, "org-2", _now.AddDays(-200));

        var result = await CreateReader().ReadAsync(CreateCriteria(["org-1", "org-2"], book: ["org-1", "org-2", "org-3"]));

        _analytics.CriteriaRequests.Should().Be(1);
        _analytics.LastOrganizationIds.Should().BeEquivalentTo("org-1", "org-2", "org-3");

        var active = result.ByOrganization["org-1"];
        active.VisitsLast30d.Should().Be(1);
        active.VisitsPrev30d.Should().Be(2);
        active.LastVisit.Should().Be(_now.AddDays(-2));
        active.SearchesLast30d.Should().Be(2);
        active.ProductViewsLast30d.Should().Be(1);
        active.SearchTerms.Should().ContainSingle(x => x.Term == "bolt" && x.Count == 2 && x.MinResults == 0);
        active.ViewedProducts.Should().ContainSingle(x => x.Code == "SKU-1" && x.ViewCount == 1);

        var quiet = result.ByOrganization["org-2"];
        quiet.VisitsLast30d.Should().Be(0);
        quiet.LastVisit.Should().Be(_now.AddDays(-200), "a customer quiet for both windows is looked up once more");

        result.BookSearchTerms.Should().ContainSingle(x => x.Term == "bolt");
    }

    [Fact]
    public async Task ThirtyDayWindows_AreTodayAndTheTwentyNineDaysBefore_ThenTheThirtyBeforeThat()
    {
        var siteFrom = SalesRepSiteSignalsReader.WindowStart(_now, 30);
        siteFrom.Should().Be(_now.Date.AddDays(-29));
        _store.Add(PlatformEventNames.SessionStart, null, "org-1", siteFrom);
        _store.Add(PlatformEventNames.SessionStart, null, "org-1", siteFrom.AddMilliseconds(-1));
        _store.Add(PlatformEventNames.SessionStart, null, "org-1", siteFrom.AddDays(-30));
        _store.Add(PlatformEventNames.SessionStart, null, "org-1", siteFrom.AddDays(-30).AddMilliseconds(-1));

        var signals = (await CreateReader().ReadAsync(CreateCriteria(["org-1"]))).ByOrganization["org-1"];

        signals.VisitsLast30d.Should().Be(1);
        signals.VisitsPrev30d.Should().Be(2);
    }

    [Fact]
    public async Task AFailingBookSearchTermRead_IsReported()
    {
        _store.FailingOrganizationId = "org-3";

        var result = await CreateReader().ReadAsync(CreateCriteria(["org-1"], book: ["org-1", "org-3"]));

        result.BookSearchTermsFailed.Should().BeTrue();
        result.ByOrganization.Keys.Should().Equal("org-1");
    }

    [Fact]
    public async Task AFailingRead_ReportsTheCustomer_AndKeepsTheOthers()
    {
        _store.FailingOrganizationId = "org-2";

        var result = await CreateReader().ReadAsync(CreateCriteria(["org-1", "org-2"]));

        result.ByOrganization.Keys.Should().Equal("org-1");
        result.FailedOrganizationIds.Should().Equal("org-2");
    }

    private SalesRepSiteSignalsReader CreateReader() => new(_analytics, NullLogger<SalesRepSiteSignalsReader>.Instance);

    private static SalesRepSiteSignalsCriteria CreateCriteria(IList<string> organizationIds, IList<string> book = null) => new()
    {
        StoreId = "store",
        OrganizationIds = organizationIds,
        BookOrganizationIds = book ?? [],
        BookSearchTermsTake = 10,
        Now = _now,
        SearchTermsTake = 5,
        ViewedProductsTake = 5,
    };

    private sealed class FakePlatformAnalytics(FakeEventStore store) : ISalesRepPlatformAnalytics
    {
        public bool Selected { get; set; } = true;

        public int CriteriaRequests { get; private set; }

        public IList<string> LastOrganizationIds { get; private set; }

        public Task<IAnalyticsEventSearchService> GetSearchServiceAsync(string storeId) => Task.FromResult<IAnalyticsEventSearchService>(Selected ? store : null);

        public Task<AnalyticsEventSearchCriteria> CreateCriteriaAsync(string storeId, IList<string> organizationIds, string eventName, DateTime? from, DateTime? to)
        {
            CriteriaRequests++;
            LastOrganizationIds = organizationIds;
            return Task.FromResult(new AnalyticsEventSearchCriteria
            {
                StoreId = storeId,
                OrganizationIds = organizationIds.ToList(),
                Names = [eventName],
                SessionKinds = ["self"],
                ExcludedUserIds = ["rep-1"],
            });
        }
    }

    private sealed class FakeEventStore : IAnalyticsEventSearchService
    {
        private readonly List<(string Name, string Subject, string OrganizationId, DateTime OccurredAt, decimal? Value)> _events = [];

        public int Reads { get; private set; }

        public string FailingOrganizationId { get; set; }

        public void Add(string name, string subject, string organizationId, DateTime occurredAt, decimal? value = null)
        {
            _events.Add((name, subject, organizationId, occurredAt, value));
        }

        public Task<bool> IsAvailableAsync(string storeId) => Task.FromResult(true);

        public Task<AnalyticsEventSearchResult> SearchAsync(AnalyticsEventSearchCriteria criteria) => throw new NotSupportedException();

        public Task<IList<AnalyticsSubjectSummary>> GetSubjectSummariesAsync(AnalyticsEventSearchCriteria criteria, string sortBy, int take)
        {
            IList<AnalyticsSubjectSummary> result = Match(criteria)
                .Where(x => x.Subject != null)
                .GroupBy(x => x.Subject)
                .Select(g => new AnalyticsSubjectSummary { Subject = g.Key, Count = g.Count(), LastOccurredAt = g.Max(x => x.OccurredAt), MinValue = g.Min(x => x.Value) })
                .OrderByDescending(x => x.Count)
                .Take(take)
                .ToList();
            return Task.FromResult(result);
        }

        public Task<IList<AnalyticsNameCount>> GetNameCountsAsync(AnalyticsEventSearchCriteria criteria)
        {
            IList<AnalyticsNameCount> result = Match(criteria)
                .GroupBy(x => x.Name)
                .Select(g => new AnalyticsNameCount { Name = g.Key, Count = g.Count(), LastOccurredAt = g.Max(x => x.OccurredAt) })
                .ToList();
            return Task.FromResult(result);
        }

        private List<(string Name, string Subject, string OrganizationId, DateTime OccurredAt, decimal? Value)> Match(AnalyticsEventSearchCriteria criteria)
        {
            Reads++;
            if (criteria.OrganizationIds.Contains(FailingOrganizationId))
            {
                throw new InvalidOperationException("store down");
            }

            criteria.ExcludedUserIds.Should().Equal("rep-1");

            return _events
                .Where(x => criteria.Names.Contains(x.Name) && criteria.OrganizationIds.Contains(x.OrganizationId))
                .Where(x => (criteria.From == null || x.OccurredAt >= criteria.From) && (criteria.To == null || x.OccurredAt <= criteria.To))
                .ToList();
        }
    }
}
