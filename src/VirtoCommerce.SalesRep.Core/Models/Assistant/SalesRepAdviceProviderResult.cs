namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAdviceProviderResult
{
    // Ok or Unavailable from ModuleConstants.Assistant.Statuses.
    public string Status { get; set; }

    // One of ModuleConstants.Assistant.UnavailableReasons when Status is Unavailable.
    public string Reason { get; set; }

    // The structured answer as JSON text; set only when Status is Ok.
    public string AnswerJson { get; set; }

    public string Model { get; set; }

    public long? InputTokens { get; set; }

    public long? OutputTokens { get; set; }

    public long? CacheReadInputTokens { get; set; }

    public long? CacheCreationInputTokens { get; set; }

    // For the log only, never for the client.
    public string Detail { get; set; }
}
