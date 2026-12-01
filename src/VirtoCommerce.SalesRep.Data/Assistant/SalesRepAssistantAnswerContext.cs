using System;
using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Data.Assistant;

public class SalesRepAssistantAnswerContext
{
    public string Goal { get; set; }

    public string ActivitySource { get; set; }

    // Set in customer scope: every step is about this customer.
    public string CustomerOrganizationId { get; set; }

    public IDictionary<string, string> OrganizationIdsByRef { get; set; } = new Dictionary<string, string>();

    public DateTime GeneratedAt { get; set; }
}
