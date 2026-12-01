using System;
using VirtoCommerce.AnalyticsModule.Core.Models;

namespace VirtoCommerce.SalesRep.Core.Extensions;

public static class AnalyticsSubjectSummaryExtensions
{
    // The store keeps a search's result count as the event value; null when it kept none.
    public static int? GetMinResults(this AnalyticsSubjectSummary summary)
    {
        return summary.MinValue == null ? null : (int)Math.Clamp(summary.MinValue.Value, 0m, int.MaxValue);
    }
}
