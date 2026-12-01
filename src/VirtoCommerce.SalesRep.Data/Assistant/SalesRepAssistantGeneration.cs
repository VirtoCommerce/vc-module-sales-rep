using VirtoCommerce.SalesRep.Core.Models.Assistant;

namespace VirtoCommerce.SalesRep.Data.Assistant;

// Gathered while the request was alive: the call may outlive it.
public class SalesRepAssistantGeneration
{
    public string CacheKey { get; set; }

    public string UserId { get; set; }

    public bool Refresh { get; set; }

    public int CacheExpirationMinutes { get; set; }

    public int DailyRequestLimit { get; set; }

    public SalesRepAssistantAnswerContext AnswerContext { get; set; }

    public SalesRepAdviceProviderRequest ProviderRequest { get; set; }
}
