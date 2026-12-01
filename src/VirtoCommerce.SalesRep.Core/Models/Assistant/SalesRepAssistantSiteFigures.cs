namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantSiteFigures
{
    public int VisitsLast30d { get; set; }

    public int VisitsPrev30d { get; set; }

    public int? LastVisitDaysAgo { get; set; }

    public int SearchesLast30d { get; set; }

    public int ProductViewsLast30d { get; set; }
}
