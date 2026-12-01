using System.Collections.Generic;

namespace VirtoCommerce.SalesRep.Core.Models.Assistant;

public class SalesRepAssistantBook
{
    public int Customers { get; set; }

    public SalesRepAssistantOrderFigures OrdersLast90d { get; set; }

    public SalesRepAssistantOrderFigures OrdersPrev90d { get; set; }

    public SalesRepAssistantOrderFigures OrdersYtd { get; set; }

    public SalesRepAssistantOrderFigures OrdersLastYearSameDays { get; set; }

    public IList<SalesRepAssistantMonth> Monthly { get; set; } = [];

    public int OrderingCustomersLast90d { get; set; }

    public decimal? LargestOrderLast90d { get; set; }

    public int OpenCartUnits { get; set; }

    // The rep's overdue tasks in this store; null when TaskManagement is absent.
    public int? OverdueTasks { get; set; }

    // Top terms across every served organization in the activity window.
    public IList<SalesRepAssistantSearchTermFigure> SearchTerms { get; set; } = [];
}
