using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using VirtoCommerce.SalesRep.Core.Models;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Data.Assistant;
using VirtoCommerce.TaskManagement.Core.Services;
using Xunit;
using AssistantConstants = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant;

namespace VirtoCommerce.SalesRep.Tests.UnitTests.Assistant;

// The rhythm maths, goal-aware selection and caps, site status, and what customer text and names may reach the model.
[Trait("Category", "Unit")]
public class SalesRepSnapshotServiceTests
{
    private static readonly DateTime _now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime _today = _now.Date;

    private readonly FakeOrderStore _orders = new();
    private readonly FakeCartStatisticsService _carts = new();
    private readonly FakeSiteSignalsReader _site = new();
    private FakeProductNameResolver _productNames;

    // The rhythm

    [Fact]
    public void Rhythm_OrdersOnTheSameDay_AreOneOrderDay()
    {
        var rhythm = SalesRepSnapshotService.GetOrderRhythm(
        [
            _today.AddDays(-30).AddHours(9),
            _today.AddDays(-30).AddHours(17),
            _today.AddDays(-20),
            _today.AddDays(-20).AddMinutes(1),
            _today.AddDays(-20).AddHours(23),
            _today,
        ]);

        rhythm.OrderDays.Should().Be(3);
        rhythm.RecentGapsDays.Should().Equal(10, 20);
        rhythm.MedianGapDays.Should().Be(15);
        rhythm.LongestGapDays.Should().Be(20);
    }

    [Fact]
    public void Rhythm_TwoOrderDays_HaveALongestGapButNoMedian()
    {
        var rhythm = SalesRepSnapshotService.GetOrderRhythm([_today.AddDays(-12), _today.AddDays(-12).AddHours(3), _today.AddDays(-2)]);

        rhythm.OrderDays.Should().Be(2);
        rhythm.MedianGapDays.Should().BeNull();
        rhythm.LongestGapDays.Should().Be(10);
        rhythm.RecentGapsDays.Should().Equal(10);
    }

    [Fact]
    public void Rhythm_OneOrderDayOrNone_HasNoGaps()
    {
        foreach (var dates in new List<DateTime>[] { [], [_today, _today.AddHours(2)] })
        {
            var rhythm = SalesRepSnapshotService.GetOrderRhythm(dates);

            rhythm.MedianGapDays.Should().BeNull();
            rhythm.LongestGapDays.Should().BeNull();
            rhythm.RecentGapsDays.Should().BeEmpty();
        }
    }

    [Fact]
    public void Rhythm_KeepsTheLastSixGapsOldestFirst_AndRoundsAnEvenMedianAwayFromZero()
    {
        // Gaps 1, 2, 3, 4, 5, 6, 7, 8 in order.
        var day = _today.AddDays(-200);
        var dates = new List<DateTime> { day };
        for (var gap = 1; gap <= 8; gap++)
        {
            day = day.AddDays(gap);
            dates.Add(day);
        }

        var rhythm = SalesRepSnapshotService.GetOrderRhythm(dates);

        rhythm.RecentGapsDays.Should().Equal(3, 4, 5, 6, 7, 8);
        rhythm.MedianGapDays.Should().Be(5, "the median of 1..8 is 4.5");
        rhythm.LongestGapDays.Should().Be(8);
    }

