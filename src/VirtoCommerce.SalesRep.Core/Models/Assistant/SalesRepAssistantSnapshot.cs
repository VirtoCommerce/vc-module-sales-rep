using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

// The model's input: no names, emails or phones; customers are refs only the unserialized OrganizationIdsByRef maps back.
public class SalesRepAssistantSnapshot
{
    public string AsOf { get; set; }

    public string Currency { get; set; }

    public string Scope { get; set; }

    public string OrderScope { get; set; }

    public string ActivitySource { get; set; }

    public int ActivityWindowDays { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SalesRepAssistantBook Book { get; set; }

    public IList<SalesRepAssistantCustomer> Customers { get; set; } = [];

    public int OmittedCustomers { get; set; }

    public IList<string> Notes { get; set; } = [];

    // Search terms that should be here could not be read, so an empty list does not mean "nothing searched".
    [JsonIgnore]
    public bool SearchTermsFailed { get; set; }

    [JsonIgnore]
    public IDictionary<string, string> OrganizationIdsByRef { get; set; } = new Dictionary<string, string>();
}
