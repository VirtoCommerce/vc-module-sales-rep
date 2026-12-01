namespace VirtoCommerce.SalesRep.Data.Assistant;

// From configuration, not a platform setting, so the settings API and the admin UI can never read the key.
public class SalesRepAssistantOptions
{
    public string ApiKey { get; set; }

    // The whole provider call, retries included; independent of how long the query waits.
    public int ProviderTimeoutSeconds { get; set; } = 120;

    // False keeps processing on the configured model only: a refused request then answers "unavailable".
    public bool UseFallbackModel { get; set; } = true;
}
