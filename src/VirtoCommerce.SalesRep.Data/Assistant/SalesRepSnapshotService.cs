using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.Platform.Core.Caching;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Modularity;
using VirtoCommerce.SalesRep.Core;
using VirtoCommerce.SalesRep.Core.Models;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services.Assistant;
using VirtoCommerce.SalesRep.Core.Services.Statistics;
using VirtoCommerce.SalesRep.Data.Services.Statistics;
using VirtoCommerce.TaskManagement.Core.Models;
using VirtoCommerce.TaskManagement.Core.Services;
using AssistantConstants = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant;
using CartConstants = VirtoCommerce.CartModule.Core.ModuleConstants;

namespace VirtoCommerce.SalesRep.Data.Assistant;

public partial class SalesRepSnapshotService : ISalesRepSnapshotService
{
    public const int HistoryMonths = 24;
    public const int MonthlyMonths = 13;
    public const int QuarterDays = 90;
    public const int CustomerScopeTake = 10;
    public const int BookScopeTake = 5;
    public const int RecentGapsCount = 6;

    private readonly ICustomerOrderStatisticsService _orderStatisticsService;
    private readonly ISalesRepOrderHistoryService _orderHistoryService;
    private readonly ISalesRepCustomerCountsService _customerCountsService;
    private readonly ICustomerCartStatisticsService _cartStatisticsService;
    private readonly ISalesRepSiteSignalsReader _siteSignalsReader;
    private readonly IOptionalDependency<IWorkTaskSearchService> _taskSearchService;
    private readonly ICurrencyService _currencyService;
    private readonly IPlatformMemoryCache _platformMemoryCache;
    private readonly ILogger<SalesRepSnapshotService> _logger;
    private readonly ISalesRepProductNameResolver _productNameResolver;

    public SalesRepSnapshotService(
        ICustomerOrderStatisticsService orderStatisticsService,
        ISalesRepOrderHistoryService orderHistoryService,
        ISalesRepCustomerCountsService customerCountsService,
        ICustomerCartStatisticsService cartStatisticsService,
        ISalesRepSiteSignalsReader siteSignalsReader,
        IOptionalDependency<IWorkTaskSearchService> taskSearchService,
        ICurrencyService currencyService,
        IPlatformMemoryCache platformMemoryCache,
        ILogger<SalesRepSnapshotService> logger,
        ISalesRepProductNameResolver productNameResolver = null)
    {
        _orderStatisticsService = orderStatisticsService;
        _orderHistoryService = orderHistoryService;
        _customerCountsService = customerCountsService;
        _cartStatisticsService = cartStatisticsService;
        _siteSignalsReader = siteSignalsReader;
        _taskSearchService = taskSearchService;
        _currencyService = currencyService;
        _platformMemoryCache = platformMemoryCache;
        _logger = logger;
        _productNameResolver = productNameResolver;
    }

    public virtual Task<SalesRepAssistantSnapshot> GetSnapshotAsync(SalesRepSnapshotCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var organizationIds = GetOrganizationIds(criteria);
        if (string.IsNullOrEmpty(criteria.UserId) || organizationIds.Count == 0)
        {
            // An empty organization list would read every organization's orders.
            throw new ArgumentException("A snapshot needs the rep and at least one served organization.", nameof(criteria));
        }

        var now = GetUtcNow();

        // The goal ranks the customers; the organization list keeps an unassigned customer from outliving its membership.
        var cacheKey = CacheKey.With(GetType(), nameof(GetSnapshotAsync), criteria.UserId, criteria.MemberId, criteria.StoreId,
            criteria.CurrencyCode, criteria.Goal, criteria.OrganizationId ?? AssistantConstants.Scopes.Book, now.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            string.Join(",", organizationIds));

        return _platformMemoryCache.GetOrCreateExclusiveAsync(cacheKey, options =>
        {
            options.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(AssistantConstants.SnapshotCacheMinutes);
            options.SlidingExpiration = null;

            return BuildSnapshotAsync(criteria, organizationIds, now);
        });
    }

    protected virtual DateTime GetUtcNow()
    {
        return DateTime.UtcNow;
    }

    protected virtual IList<string> GetOrganizationIds(SalesRepSnapshotCriteria criteria)
    {
        var served = (criteria.Memberships ?? [])
            .Select(x => x.OrganizationId)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.Ordinal);

