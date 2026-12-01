using System.Threading;
using System.Threading.Tasks;
using VirtoCommerce.SalesRep.Core.Models.Assistant;

namespace VirtoCommerce.SalesRep.Core.Services.Assistant;

public interface ISalesRepAssistantService
{
    /// <summary>Null when the caller serves no organization in scope, as the other hub reads answer.</summary>
    Task<SalesRepAssistantAdvice> GetAdviceAsync(SalesRepAssistantRequest request, CancellationToken cancellationToken = default);
}
