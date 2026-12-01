using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

// The model's structured output before the server validates it and maps the customer refs back.
public class SalesRepAssistantAnswer
{
    public string Summary { get; set; }

    public IList<SalesRepAssistantAnswerStep> Recommendations { get; set; } = [];

    public IList<string> MissingData { get; set; } = [];
}
