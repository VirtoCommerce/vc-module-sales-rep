using System.Collections.Generic;
using GraphQL;
using GraphQL.Types;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.ExperienceApi.Extensions;
using VirtoCommerce.Xapi.Core.BaseQueries;
using VirtoCommerce.Xapi.Core.Extensions;

namespace VirtoCommerce.SalesRep.ExperienceApi.Queries;

public class SalesRepAssistantAdviceQuery : Query<SalesRepAssistantAdvice>
{
    public string StoreId { get; set; }

    public string Goal { get; set; }

    public string OrganizationId { get; set; }

    public string CultureName { get; set; }

    public string CurrencyCode { get; set; }

    public bool Refresh { get; set; }

    public string UserId { get; set; }

    public string MemberId { get; set; }

    public override IEnumerable<QueryArgument> GetArguments()
    {
        yield return Argument<NonNullGraphType<StringGraphType>>(nameof(StoreId), "Store whose figures to analyse.");
        yield return Argument<NonNullGraphType<StringGraphType>>(nameof(Goal), "repeat-orders | average-order-value | win-back | search-gaps.");
        yield return Argument<StringGraphType>(nameof(OrganizationId), "One customer to analyse; omit for the rep's whole book.");
        yield return Argument<StringGraphType>(nameof(CultureName), "Language of the answer (\"de-DE\"); defaults to the store's default language.");
        yield return Argument<StringGraphType>(nameof(CurrencyCode), "Currency of the figures; defaults to the store's default currency.");
        yield return Argument<BooleanGraphType>(nameof(Refresh), "Skip the kept answer and ask again; counted against the daily limit.");
    }

    public override void Map(IResolveFieldContext context)
    {
        StoreId = context.GetArgument<string>(nameof(StoreId));
        Goal = context.GetArgument<string>(nameof(Goal));
        OrganizationId = context.GetArgument<string>(nameof(OrganizationId));
        CultureName = context.GetArgument<string>(nameof(CultureName));
        CurrencyCode = context.GetArgument<string>(nameof(CurrencyCode));
        Refresh = context.GetArgument<bool?>(nameof(Refresh)) ?? false;
        UserId = context.GetCurrentUserId();
        MemberId = context.GetCurrentMemberId();
    }
}
