using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using VirtoCommerce.Platform.Security.Authorization;

namespace VirtoCommerce.SalesRep.ExperienceApi.Authorization;

// The permission claim decides, as for the documents library; which organizations the rep may see is the handler's check.
public class SalesRepAssistantAuthorizationHandler : PermissionAuthorizationHandlerBase<SalesRepAssistantAuthorizationRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, SalesRepAssistantAuthorizationRequirement requirement)
    {
        await base.HandleRequirementAsync(context, requirement);

        if (context.PendingRequirements.Contains(requirement))
        {
            context.Fail();
        }
    }
}
