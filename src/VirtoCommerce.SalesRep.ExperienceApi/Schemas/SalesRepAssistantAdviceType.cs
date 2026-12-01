using GraphQL.Types;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.SalesRep.ExperienceApi.Schemas;

public class SalesRepAssistantAdviceType : ExtendableGraphType<SalesRepAssistantAdvice>
{
    public SalesRepAssistantAdviceType()
    {
        Name = "SalesRepAssistantAdvice";

        Field(x => x.Status, nullable: false).Description("ok | pending (still being produced: ask again) | no_data | limit_reached | unavailable (the cause is in the server log).");
        Field(x => x.Goal, nullable: false).Description("The goal the advice is for.");
        Field(x => x.GeneratedAt, nullable: true).Description("When the answer was produced (UTC); a kept answer keeps its original time.");
        Field(x => x.IsCached, nullable: false).Description("Whether this is a kept answer rather than a fresh one.");
        Field(x => x.ActivitySource, nullable: false).Description("Where the tracked activity came from: platform | none.");
        Field(x => x.Summary, nullable: true).Description("The situation in a few sentences, plain text; null unless status is ok.");
        Field<NonNullGraphType<ListGraphType<NonNullGraphType<SalesRepAssistantRecommendationType>>>>("recommendations")
            .Description("At most three next steps.")
            .Resolve(context => context.Source.Recommendations);
        Field<NonNullGraphType<ListGraphType<NonNullGraphType<StringGraphType>>>>("missingData")
            .Description("What the assistant lacked, plain text in the answer language.")
            .Resolve(context => context.Source.MissingData);
    }
}
