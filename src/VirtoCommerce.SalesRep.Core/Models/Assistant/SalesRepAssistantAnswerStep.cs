using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantAnswerStep
{
    public string Title { get; set; }

    public string Action { get; set; }

    public string Reason { get; set; }

    public string Confidence { get; set; }

    public string CustomerRef { get; set; }

    public IList<SalesRepAssistantEvidence> Evidence { get; set; } = [];

    public IList<string> Rules { get; set; } = [];
}
