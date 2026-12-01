namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantViewedProductFigure
{
    public string Sku { get; set; }

    public string Name { get; set; }

    public int Views { get; set; }

    public int? LastDaysAgo { get; set; }
}
