using System.Threading.Tasks;
using VirtoCommerce.SalesRep.Core.Models.Assistant;

namespace VirtoCommerce.SalesRep.Core.Services.Assistant;

public interface ISalesRepSnapshotService
{
    Task<SalesRepAssistantSnapshot> GetSnapshotAsync(SalesRepSnapshotCriteria criteria);
}
