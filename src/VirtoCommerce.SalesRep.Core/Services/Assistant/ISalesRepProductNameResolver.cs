using System.Collections.Generic;
using System.Threading.Tasks;

namespace VirtoCommerce.SalesRep.Core.Services.Assistant;

public interface ISalesRepProductNameResolver
{
    // One batched lookup in the store's catalog; a code that is unknown or ambiguous is absent from the result.
    Task<IDictionary<string, string>> GetProductNamesAsync(string storeId, IList<string> productCodes);
}
