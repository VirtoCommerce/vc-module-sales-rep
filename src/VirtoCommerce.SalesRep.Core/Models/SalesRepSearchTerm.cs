using System;

namespace VirtoCommerce.SalesRep.Core.Models;

public class SalesRepSearchTerm
{
    public string Term { get; set; }

    public int Count { get; set; }

    public DateTime? LastSearchedDate { get; set; }

    // The smallest result count recorded for the term; 0 means a search that found nothing. Null when the source has none.
    public int? MinResults { get; set; }
}
