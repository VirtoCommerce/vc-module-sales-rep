using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantRecommendation
{
    public string Title { get; set; }

    public string Action { get; set; }

    public string Reason { get; set; }

    public string Confidence { get; set; }

    public string OrganizationId { get; set; }

    public string OrganizationName { get; set; }

    public IList<SalesRepAssistantEvidence> Evidence { get; set; } = [];
}
