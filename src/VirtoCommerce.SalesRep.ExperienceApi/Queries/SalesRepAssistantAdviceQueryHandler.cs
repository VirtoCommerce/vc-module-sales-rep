using System.Threading;
using System.Threading.Tasks;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using VirtoCommerce.SalesRep.Core.Services;
using VirtoCommerce.SalesRep.Core.Services.Assistant;
using VirtoCommerce.SalesRep.ExperienceApi.Services;
using VirtoCommerce.Xapi.Core.Infrastructure;

namespace VirtoCommerce.SalesRep.ExperienceApi.Queries;

public class SalesRepAssistantAdviceQueryHandler : SalesRepQueryHandlerBase, IQueryHandler<SalesRepAssistantAdviceQuery, SalesRepAssistantAdvice>
{
    private readonly ISalesRepAssistantService _assistantService;
    private readonly ISalesRepCurrencyResolver _currencyResolver;

    public SalesRepAssistantAdviceQueryHandler(
        ISalesRepOrganizationAccessService organizationAccessService,
        ISalesRepAssistantService assistantService,
        ISalesRepCurrencyResolver currencyResolver)
        : base(organizationAccessService)
    {
        _assistantService = assistantService;
        _currencyResolver = currencyResolver;
    }

    public virtual async Task<SalesRepAssistantAdvice> Handle(SalesRepAssistantAdviceQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.UserId))
        {
            return null;
        }

        var assistantRequest = AbstractTypeFactory<SalesRepAssistantRequest>.TryCreateInstance();
        assistantRequest.UserId = request.UserId;
        assistantRequest.MemberId = request.MemberId;
        assistantRequest.StoreId = request.StoreId;
        assistantRequest.Goal = request.Goal;
        assistantRequest.OrganizationId = request.OrganizationId;
        assistantRequest.CultureName = request.CultureName;
        assistantRequest.CurrencyCode = await _currencyResolver.ResolveCurrencyCodeAsync(request.CurrencyCode, request.StoreId);
        assistantRequest.Refresh = request.Refresh;

        return await _assistantService.GetAdviceAsync(assistantRequest, cancellationToken);
    }
}
