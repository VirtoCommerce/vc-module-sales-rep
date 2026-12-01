using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantCustomerOrders
{
    public int Count24m { get; set; }

    public int? LastOrderDaysAgo { get; set; }

    public int? MedianGapDays { get; set; }

    public int? LongestGapDays { get; set; }

    // The last six gaps between order days, oldest first.
    public IList<int> RecentGapsDays { get; set; } = [];

    public decimal? LargestOrder12m { get; set; }

    public SalesRepAssistantCountTotal Ytd { get; set; }

    public SalesRepAssistantCountTotal LastYearSameDays { get; set; }

    // True when the rep was assigned after January 1 of last year, so LastYearSameDays covers only part of the relationship.
    public bool LastYearPartial { get; set; }

    public decimal? Average12m { get; set; }

    // Customer scope only.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IList<SalesRepAssistantMonth> Monthly { get; set; }
}
