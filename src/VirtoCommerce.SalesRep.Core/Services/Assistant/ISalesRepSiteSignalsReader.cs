using System.Threading.Tasks;
using VirtoCommerce.SalesRep.Core.Models.Assistant;

namespace VirtoCommerce.SalesRep.Core.Services.Assistant;

// The platform's own analytics store only, never Google Analytics; a failing read reports the customer as failed, never throws.
public interface ISalesRepSiteSignalsReader
{
    /// <summary>One of <see cref="ModuleConstants.Assistant.ActivitySources"/>.</summary>
    Task<string> GetActivitySourceAsync(string storeId);

    Task<SalesRepSiteSignalsResult> ReadAsync(SalesRepSiteSignalsCriteria criteria);
}
