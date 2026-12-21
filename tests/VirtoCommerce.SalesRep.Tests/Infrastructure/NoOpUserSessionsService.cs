using System.Threading.Tasks;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.SalesRep.Tests.Infrastructure;

internal sealed class NoOpUserSessionsService : IUserSessionsService
{
    public Task TerminateUserSession(string sessionId) => Task.CompletedTask;

    public Task TerminateUserSessionGroup(string sessionGroupId) => Task.CompletedTask;

    public Task TerminateAllUserSessions(string userId) => Task.CompletedTask;

    public Task TerminateUserSessions(TerminateUserSessionsRequest request) => Task.CompletedTask;
}
