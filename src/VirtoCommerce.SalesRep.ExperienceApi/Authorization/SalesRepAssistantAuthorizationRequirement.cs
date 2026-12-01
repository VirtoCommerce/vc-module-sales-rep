using VirtoCommerce.Platform.Security.Authorization;

namespace VirtoCommerce.SalesRep.ExperienceApi.Authorization;

public class SalesRepAssistantAuthorizationRequirement : PermissionAuthorizationRequirement
{
    public SalesRepAssistantAuthorizationRequirement(string permission)
        : base(permission)
    {
    }
}
