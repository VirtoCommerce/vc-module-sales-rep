using System.Collections.Generic;
using System.Threading.Tasks;
using VirtoCommerce.SalesRep.Core.Models;
using VirtoCommerce.SalesRep.Core.Models.Assistant;

namespace VirtoCommerce.SalesRep.Core.Services.Statistics;

public interface ISalesRepOrderHistoryService
{
    // One row per order the statistics count, for every organization in one query: the per-customer order rhythm.
    Task<IList<SalesRepOrderHistoryEntry>> GetOrderHistoryAsync(SalesRepScopeCriteria criteria);
}
