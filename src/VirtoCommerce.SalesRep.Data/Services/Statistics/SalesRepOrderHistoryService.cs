using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using VirtoCommerce.OrdersModule.Data.Model;
using VirtoCommerce.OrdersModule.Data.Repositories;
using VirtoCommerce.Platform.Core.Caching;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.SalesRep.Core;
using VirtoCommerce.SalesRep.Core.Models;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services.Statistics;

namespace VirtoCommerce.SalesRep.Data.Services.Statistics;

public class SalesRepOrderHistoryService : ISalesRepOrderHistoryService
{
    private readonly Func<IOrderRepository> _orderRepositoryFactory;
    private readonly IPlatformMemoryCache _platformMemoryCache;
    private readonly ISettingsManager _settingsManager;

    public SalesRepOrderHistoryService(
        Func<IOrderRepository> orderRepositoryFactory,
        IPlatformMemoryCache platformMemoryCache,
        ISettingsManager settingsManager)
    {
        _orderRepositoryFactory = orderRepositoryFactory;
        _platformMemoryCache = platformMemoryCache;
        _settingsManager = settingsManager;
    }

    public virtual Task<IList<SalesRepOrderHistoryEntry>> GetOrderHistoryAsync(SalesRepScopeCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        return StatisticsCache.GetOrCreateAsync(
            _platformMemoryCache, _settingsManager, ModuleConstants.Settings.Caching.Families.Order,
            GetType(), nameof(GetOrderHistoryAsync), criteria,
            () => ComputeOrderHistoryAsync(criteria));
    }

    private async Task<IList<SalesRepOrderHistoryEntry>> ComputeOrderHistoryAsync(SalesRepScopeCriteria criteria)
    {
        using var repository = _orderRepositoryFactory();

        var rows = await BuildQuery(repository, criteria)
            .Select(x => new { x.OrganizationId, x.CreatedDate, x.Currency, x.Total })
            .ToListAsync();

        return rows
            .Select(x =>
            {
                var entry = AbstractTypeFactory<SalesRepOrderHistoryEntry>.TryCreateInstance();
                entry.OrganizationId = x.OrganizationId;
                entry.CreatedDate = x.CreatedDate;
                entry.Currency = x.Currency;
                entry.Total = x.Total;
                return entry;
            })
            .ToList();
    }

    protected virtual IQueryable<CustomerOrderEntity> BuildQuery(IOrderRepository repository, SalesRepScopeCriteria criteria)
    {
        return repository.CustomerOrders
            .ApplyRepScope(criteria.OrganizationIds, criteria.CustomerId, criteria.StoreId)
            .ApplyPeriod(criteria.FromDate, criteria.ToDate);
    }
}
