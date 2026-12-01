namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantSearchTermFigure
{
    // Customer-typed text: cut and stripped of control characters, and only ever a JSON string value.
    public string Term { get; set; }

    public int Count { get; set; }

    public int? LastDaysAgo { get; set; }

    // The smallest result count seen for the term; 0 means it once found nothing. Platform source only.
    public int? MinResults { get; set; }
}