        return string.IsNullOrEmpty(criteria.OrganizationId)
            ? served.ToList()
            : served.Where(x => x.EqualsIgnoreCase(criteria.OrganizationId)).ToList();
    }

    protected virtual async Task<SalesRepAssistantSnapshot> BuildSnapshotAsync(SalesRepSnapshotCriteria criteria, IList<string> organizationIds, DateTime now)
    {
        var isBook = string.IsNullOrEmpty(criteria.OrganizationId);
        var periods = SnapshotPeriods.Create(now);

        var snapshot = AbstractTypeFactory<SalesRepAssistantSnapshot>.TryCreateInstance();
        snapshot.AsOf = periods.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        snapshot.Currency = criteria.CurrencyCode;
        snapshot.Scope = isBook ? AssistantConstants.Scopes.Book : AssistantConstants.Scopes.Customer;
        snapshot.OrderScope = AssistantConstants.OrderScopes.RepPlaced;
        snapshot.ActivityWindowDays = AssistantConstants.ActivityWindowDays;

        var currencies = (await _currencyService.GetAllCurrenciesAsync()).ToList();
        var history = await GetHistoryAsync(criteria, organizationIds, periods, currencies, snapshot.Notes);
        var statistics = await GetCustomerStatisticsAsync(criteria, organizationIds, periods, snapshot.Notes);

        var profiles = organizationIds.Select(x => BuildProfile(x, history, statistics, periods)).ToList();
        var ranked = RankCustomers(criteria.Goal, profiles);
        var included = isBook ? ranked.Take(AssistantConstants.MaxBookCustomers).ToList() : ranked;
        snapshot.OmittedCustomers = ranked.Count - included.Count;

        var detailed = isBook ? included.Take(AssistantConstants.MaxDetailedBookCustomers).ToList() : included;
        var take = isBook ? BookScopeTake : CustomerScopeTake;
        var siteSignals = await ReadSiteSignalsAsync(criteria, detailed.Select(x => x.OrganizationId).ToList(), isBook ? organizationIds : [], now, take);
        snapshot.ActivitySource = siteSignals.ActivitySource;
        snapshot.SearchTermsFailed = siteSignals.BookSearchTermsFailed || (!isBook && siteSignals.FailedOrganizationIds.Count > 0);
        if (siteSignals.BookSearchTermsFailed)
        {
            snapshot.Notes.Add("Search terms across the book could not be read.");
        }

        var productNames = await ResolveProductNamesAsync(criteria.StoreId, siteSignals, snapshot.Notes);

        if (isBook)
        {
            snapshot.Book = await BuildBookAsync(criteria, organizationIds, periods, history, snapshot.Notes);
            snapshot.Book.SearchTerms = BuildSearchTerms(siteSignals.BookSearchTerms, periods.Today, AssistantConstants.BookSearchTermsTake);
        }

        var openCartUnits = await GetOpenCartUnitsAsync(criteria, detailed.Select(x => x.OrganizationId).ToList());
        var detailedIds = detailed.Select(x => x.OrganizationId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var assignmentDates = GetAssignmentDates(criteria);
        var index = 0;

        foreach (var profile in included)
        {
            var organizationId = profile.OrganizationId;
            var reference = $"C{++index}";
            snapshot.OrganizationIdsByRef[reference] = organizationId;

            var customer = AbstractTypeFactory<SalesRepAssistantCustomer>.TryCreateInstance();
            customer.Ref = reference;
            var isAssigned = assignmentDates.TryGetValue(organizationId, out var assigned);
            customer.AssignedDaysAgo = isAssigned ? DaysAgo(periods.Today, assigned) : null;
            customer.Orders = BuildCustomerOrders(profile, statistics, periods, history.Currency.DecimalDigits, includeMonthly: !isBook);
            customer.Orders.LastYearPartial = isAssigned && assigned > periods.LastYearStart;
            customer.SiteStatus = GetSiteStatus(siteSignals, organizationId, detailedIds.Contains(organizationId));

            if (customer.SiteStatus == AssistantConstants.SiteStatuses.Read)
            {
                var signals = siteSignals.ByOrganization[organizationId];
                customer.Site = BuildSite(signals, periods.Today);
                customer.SearchTerms = BuildSearchTerms(signals.SearchTerms, periods.Today, take);
                customer.ViewedProducts = BuildViewedProducts(signals.ViewedProducts, productNames, periods.Today, take);
            }

            customer.OpenCartUnits = openCartUnits.TryGetValue(organizationId, out var units) ? units : null;
            snapshot.Customers.Add(customer);
        }

        AddSiteNotes(snapshot, siteSignals, detailed.Count, included.Count);

        return snapshot;
    }

    protected virtual string GetSiteStatus(SalesRepSiteSignalsResult siteSignals, string organizationId, bool isDetailed)
    {
        if (siteSignals.ActivitySource != AssistantConstants.ActivitySources.Platform)
        {
            return AssistantConstants.SiteStatuses.NotCollected;
        }

        if (!isDetailed)
        {
            return AssistantConstants.SiteStatuses.NotRead;
        }

        return siteSignals.ByOrganization.ContainsKey(organizationId)
            ? AssistantConstants.SiteStatuses.Read
            : AssistantConstants.SiteStatuses.Failed;
    }

    protected virtual void AddSiteNotes(SalesRepAssistantSnapshot snapshot, SalesRepSiteSignalsResult siteSignals, int detailedCount, int includedCount)
    {
        var failedRefs = snapshot.Customers.Where(x => x.SiteStatus == AssistantConstants.SiteStatuses.Failed).Select(x => x.Ref).ToList();
        if (failedRefs.Count > 0)
        {
            snapshot.Notes.Add($"Site activity could not be read for {string.Join(", ", failedRefs)}.");
        }

        if (siteSignals.ActivitySource == AssistantConstants.ActivitySources.Platform && includedCount > detailedCount)
        {
            snapshot.Notes.Add($"Site activity, search terms, viewed products and open carts were read for the first {detailedCount} customers only.");
        }

        if (siteSignals.ActivitySource == AssistantConstants.ActivitySources.Platform)
        {
            snapshot.Notes.Add($"Site visits, searches and product views cover the last {SalesRepSiteSignalsReader.SiteWindowDays} days.");
        }
    }

    protected virtual CustomerProfile BuildProfile(string organizationId, SnapshotHistory history, CustomerStatistics statistics, SnapshotPeriods periods)
    {
        var entries = history.Entries.Where(x => x.OrganizationId.EqualsIgnoreCase(organizationId)).ToList();
        var lastOrder = entries.Count == 0 ? (DateTime?)null : entries.Max(x => x.CreatedDate);

        return new CustomerProfile
        {
            OrganizationId = organizationId,
            Entries = entries,
            Rhythm = GetOrderRhythm(entries.Select(x => x.CreatedDate).ToList()),
            LastOrderDaysAgo = lastOrder == null ? null : DaysAgo(periods.Today, lastOrder.Value),
            Total24Months = entries.Sum(x => x.Amount),
            Total12Months = statistics.Last12Months.TryGetValue(organizationId, out var last12Months) ? last12Months.Total : 0m,
        };
    }

    // Refs follow this order; ties by organization id keep it stable between snapshots.
    protected virtual IList<CustomerProfile> RankCustomers(string goal, IList<CustomerProfile> profiles)
    {
        var ordered = goal switch
        {
            AssistantConstants.Goals.RepeatOrders => profiles
                .OrderBy(x => GetLatenessTier(x.LastOrderDaysAgo, x.Rhythm) switch { 2 => 0, 3 => 1, 1 => 2, _ => 3 })
                .ThenByDescending(x => x.Total24Months),
            AssistantConstants.Goals.WinBack => profiles
                .OrderByDescending(x => GetLatenessTier(x.LastOrderDaysAgo, x.Rhythm))
                .ThenByDescending(x => x.Total24Months),
            _ => profiles.OrderByDescending(x => x.Total12Months),
        };

        return ordered.ThenBy(x => x.OrganizationId, StringComparer.Ordinal).ToList();
    }

    // 3 = past the longest gap, 2 = past the median, 1 = within it, 0 = no rhythm (fewer than three order days).
    public static int GetLatenessTier(int? lastOrderDaysAgo, OrderRhythm rhythm)
    {
        if (lastOrderDaysAgo == null || rhythm?.MedianGapDays == null || rhythm.LongestGapDays == null)
        {
            return 0;
        }

        if (lastOrderDaysAgo > rhythm.LongestGapDays)
        {
            return 3;
        }

        return lastOrderDaysAgo > rhythm.MedianGapDays ? 2 : 1;
    }

    protected virtual async Task<SalesRepAssistantBook> BuildBookAsync(
        SalesRepSnapshotCriteria criteria,
        IList<string> organizationIds,
        SnapshotPeriods periods,
        SnapshotHistory history,
        IList<string> notes)
    {
        var book = AbstractTypeFactory<SalesRepAssistantBook>.TryCreateInstance();
        book.Customers = organizationIds.Count;
        book.OrdersLast90d = await GetOrderFiguresAsync(criteria, organizationIds, periods.Last90From, periods.Now, notes);
        book.OrdersPrev90d = await GetOrderFiguresAsync(criteria, organizationIds, periods.Prev90From, periods.Prev90To, notes);
        book.OrdersYtd = await GetOrderFiguresAsync(criteria, organizationIds, periods.YearStart, periods.Now, notes);
        book.OrdersLastYearSameDays = await GetOrderFiguresAsync(criteria, organizationIds, periods.LastYearStart, periods.LastYearSameDay, notes);
        book.Monthly = BuildMonthly(history.Entries, periods, history.Currency.DecimalDigits);
        book.LargestOrderLast90d = GetLargestOrder(history.Entries, periods.Last90From, history.Currency.DecimalDigits);

        var assignmentDates = GetAssignmentDates(criteria);
        var countsCriteria = AbstractTypeFactory<SalesRepCustomerCountsCriteria>.TryCreateInstance();
        countsCriteria.OrganizationIds = organizationIds;
        countsCriteria.AssignmentDates = organizationIds.Where(assignmentDates.ContainsKey).Select(x => assignmentDates[x]).ToList();
        countsCriteria.CustomerId = criteria.UserId;
        countsCriteria.StoreId = criteria.StoreId;
        countsCriteria.FromDate = periods.Last90From;
        countsCriteria.ToDate = periods.Now;
        book.OrderingCustomersLast90d = (await _customerCountsService.GetCountsAsync(countsCriteria)).OrderingCustomers;

        var cart = await _cartStatisticsService.GetStatisticsAsync(CreateCartCriteria(criteria, organizationIds));
        book.OpenCartUnits = cart.SelectedItemQuantity + cart.UnselectedItemQuantity;

        book.OverdueTasks = await GetOverdueTasksAsync(criteria, periods.Today, notes);

        return book;
    }

    protected virtual async Task<SalesRepAssistantOrderFigures> GetOrderFiguresAsync(
        SalesRepSnapshotCriteria criteria,
        IList<string> organizationIds,
        DateTime from,
        DateTime to,
        IList<string> notes)
    {
        var period = await _orderStatisticsService.GetStatisticsAsync(CreateOrderCriteria(criteria, organizationIds, from, to));
        AddNote(notes, period.Warning);

        var result = AbstractTypeFactory<SalesRepAssistantOrderFigures>.TryCreateInstance();
        result.Count = period.Count;
        result.Total = period.Total;
        result.Average = period.Average;
        return result;
    }

    protected virtual async Task<CustomerStatistics> GetCustomerStatisticsAsync(
        SalesRepSnapshotCriteria criteria,
        IList<string> organizationIds,
        SnapshotPeriods periods,
        IList<string> notes)
    {
        var result = new CustomerStatistics();
        if (organizationIds.Count == 0)
        {
            return result;
        }

        result.Ytd = await _orderStatisticsService.GetStatisticsByOrganizationAsync(CreateOrderCriteria(criteria, organizationIds, periods.YearStart, periods.Now));
        result.LastYearSameDays = await _orderStatisticsService.GetStatisticsByOrganizationAsync(CreateOrderCriteria(criteria, organizationIds, periods.LastYearStart, periods.LastYearSameDay));
        result.Last12Months = await _orderStatisticsService.GetStatisticsByOrganizationAsync(CreateOrderCriteria(criteria, organizationIds, periods.Last12MonthsFrom, periods.Now));

        foreach (var warning in result.Ytd.Values.Concat(result.LastYearSameDays.Values).Concat(result.Last12Months.Values).Select(x => x.Warning))
        {
            AddNote(notes, warning);
        }

        return result;
    }

    protected virtual async Task<SnapshotHistory> GetHistoryAsync(
        SalesRepSnapshotCriteria criteria,
        IList<string> organizationIds,
        SnapshotPeriods periods,
        IReadOnlyCollection<Currency> currencies,
        IList<string> notes)
    {
        var target = currencies.FirstOrDefault(x => x.Code.EqualsIgnoreCase(criteria.CurrencyCode))
            ?? throw new InvalidOperationException("The requested currency is not configured; cannot build the assistant snapshot.");

        var scope = SalesRepScopeCriteria.Create(organizationIds, criteria.UserId, criteria.StoreId, periods.HistoryFrom, periods.Now);
        var entries = await _orderHistoryService.GetOrderHistoryAsync(scope);

        var rates = entries
            .Select(x => x.Currency ?? string.Empty)
            .DistinctIgnoreCase()
            .ToDictionary(x => x, x => StatisticsCurrencyConverter.GetRate(x, target.Code, currencies), StringComparer.OrdinalIgnoreCase);

        var excluded = rates.Where(x => x.Value == 0m).Select(x => string.IsNullOrEmpty(x.Key) ? "unspecified" : x.Key).ToList();
        if (excluded.Count > 0)
        {
            notes.Add($"Orders in {string.Join(", ", excluded)} were left out of the order rhythm and the monthly figures: the currency is not configured.");
        }

        var result = new SnapshotHistory { Currency = target };
        result.Entries = entries
            .Where(x => rates[x.Currency ?? string.Empty] != 0m)
            .Select(x => new SnapshotHistoryEntry(x.OrganizationId, x.CreatedDate, x.Total * rates[x.Currency ?? string.Empty]))
            .ToList();

        return result;
    }

    protected virtual SalesRepAssistantCustomerOrders BuildCustomerOrders(
        CustomerProfile profile,
        CustomerStatistics statistics,
        SnapshotPeriods periods,
        int decimalDigits,
        bool includeMonthly)
    {
        var organizationId = profile.OrganizationId;

        var result = AbstractTypeFactory<SalesRepAssistantCustomerOrders>.TryCreateInstance();
        result.Count24m = profile.Entries.Count;
        result.LastOrderDaysAgo = profile.LastOrderDaysAgo;
        result.MedianGapDays = profile.Rhythm.MedianGapDays;
        result.LongestGapDays = profile.Rhythm.LongestGapDays;
        result.RecentGapsDays = profile.Rhythm.RecentGapsDays;
        result.LargestOrder12m = GetLargestOrder(profile.Entries, periods.Last12MonthsFrom, decimalDigits);

        result.Ytd = ToCountTotal(statistics.Ytd, organizationId);
        result.LastYearSameDays = ToCountTotal(statistics.LastYearSameDays, organizationId);
        result.Average12m = statistics.Last12Months.TryGetValue(organizationId, out var last12Months) && last12Months.Count > 0
            ? last12Months.Average
            : null;

        if (includeMonthly)
        {
            result.Monthly = BuildMonthly(profile.Entries, periods, decimalDigits);
        }

        return result;
    }

    // Several orders on one UTC day are one purchase occasion, so gaps run between order days.
    public static OrderRhythm GetOrderRhythm(IList<DateTime> orderDates)
    {
        var days = orderDates.Select(x => x.Date).Distinct().OrderBy(x => x).ToList();
        var gaps = days.Zip(days.Skip(1), (previous, next) => (int)(next - previous).TotalDays).ToList();

        var result = new OrderRhythm
        {
            OrderDays = days.Count,
            RecentGapsDays = gaps.Skip(Math.Max(0, gaps.Count - RecentGapsCount)).ToList(),
        };

        if (gaps.Count == 0)
        {
            return result;
        }

        result.LongestGapDays = gaps.Max();

        if (days.Count >= 3)
        {
            var sorted = gaps.OrderBy(x => x).ToList();
            var middle = sorted.Count / 2;
            var median = sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2m;
            result.MedianGapDays = (int)Math.Round(median, MidpointRounding.AwayFromZero);
        }

        return result;
    }

    protected static decimal? GetLargestOrder(IList<SnapshotHistoryEntry> entries, DateTime from, int decimalDigits)
    {
        var inPeriod = entries.Where(x => x.CreatedDate >= from).ToList();

        return inPeriod.Count == 0 ? null : Math.Round(inPeriod.Max(x => x.Amount), decimalDigits, MidpointRounding.AwayFromZero);
    }

    protected virtual IList<SalesRepAssistantMonth> BuildMonthly(IList<SnapshotHistoryEntry> entries, SnapshotPeriods periods, int decimalDigits)
    {
        var result = new List<SalesRepAssistantMonth>();

        for (var monthStart = periods.MonthlyFrom; monthStart <= periods.Today; monthStart = monthStart.AddMonths(1))
        {
            var monthEnd = monthStart.AddMonths(1);
            var inMonth = entries.Where(x => x.CreatedDate >= monthStart && x.CreatedDate < monthEnd).ToList();

            var month = AbstractTypeFactory<SalesRepAssistantMonth>.TryCreateInstance();
            month.Month = monthStart.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            month.Count = inMonth.Count;
            month.Total = Math.Round(inMonth.Sum(x => x.Amount), decimalDigits, MidpointRounding.AwayFromZero);
            result.Add(month);
        }

        return result;
    }

    protected virtual async Task<SalesRepSiteSignalsResult> ReadSiteSignalsAsync(
        SalesRepSnapshotCriteria criteria,
        IList<string> organizationIds,
        IList<string> bookOrganizationIds,
        DateTime now,
        int take)
    {
        var siteCriteria = AbstractTypeFactory<SalesRepSiteSignalsCriteria>.TryCreateInstance();
        siteCriteria.StoreId = criteria.StoreId;
        siteCriteria.OrganizationIds = organizationIds;
        siteCriteria.BookOrganizationIds = bookOrganizationIds;
        siteCriteria.BookSearchTermsTake = AssistantConstants.BookSearchTermsTake;
        siteCriteria.Now = now;
        siteCriteria.SearchTermsTake = take;
        siteCriteria.ViewedProductsTake = take;

        return await _siteSignalsReader.ReadAsync(siteCriteria);
    }

    // The rep's own default cart in each customer, as the hub's "active carts" card counts it.
    protected virtual async Task<IDictionary<string, int>> GetOpenCartUnitsAsync(SalesRepSnapshotCriteria criteria, IList<string> organizationIds)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var organizationId in organizationIds)
        {
            var cart = await _cartStatisticsService.GetStatisticsAsync(CreateCartCriteria(criteria, [organizationId]));
            result[organizationId] = cart.SelectedItemQuantity + cart.UnselectedItemQuantity;
        }

        return result;
    }

    // Counted as the hub's "overdue" task tab counts them: the caller's own active tasks due before today.
    protected virtual async Task<int?> GetOverdueTasksAsync(SalesRepSnapshotCriteria criteria, DateTime today, IList<string> notes)
    {
        var taskSearchService = _taskSearchService.Value;
        if (taskSearchService == null || string.IsNullOrEmpty(criteria.MemberId))
        {
            return null;
        }

        try
        {
            var taskCriteria = AbstractTypeFactory<WorkTaskSearchCriteria>.TryCreateInstance();
            taskCriteria.ResponsibleIds = [criteria.MemberId];
            taskCriteria.StoreIds = string.IsNullOrEmpty(criteria.StoreId) ? null : [criteria.StoreId];
            taskCriteria.IsActive = true;
            taskCriteria.EndDueDate = today.AddMilliseconds(-1);
            taskCriteria.Take = 0;

            return (await taskSearchService.SearchAsync(taskCriteria)).TotalCount;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Assistant snapshot could not count the overdue tasks of contact {MemberId}", criteria.MemberId);
            notes.Add("Overdue tasks could not be counted.");
            return null;
        }
    }

    protected virtual SalesRepAssistantSiteFigures BuildSite(SalesRepSiteSignals signals, DateTime today)
    {
        var result = AbstractTypeFactory<SalesRepAssistantSiteFigures>.TryCreateInstance();
        result.VisitsLast30d = signals.VisitsLast30d;
        result.VisitsPrev30d = signals.VisitsPrev30d;
        result.LastVisitDaysAgo = signals.LastVisit == null ? null : DaysAgo(today, signals.LastVisit.Value);
        result.SearchesLast30d = signals.SearchesLast30d;
        result.ProductViewsLast30d = signals.ProductViewsLast30d;
        return result;
    }

    protected virtual IList<SalesRepAssistantSearchTermFigure> BuildSearchTerms(IList<SalesRepSearchTerm> terms, DateTime today, int take)
    {
        return (terms ?? [])
            .Select(x => (Source: x, Term: SanitizeText(x.Term)))
            .Where(x => !string.IsNullOrEmpty(x.Term) && !LooksLikePersonalData(x.Term))
            .Take(take)
            .Select(x =>
            {
                var figure = AbstractTypeFactory<SalesRepAssistantSearchTermFigure>.TryCreateInstance();
                figure.Term = x.Term;
                figure.Count = x.Source.Count;
                figure.LastDaysAgo = x.Source.LastSearchedDate == null ? null : DaysAgo(today, x.Source.LastSearchedDate.Value);
                figure.MinResults = x.Source.MinResults;
                return figure;
            })
            .ToList();
    }

    // Every viewed product of the snapshot in one lookup; product names are catalogue data, not a person's or a customer's.
    protected virtual async Task<IDictionary<string, string>> ResolveProductNamesAsync(string storeId, SalesRepSiteSignalsResult siteSignals, IList<string> notes)
    {
        var codes = siteSignals.ByOrganization.Values
            .SelectMany(x => x.ViewedProducts ?? [])
            .Select(x => x.Code)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (_productNameResolver == null || codes.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            return await _productNameResolver.GetProductNamesAsync(storeId, codes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Assistant snapshot could not name the viewed products in store {StoreId}", storeId);
            notes.Add("Viewed product names could not be read.");
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    protected virtual IList<SalesRepAssistantViewedProductFigure> BuildViewedProducts(
        IList<SalesRepBrowsedProduct> products,
        IDictionary<string, string> productNames,
        DateTime today,
        int take)
    {
        return (products ?? [])
            .Select(x => (Source: x, Sku: SanitizeText(x.Code)))
            .Where(x => !string.IsNullOrEmpty(x.Sku))
            .Take(take)
            .Select(x =>
            {
                var figure = AbstractTypeFactory<SalesRepAssistantViewedProductFigure>.TryCreateInstance();
                figure.Sku = x.Sku;
                figure.Name = SanitizeText(productNames.TryGetValue(x.Source.Code, out var name) ? name : x.Source.Name);
                figure.Views = x.Source.ViewCount;
                figure.LastDaysAgo = x.Source.LastViewedDate == null ? null : DaysAgo(today, x.Source.LastViewedDate.Value);
                return figure;
            })
            .ToList();
    }

    // An email or an international phone number is a person's; part numbers look like numbers too, so nothing else is dropped.
    public static bool LooksLikePersonalData(string term)
    {
        return !string.IsNullOrEmpty(term) && (EmailRegex().IsMatch(term) || InternationalPhoneRegex().IsMatch(term));
    }

    // Control and format characters can hide or reshape customer-typed text, so they never reach the model.
    public static string SanitizeText(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;

        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];

            // A pair is kept whole; a lone half is not text and is removed with the controls below.
            if (char.IsHighSurrogate(ch) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                AppendPendingSpace(builder, ref pendingSpace);
                builder.Append(ch).Append(value[++i]);
                continue;
            }

            // Line breaks and tabs become one space, so a term cannot fake the layout of the text around it.
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (char.GetUnicodeCategory(ch) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate)
            {
                continue;
            }

            AppendPendingSpace(builder, ref pendingSpace);
            builder.Append(ch);
        }

        var text = builder.ToString();
        if (text.Length > AssistantConstants.MaxSearchTermLength)
        {
            var length = char.IsHighSurrogate(text[AssistantConstants.MaxSearchTermLength - 1])
                ? AssistantConstants.MaxSearchTermLength - 1
                : AssistantConstants.MaxSearchTermLength;
            text = text[..length].TrimEnd();
        }

        return text.Length == 0 ? null : text;
    }

    private static void AppendPendingSpace(StringBuilder builder, ref bool pendingSpace)
    {
        if (pendingSpace)
        {
            builder.Append(' ');
            pendingSpace = false;
        }
    }

    [GeneratedRegex(@"[^\s@]+@[^\s@]+\.[^\s@]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"^\+[\s().-]*\d(?:[\s().-]*\d){6,}[\s().-]*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex InternationalPhoneRegex();

    protected virtual CustomerOrderStatisticsCriteria CreateOrderCriteria(SalesRepSnapshotCriteria criteria, IList<string> organizationIds, DateTime from, DateTime to)
    {
        var result = AbstractTypeFactory<CustomerOrderStatisticsCriteria>.TryCreateInstance();
        result.OrganizationIds = organizationIds;
        // Creator scoping, as every order figure of the hub: the orders this rep placed.
        result.CustomerId = criteria.UserId;
        result.StoreId = criteria.StoreId;
        result.CurrencyCode = criteria.CurrencyCode;
        result.FromDate = from;
        result.ToDate = to;
        return result;
    }

    protected virtual CustomerCartStatisticsCriteria CreateCartCriteria(SalesRepSnapshotCriteria criteria, IList<string> organizationIds)
    {
        var result = AbstractTypeFactory<CustomerCartStatisticsCriteria>.TryCreateInstance();
        result.OrganizationIds = organizationIds;
        result.CustomerId = criteria.UserId;
        result.StoreId = criteria.StoreId;
        result.CurrencyCode = criteria.CurrencyCode;
        result.Names = [CartConstants.DefaultCartName];
        result.ResponseGroup = CartStatisticsResponseGroup.ItemQuantities;
        return result;
    }

    protected static IDictionary<string, DateTime> GetAssignmentDates(SalesRepSnapshotCriteria criteria)
    {
        return (criteria.Memberships ?? [])
            .Where(x => !string.IsNullOrEmpty(x.OrganizationId))
            .GroupBy(x => x.OrganizationId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Min(x => x.CreatedDate), StringComparer.OrdinalIgnoreCase);
    }

    protected static int DaysAgo(DateTime today, DateTime date)
    {
        return Math.Max(0, (today - date.Date).Days);
    }

    private static SalesRepAssistantCountTotal ToCountTotal(IDictionary<string, CustomerOrderStatisticsPeriod> byOrganization, string organizationId)
    {
        var result = AbstractTypeFactory<SalesRepAssistantCountTotal>.TryCreateInstance();
        if (byOrganization.TryGetValue(organizationId, out var period))
        {
            result.Count = period.Count;
            result.Total = period.Total;
        }

        return result;
    }

    private static void AddNote(IList<string> notes, string note)
    {
        if (!string.IsNullOrEmpty(note) && !notes.Contains(note))
        {
            notes.Add(note);
        }
    }

    protected sealed class CustomerStatistics
    {
        public IDictionary<string, CustomerOrderStatisticsPeriod> Ytd { get; set; } = new Dictionary<string, CustomerOrderStatisticsPeriod>();
        public IDictionary<string, CustomerOrderStatisticsPeriod> LastYearSameDays { get; set; } = new Dictionary<string, CustomerOrderStatisticsPeriod>();
        public IDictionary<string, CustomerOrderStatisticsPeriod> Last12Months { get; set; } = new Dictionary<string, CustomerOrderStatisticsPeriod>();
    }

    protected sealed class CustomerProfile
    {
        public string OrganizationId { get; init; }
        public IList<SnapshotHistoryEntry> Entries { get; init; } = [];
        public OrderRhythm Rhythm { get; init; }
        public int? LastOrderDaysAgo { get; init; }
        public decimal Total24Months { get; init; }
        public decimal Total12Months { get; init; }
    }

    public sealed class OrderRhythm
    {
        public int OrderDays { get; init; }
        public int? MedianGapDays { get; set; }
        public int? LongestGapDays { get; set; }
        public IList<int> RecentGapsDays { get; init; } = [];
    }

    protected sealed class SnapshotHistory
    {
        public Currency Currency { get; set; }
        public IList<SnapshotHistoryEntry> Entries { get; set; } = [];
    }

    // Amount in the snapshot's currency, unrounded.
    protected sealed record SnapshotHistoryEntry(string OrganizationId, DateTime CreatedDate, decimal Amount);

    protected sealed record SnapshotPeriods
    {
        public DateTime Now { get; init; }
        public DateTime Today { get; init; }
        public DateTime Last90From { get; init; }
        public DateTime Prev90From { get; init; }
        public DateTime Prev90To { get; init; }
        public DateTime YearStart { get; init; }
        public DateTime LastYearStart { get; init; }
        public DateTime LastYearSameDay { get; init; }
        public DateTime Last12MonthsFrom { get; init; }
        public DateTime MonthlyFrom { get; init; }
        public DateTime HistoryFrom { get; init; }

        // Day-aligned in UTC, adjoining windows a millisecond apart; "now" is rounded up so rebuilds reuse cached statistics.
        public static SnapshotPeriods Create(DateTime now)
        {
            var today = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
            var monthStart = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var quarterHour = TimeSpan.FromMinutes(15).Ticks;
            var roundedNow = new DateTime((now.Ticks + quarterHour - 1) / quarterHour * quarterHour, DateTimeKind.Utc);
            var last90From = SalesRepSiteSignalsReader.WindowStart(now, QuarterDays);

            return new SnapshotPeriods
            {
                Now = roundedNow,
                Today = today,
                Last90From = last90From,
                Prev90From = last90From.AddDays(-QuarterDays),
                Prev90To = last90From.AddMilliseconds(-1),
                YearStart = new DateTime(today.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                LastYearStart = new DateTime(today.Year - 1, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                LastYearSameDay = roundedNow.AddYears(-1),
                Last12MonthsFrom = today.AddMonths(-12),
                MonthlyFrom = monthStart.AddMonths(-(MonthlyMonths - 1)),
                HistoryFrom = today.AddMonths(-HistoryMonths),
            };
        }
    }
}
