using System;
using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepSiteSignalsCriteria
{
    public string StoreId { get; set; }

    // The customers read one by one.
    public IList<string> OrganizationIds { get; set; } = [];

    // Every served organization, for the book's grouped search terms; empty in customer scope.
    public IList<string> BookOrganizationIds { get; set; } = [];

    public int BookSearchTermsTake { get; set; }

    public DateTime Now { get; set; }

    public int SearchTermsTake { get; set; }

    public int ViewedProductsTake { get; set; }
}
