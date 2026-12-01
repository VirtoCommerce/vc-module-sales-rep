using System.Collections.Generic;
using VirtoCommerce.CustomerModule.Core.Model;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepSnapshotCriteria
{
    public string UserId { get; set; }

    public string MemberId { get; set; }

    public string StoreId { get; set; }

    public string CurrencyCode { get; set; }

    // The customers are ranked for it.
    public string Goal { get; set; }

    // Null for the rep's whole book.
    public string OrganizationId { get; set; }

    // The caller's granting memberships in scope, already resolved by the caller.
    public IList<OrganizationMembership> Memberships { get; set; } = [];
}
