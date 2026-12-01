using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepSiteSignalsResult
{
    public string ActivitySource { get; set; }

    // A customer whose read failed is missing here and listed in FailedOrganizationIds.
    public IDictionary<string, SalesRepSiteSignals> ByOrganization { get; set; } = new Dictionary<string, SalesRepSiteSignals>();

    public IList<string> FailedOrganizationIds { get; set; } = [];

    public IList<SalesRepSearchTerm> BookSearchTerms { get; set; } = [];

    public bool BookSearchTermsFailed { get; set; }
}
