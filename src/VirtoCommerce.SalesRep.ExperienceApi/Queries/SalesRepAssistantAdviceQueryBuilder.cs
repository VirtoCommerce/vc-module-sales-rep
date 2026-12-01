using System.Linq;
using System.Threading.Tasks;
using GraphQL;
using Microsoft.AspNetCore.Authorization;
using VirtoCommerce.SalesRep.Core;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.ExperienceApi.Authorization;
using VirtoCommerce.SalesRep.ExperienceApi.Schemas;
using VirtoCommerce.Xapi.Core.Extensions;

namespace VirtoCommerce.SalesRep.ExperienceApi.Queries;

public class SalesRepAssistantAdviceQueryBuilder : SalesRepQueryBuilder<SalesRepAssistantAdviceQuery, SalesRepAssistantAdvice, SalesRepAssistantAdviceType>
{
    protected override string Name => "salesRepAssistantAdvice";

    public SalesRepAssistantAdviceQueryBuilder(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    protected override async Task BeforeMediatorSend(IResolveFieldContext<object> context, SalesRepAssistantAdviceQuery request)
    {
        await base.BeforeMediatorSend(context, request);

        await Authorize(context, request, new SalesRepAssistantAuthorizationRequirement(ModuleConstants.Security.Permissions.Assistant));

        if (!ModuleConstants.Assistant.Goals.All.Contains(request.Goal))
        {
            throw new ExecutionError($"Unknown goal '{request.Goal}'. Expected one of: {string.Join(", ", ModuleConstants.Assistant.Goals.All)}.")
            {
                Code = "INVALID_GOAL",
            };
        }

        context.CopyArgumentsToUserContext();
    }
}
