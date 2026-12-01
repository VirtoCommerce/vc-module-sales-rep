using System;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepOrderHistoryEntry
{
    public string OrganizationId { get; set; }

    public DateTime CreatedDate { get; set; }

    public string Currency { get; set; }

    public decimal Total { get; set; }
}
