using System;
using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantAdvice
{
    public string Status { get; set; }

    public string Goal { get; set; }

    public DateTime? GeneratedAt { get; set; }

    public bool IsCached { get; set; }

    public string ActivitySource { get; set; }

    public string Summary { get; set; }

    public IList<SalesRepAssistantRecommendation> Recommendations { get; set; } = [];

    public IList<string> MissingData { get; set; } = [];
}
