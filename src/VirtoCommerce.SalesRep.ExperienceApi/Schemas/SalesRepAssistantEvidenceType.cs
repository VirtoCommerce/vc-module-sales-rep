using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.SalesRep.ExperienceApi.Schemas;

public class SalesRepAssistantEvidenceType : ExtendableGraphType<SalesRepAssistantEvidence>
{
    public SalesRepAssistantEvidenceType()
    {
        Name = "SalesRepAssistantEvidence";

        Field(x => x.Metric, nullable: false).Description("The figure id: customers, assigned, order_count, order_total, average_order_value, largest_order, last_order, order_gap, ytd_vs_last_year, visits, searches, search_no_results, product_views, open_cart, overdue_tasks.");
        Field(x => x.Value, nullable: false).Description("The figure as the assistant quotes it, plain text in the answer language.");
        Field(x => x.Period, nullable: true).Description("The period the figure covers, plain text in the answer language.");
    }
}
