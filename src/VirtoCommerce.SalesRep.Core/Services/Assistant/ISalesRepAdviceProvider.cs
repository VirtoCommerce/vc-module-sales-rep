using System.Threading;
using System.Threading.Tasks;
using VirtoCommerce.SalesRep.Core.Models.Assistant;

namespace VirtoCommerce.SalesRep.Core.Services.Assistant;

// Register another implementation to change provider; the snapshot, validation, limits and caching stay as they are.
public interface ISalesRepAdviceProvider
{
    /// <summary>False without credentials; the assistant then answers "unavailable" and never calls out.</summary>
    bool IsConfigured { get; }

    // Never throws for a provider failure; outlives the request, so it must not depend on request-scoped services.
    Task<SalesRepAdviceProviderResult> GetAdviceAsync(SalesRepAdviceProviderRequest request, CancellationToken cancellationToken);
}
