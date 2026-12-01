namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAdviceProviderRequest
{
    public string Goal { get; set; }

    // Stable across requests, so a provider can cache it.
    public string SystemPrompt { get; set; }

    // The goal block, the answer language and the snapshot JSON, in that order.
    public string UserPrompt { get; set; }

    // The JSON schema the answer must follow.
    public string OutputSchema { get; set; }
}
