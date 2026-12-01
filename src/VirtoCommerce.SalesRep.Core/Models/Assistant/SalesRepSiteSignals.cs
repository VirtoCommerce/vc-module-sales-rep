using System;
using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

// Raw, as the store reports it: the snapshot turns it into days-ago figures and sanitizes the customer-typed text.
public class SalesRepSiteSignals
{
    public int VisitsLast30d { get; set; }

    public int VisitsPrev30d { get; set; }

    public DateTime? LastVisit { get; set; }

    public int SearchesLast30d { get; set; }

    public int ProductViewsLast30d { get; set; }

    public IList<SalesRepSearchTerm> SearchTerms { get; set; } = [];

    public IList<SalesRepBrowsedProduct> ViewedProducts { get; set; } = [];
}
