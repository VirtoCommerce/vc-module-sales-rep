using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VirtoCommerce.SalesRep.Core.Services.Assistant;

namespace VirtoCommerce.SalesRep.ExperienceApi.Services;

public class SalesRepProductNameResolver : ISalesRepProductNameResolver
{
    private readonly ISalesRepProductResolver _productResolver;

    public SalesRepProductNameResolver(ISalesRepProductResolver productResolver)
    {
        _productResolver = productResolver;
    }

    public virtual async Task<IDictionary<string, string>> GetProductNamesAsync(string storeId, IList<string> productCodes)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var rows = (productCodes ?? [])
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(x => new ProductRow { Code = x })
            .ToList();
        if (rows.Count == 0)
        {
            return result;
        }

        await _productResolver.ResolveAsync(rows, storeId, x => x.Code, (row, product) => row.Name = product.Name);

        foreach (var row in rows.Where(x => !string.IsNullOrEmpty(x.Name)))
        {
            result[row.Code] = row.Name;
        }

        return result;
    }

    private sealed class ProductRow
    {
        public string Code { get; init; }

        public string Name { get; set; }
    }
}