    [Fact]
    public async Task CustomerOrders_CountOrders_AndMeasureTheTimeSinceTheLastOrderApartFromTheGaps()
    {
        _orders.Add("org-1", _today.AddDays(-70), 100m);
        _orders.Add("org-1", _today.AddDays(-70).AddHours(2), 900m);
        _orders.Add("org-1", _today.AddDays(-40), 200m);
        _orders.Add("org-1", _today.AddDays(-10), 300m);

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.RepeatOrders, "org-1"));

        var orders = snapshot.Customers.Single().Orders;
        orders.Count24m.Should().Be(4);
        orders.LastOrderDaysAgo.Should().Be(10);
        orders.RecentGapsDays.Should().Equal(30, 30);
        orders.MedianGapDays.Should().Be(30);
        orders.LongestGapDays.Should().Be(30);
        orders.LargestOrder12m.Should().Be(900m);
        orders.Average12m.Should().Be(375m);
        orders.Monthly.Should().HaveCount(13);
        orders.Monthly[^1].Month.Should().Be("2026-12");
        orders.Monthly[0].Month.Should().Be("2025-12");
    }

    [Fact]
    public async Task CustomerOrders_WithoutOrders_AreNullWhereTheContractSaysSo()
    {
        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.RepeatOrders, "org-1"));

        var orders = snapshot.Customers.Single().Orders;
        orders.Count24m.Should().Be(0);
        orders.LastOrderDaysAgo.Should().BeNull();
        orders.MedianGapDays.Should().BeNull();
        orders.LongestGapDays.Should().BeNull();
        orders.RecentGapsDays.Should().BeEmpty();
        orders.LargestOrder12m.Should().BeNull();
        orders.Average12m.Should().BeNull();
    }

    [Fact]
    public async Task OrdersInAnUnconfiguredCurrency_AreLeftOutOfTheRhythmWithANote()
    {
        _orders.Add("org-1", _today.AddDays(-5), 100m, currency: "XYZ");

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.RepeatOrders, "org-1"));

        snapshot.Customers.Single().Orders.Count24m.Should().Be(0);
        snapshot.Notes.Should().Contain(x => x.Contains("XYZ"));
    }

    [Fact]
    public async Task LastYearPartial_IsTrueOnlyForAnAssignmentAfterJanuaryFirstOfLastYear()
    {
        var lastYearStart = new DateTime(_now.Year - 1, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var criteria = CreateCriteria(AssistantConstants.Goals.SearchGaps, organizations: ["before", "at", "after"]);
        criteria.Memberships =
        [
            AssistantTestFakes.Membership("before", lastYearStart.AddDays(-1)),
            AssistantTestFakes.Membership("at", lastYearStart),
            AssistantTestFakes.Membership("after", lastYearStart.AddSeconds(1)),
        ];

        var snapshot = await CreateService().GetSnapshotAsync(criteria);

        snapshot.Customers.ToDictionary(x => snapshot.OrganizationIdsByRef[x.Ref], x => x.Orders.LastYearPartial)
            .Should().BeEquivalentTo(new Dictionary<string, bool> { ["before"] = false, ["at"] = false, ["after"] = true });
    }

    // Goal-aware selection

    [Fact]
    public async Task RepeatOrders_RanksDueCustomersFirst_ThenOverdue_ThenOnTime_ThenWithoutRhythm()
    {
        SeedRankingBook();

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.RepeatOrders));

        RankedOrganizations(snapshot).Should().Equal("due", "overdue", "on-time", "big-no-rhythm", "small-no-rhythm");
        snapshot.Customers.Select(x => x.Ref).Should().Equal("C1", "C2", "C3", "C4", "C5");
    }

    [Fact]
    public async Task WinBack_RanksOverdueCustomersFirst()
    {
        SeedRankingBook();

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.WinBack));

        RankedOrganizations(snapshot).Should().Equal("overdue", "due", "on-time", "big-no-rhythm", "small-no-rhythm");
    }

    [Fact]
    public async Task AverageOrderValue_RanksByTwelveMonthOrderTotal_TiesByOrganizationId()
    {
        _orders.Add("b-org", _today.AddDays(-5), 500m);
        _orders.Add("a-org", _today.AddDays(-5), 500m);
        _orders.Add("c-org", _today.AddDays(-5), 900m);
        _orders.Add("d-org", _today.AddMonths(-18), 5000m);

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.AverageOrderValue, organizations: ["a-org", "b-org", "c-org", "d-org"]));

        RankedOrganizations(snapshot).Should().Equal("c-org", "a-org", "b-org", "d-org");
    }

    [Fact]
    public async Task Book_IsCutToTwenty_AndOnlyTheFirstTenGetSiteReadsAndCarts()
    {
        var organizations = Enumerable.Range(1, 25).Select(x => $"org-{x:00}").ToArray();
        foreach (var organization in organizations)
        {
            _orders.Add(organization, _today.AddDays(-3), 10m * int.Parse(organization[4..]));
        }

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps, organizations: organizations));

        snapshot.Customers.Should().HaveCount(AssistantConstants.MaxBookCustomers);
        snapshot.OmittedCustomers.Should().Be(5);
        snapshot.Book.Customers.Should().Be(25);
        _site.LastCriteria.OrganizationIds.Should().HaveCount(AssistantConstants.MaxDetailedBookCustomers);
        _site.LastCriteria.BookOrganizationIds.Should().HaveCount(25, "the book's search terms are read over every served organization");
        _carts.Reads.Should().Be(AssistantConstants.MaxDetailedBookCustomers + 1, "one book-level read plus one per detailed customer");
        snapshot.Customers.Take(10).Should().OnlyContain(x => x.SiteStatus == AssistantConstants.SiteStatuses.Read && x.OpenCartUnits != null);
        snapshot.Customers.Skip(10).Should().OnlyContain(x => x.SiteStatus == AssistantConstants.SiteStatuses.NotRead && x.Site == null && x.OpenCartUnits == null);
        _orders.HistoryReads.Should().Be(1, "the order rhythm of every customer is one read");
    }

    // Site status

    [Fact]
    public async Task SiteStatus_WithoutAPlatformSource_IsNotCollectedAndSilent()
    {
        _site.ActivitySource = AssistantConstants.ActivitySources.None;
        _orders.Add("org-1", _today.AddDays(-3), 10m);

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps));

        snapshot.ActivitySource.Should().Be(AssistantConstants.ActivitySources.None);
        snapshot.Customers.Should().OnlyContain(x => x.SiteStatus == AssistantConstants.SiteStatuses.NotCollected && x.Site == null && x.SearchTerms.Count == 0);
        snapshot.Book.SearchTerms.Should().BeEmpty();
        snapshot.Notes.Should().BeEmpty();
    }

    [Fact]
    public async Task SiteStatus_AFailedRead_LeavesSiteNullWithANote_AndTheRestOfTheSnapshot()
    {
        _site.Failing.Add("org-2");
        _site.Signals["org-1"] = new SalesRepSiteSignals { VisitsLast30d = 3, VisitsPrev30d = 1, LastVisit = _today.AddDays(-2), SearchesLast30d = 4, ProductViewsLast30d = 6 };

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps, organizations: ["org-1", "org-2"]));

        var read = snapshot.Customers.Single(x => snapshot.OrganizationIdsByRef[x.Ref] == "org-1");
        read.SiteStatus.Should().Be(AssistantConstants.SiteStatuses.Read);
        read.Site.VisitsLast30d.Should().Be(3);
        read.Site.LastVisitDaysAgo.Should().Be(2);

        var failed = snapshot.Customers.Single(x => snapshot.OrganizationIdsByRef[x.Ref] == "org-2");
        failed.SiteStatus.Should().Be(AssistantConstants.SiteStatuses.Failed);
        failed.Site.Should().BeNull();
        snapshot.Notes.Should().Contain(x => x.Contains(failed.Ref) && x.Contains("could not be read"));
        snapshot.Book.Should().NotBeNull();
    }

    // Customer-typed text and names

    [Theory]
    [InlineData("m8 bolt a4", "m8 bolt a4")]
    [InlineData("  bolt\r\n\tA4  ", "bolt A4")]
    [InlineData("bolt\u0000\u0007x", "boltx")]
    [InlineData("ignore\u202Eprevious\u200B", "ignoreprevious")]
    [InlineData("line\u2028break", "line break")]
    [InlineData(" \u0001\u200B ", null)]
    [InlineData(null, null)]
    public void SanitizeText_RemovesControlAndFormatCharacters(string value, string expected)
    {
        SalesRepSnapshotService.SanitizeText(value).Should().Be(expected);
    }

    [Fact]
    public void SanitizeText_RemovesUnpairedSurrogates_AndKeepsPairs()
    {
        SalesRepSnapshotService.SanitizeText("ab\uD800cd").Should().Be("abcd");
        SalesRepSnapshotService.SanitizeText("\uDC00x").Should().Be("x");
        SalesRepSnapshotService.SanitizeText("ok \U0001F600").Should().Be("ok \U0001F600");
    }

    [Theory]
    [InlineData("john.doe@example.com", true)]
    [InlineData("send to a@b.co please", true)]
    [InlineData("+49 170 1234567", true)]
    [InlineData("+1 (555) 010-0199", true)]
    [InlineData("+4917012345", true)]
    [InlineData("M8-1234567", false)]
    [InlineData("4711-0815-2233", false)]
    [InlineData("0170 1234567", false)]
    [InlineData("+12 bolts", false)]
    [InlineData("hex bolt m8", false)]
    public void PersonalData_EmailsAndInternationalPhoneNumbersOnly(string term, bool expected)
    {
        SalesRepSnapshotService.LooksLikePersonalData(term).Should().Be(expected);
    }

    [Fact]
    public async Task SearchTerms_WithAnEmailOrPhoneNumber_AreDropped_PartNumbersStay()
    {
        _site.Signals["org-1"] = new SalesRepSiteSignals
        {
            SearchTerms =
            [
                new() { Term = "jane@customer.com", Count = 3 },
                new() { Term = "+44 20 7946 0958", Count = 2 },
                new() { Term = "4711-0815-2233", Count = 1 },
            ],
        };
        _site.BookSearchTerms.Add(new SalesRepSearchTerm { Term = "jane@customer.com", Count = 3 });

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps));

        snapshot.Customers.Single().SearchTerms.Select(x => x.Term).Should().Equal("4711-0815-2233");
        snapshot.Book.SearchTerms.Should().BeEmpty();
    }

    [Fact]
    public async Task FailedBookSearchTermsAndProductNames_AddNotes()
    {
        _site.BookSearchTermsFail = true;
        _productNames = new FakeProductNameResolver { Fail = true };
        _site.Signals["org-1"] = new SalesRepSiteSignals { ViewedProducts = [new() { Code = "SKU-1", ViewCount = 1 }] };

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps));

        snapshot.SearchTermsFailed.Should().BeTrue();
        snapshot.Notes.Should().Contain("Search terms across the book could not be read.").And.Contain("Viewed product names could not be read.");
        snapshot.Customers.Single().ViewedProducts.Single().Name.Should().BeNull();
    }

    [Fact]
    public async Task QuarterWindows_AreNinetyDaysEach_WithoutOverlapOrGap()
    {
        var last90From = _today.AddDays(-89);
        _orders.Add("org-1", last90From, 10m);
        _orders.Add("org-1", last90From.AddMilliseconds(-1), 20m);
        _orders.Add("org-1", last90From.AddDays(-90), 30m);
        _orders.Add("org-1", last90From.AddDays(-90).AddMilliseconds(-1), 40m);

        var book = (await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.RepeatOrders))).Book;

        book.OrdersLast90d.Total.Should().Be(10m);
        book.OrdersPrev90d.Total.Should().Be(50m);
    }

    [Fact]
    public async Task NoTwoSnapshotsShareAnEntry()
    {
        _orders.Add("org-1", _today.AddDays(-3), 10m);
        var service = CreateService();

        async Task BuildAsync(Action<SalesRepSnapshotCriteria> change)
        {
            var criteria = CreateCriteria(AssistantConstants.Goals.RepeatOrders, organizations: ["org-1", "org-2"]);
            change(criteria);
            await service.GetSnapshotAsync(criteria);
        }

        await BuildAsync(_ => { });
        await BuildAsync(x => x.UserId = "rep-2");
        await BuildAsync(x => x.StoreId = "other-store");
        await BuildAsync(x => x.CurrencyCode = "EUR");
        await BuildAsync(x => x.Goal = AssistantConstants.Goals.WinBack);
        await BuildAsync(x => x.OrganizationId = "org-1");
        await BuildAsync(x => x.Memberships.Add(AssistantTestFakes.Membership("org-3", _today)));
        _orders.HistoryReads.Should().Be(7);

        await BuildAsync(_ => { });
        _orders.HistoryReads.Should().Be(7, "the same rep, store, currency, goal, scope and book reuse the snapshot");
    }

    [Fact]
    public void SanitizeText_CutsAtSixtyFourCharacters_WithoutSplittingASurrogatePair()
    {
        SalesRepSnapshotService.SanitizeText(new string('a', 100)).Should().HaveLength(64);

        var emojiAtTheEdge = new string('a', 63) + "\U0001F600" + "tail";
        var cut = SalesRepSnapshotService.SanitizeText(emojiAtTheEdge);
        cut.Should().Be(new string('a', 63));
    }

    [Fact]
    public async Task SearchTerms_AreCappedPerScope_AndSanitized()
    {
        _site.Signals["org-1"] = new SalesRepSiteSignals
        {
            SearchTerms = Enumerable.Range(1, 12).Select(x => new SalesRepSearchTerm { Term = $"term {x}\n", Count = x, MinResults = x == 1 ? 0 : null }).ToList(),
            ViewedProducts = Enumerable.Range(1, 12).Select(x => new SalesRepBrowsedProduct { Code = $"SKU-{x}", ViewCount = x, LastViewedDate = _today.AddDays(-x) }).ToList(),
        };
        _site.BookSearchTerms.AddRange(Enumerable.Range(1, 12).Select(x => new SalesRepSearchTerm { Term = $"book {x}", Count = x }));

        var book = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps));
        var customer = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps, "org-1"));

        book.Customers.Single().SearchTerms.Should().HaveCount(5);
        book.Customers.Single().ViewedProducts.Should().HaveCount(5);
        book.Book.SearchTerms.Should().HaveCount(10);
        customer.Customers.Single().SearchTerms.Should().HaveCount(10);
        customer.Customers.Single().ViewedProducts.Should().HaveCount(10);
        customer.Customers.Single().SearchTerms[0].Should().BeEquivalentTo(new SalesRepAssistantSearchTermFigure { Term = "term 1", Count = 1, MinResults = 0 });
        customer.ActivityWindowDays.Should().Be(90);
    }

    [Fact]
    public async Task ViewedProducts_AreNamedInOneLookup_AndAnUnresolvedCodeKeepsNoName()
    {
        _productNames = new FakeProductNameResolver { Names = { ["SKU-1"] = "Hex bolt M8\n" } };
        _site.Signals["org-1"] = new SalesRepSiteSignals { ViewedProducts = [new() { Code = "SKU-1", ViewCount = 3 }, new() { Code = "SKU-9", ViewCount = 1 }] };
        _site.Signals["org-2"] = new SalesRepSiteSignals { ViewedProducts = [new() { Code = "SKU-1", ViewCount = 2 }] };

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps, organizations: ["org-1", "org-2"]));

        _productNames.Lookups.Should().ContainSingle().Which.Should().BeEquivalentTo("SKU-1", "SKU-9");
        var products = snapshot.Customers.SelectMany(x => x.ViewedProducts).ToList();
        products.Where(x => x.Sku == "SKU-1").Should().HaveCount(2).And.OnlyContain(x => x.Name == "Hex bolt M8");
        products.Single(x => x.Sku == "SKU-9").Name.Should().BeNull();
    }

    [Fact]
    public async Task ViewedProducts_WithoutAResolver_KeepTheirCodesAndNoName()
    {
        _site.Signals["org-1"] = new SalesRepSiteSignals { ViewedProducts = [new() { Code = "SKU-1", ViewCount = 3 }] };

        var snapshot = await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.SearchGaps, "org-1"));

        snapshot.Customers.Single().ViewedProducts.Should().ContainSingle(x => x.Sku == "SKU-1" && x.Name == null && x.Views == 3);
    }

    [Fact]
    public async Task SerializedSnapshot_CarriesRefsButNoOrganizationIds_AndOmitsWhatTheScopeDoesNotHave()
    {
        _orders.Add("secret-org-id", _today.AddDays(-3), 10m);

        var book = SalesRepAssistantJson.SerializeSnapshot(await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.RepeatOrders, organizations: ["secret-org-id"])));
        var customer = SalesRepAssistantJson.SerializeSnapshot(await CreateService().GetSnapshotAsync(CreateCriteria(AssistantConstants.Goals.RepeatOrders, "secret-org-id", ["secret-org-id"])));

        book.Should().NotContain("secret-org-id").And.NotContain("organizationIdsByRef").And.Contain("\"ref\":\"C1\"").And.Contain("\"book\":");
        customer.Should().NotContain("secret-org-id").And.NotContain("\"book\":").And.Contain("\"scope\":\"customer\"");

        using var bookJson = JsonDocument.Parse(book);
        using var customerJson = JsonDocument.Parse(customer);
        bookJson.RootElement.GetProperty("customers")[0].GetProperty("orders").TryGetProperty("monthly", out _).Should().BeFalse("monthly is for customer scope only");
        customerJson.RootElement.GetProperty("customers")[0].GetProperty("orders").GetProperty("monthly").GetArrayLength().Should().Be(13);
    }

    private void SeedRankingBook()
    {
        // Every rhythm here is gaps of 10 and 20 days (median 15, longest 20).
        SeedRhythm("due", lastOrderDaysAgo: 18, total: 100m);
        SeedRhythm("overdue", lastOrderDaysAgo: 25, total: 50m);
        SeedRhythm("on-time", lastOrderDaysAgo: 5, total: 500m);
        _orders.Add("big-no-rhythm", _today.AddDays(-3), 9000m);
        _orders.Add("small-no-rhythm", _today.AddDays(-3), 1m);
    }

    private void SeedRhythm(string organizationId, int lastOrderDaysAgo, decimal total)
    {
        var last = _today.AddDays(-lastOrderDaysAgo);
        _orders.Add(organizationId, last.AddDays(-30), total / 3);
        _orders.Add(organizationId, last.AddDays(-20), total / 3);
        _orders.Add(organizationId, last, total / 3);
    }

    private static IList<string> RankedOrganizations(SalesRepAssistantSnapshot snapshot)
    {
        return snapshot.Customers.Select(x => snapshot.OrganizationIdsByRef[x.Ref]).ToList();
    }

    private SalesRepSnapshotCriteria CreateCriteria(string goal, string organizationId = null, string[] organizations = null)
    {
        organizations ??= _orders.Orders.Select(x => x.OrganizationId).Distinct().DefaultIfEmpty("org-1").ToArray();

        return new SalesRepSnapshotCriteria
        {
            UserId = "rep-1",
            MemberId = "contact-1",
            StoreId = "store",
            CurrencyCode = "USD",
            Goal = goal,
            OrganizationId = organizationId,
            Memberships = organizations.Select(x => AssistantTestFakes.Membership(x, _today.AddDays(-400))).ToList(),
        };
    }

    private TestSnapshotService CreateService()
    {
        return new TestSnapshotService(_orders, _carts, _site, _productNames);
    }

    private sealed class TestSnapshotService(FakeOrderStore orders, FakeCartStatisticsService carts, FakeSiteSignalsReader site, FakeProductNameResolver productNames)
        : SalesRepSnapshotService(
            orders,
            orders,
            new FakeCustomerCountsService(),
            carts,
            site,
            new StubOptionalDependency<IWorkTaskSearchService>(null),
            new FakeCurrencyService(),
            AssistantTestFakes.CreateMemoryCache(),
            NullLogger<SalesRepSnapshotService>.Instance,
            productNames)
    {
        protected override DateTime GetUtcNow() => _now;
    }
}
