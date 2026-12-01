namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantRequest
{
    public string UserId { get; set; }

    // The caller's contact id, which task ownership keys on.
    public string MemberId { get; set; }

    public string StoreId { get; set; }

    public string Goal { get; set; }

    public string OrganizationId { get; set; }

    public string CultureName { get; set; }

    public string CurrencyCode { get; set; }

    public bool Refresh { get; set; }
}
