using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantCustomer
{
    public string Ref { get; set; }

    public int? AssignedDaysAgo { get; set; }

    public SalesRepAssistantCustomerOrders Orders { get; set; }

    // One of ModuleConstants.Assistant.SiteStatuses.
    public string SiteStatus { get; set; }

    // Null unless SiteStatus is read.
    public SalesRepAssistantSiteFigures Site { get; set; }

    public IList<SalesRepAssistantSearchTermFigure> SearchTerms { get; set; } = [];

    public IList<SalesRepAssistantViewedProductFigure> ViewedProducts { get; set; } = [];

    // Null when the customer was not among those read.
    public int? OpenCartUnits { get; set; }
}
