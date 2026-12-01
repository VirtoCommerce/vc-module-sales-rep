using GraphQL.DataLoader;
using GraphQL.Types;
using VirtoCommerce.CustomerModule.Core.Services;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.Xapi.Core.Schemas;

namespace VirtoCommerce.SalesRep.ExperienceApi.Schemas;

public class SalesRepAssistantRecommendationType : ExtendableGraphType<SalesRepAssistantRecommendation>
{
    public SalesRepAssistantRecommendationType(IDataLoaderContextAccessor dataLoaderContextAccessor, IMemberService memberService)
    {
        Name = "SalesRepAssistantRecommendation";

        Field(x => x.Title, nullable: false).Description("The step in a few words, plain text.");
        Field(x => x.Action, nullable: false).Description("What to do, phrased as a suggestion, plain text.");
        Field(x => x.Reason, nullable: false).Description("Why, plain text.");
        Field(x => x.Confidence, nullable: false).Description("low | medium | high.");
        Field(x => x.OrganizationId, nullable: true).Description("The customer the step is about; null for a step about the whole book.");
        this.AddOrganizationNameField(dataLoaderContextAccessor, memberService, x => x.OrganizationName, x => x.OrganizationId);
        Field<NonNullGraphType<ListGraphType<NonNullGraphType<SalesRepAssistantEvidenceType>>>>("evidence")
            .Description("The figures behind the step.")
            .Resolve(context => context.Source.Evidence);
    }
}
