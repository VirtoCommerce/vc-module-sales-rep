using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.SalesRep.Tests.Infrastructure;

internal sealed class RecordingUserSessionsService : IUserSessionsService
{
    public ConcurrentQueue<string> TerminatedUserIds { get; } = new();

    public bool FailTermination { get; set; }

    public Task TerminateUserSession(string sessionId) => Task.CompletedTask;

    public Task TerminateUserSessionGroup(string sessionGroupId) => Task.CompletedTask;

    public Task TerminateAllUserSessions(string userId)
    {
        TerminatedUserIds.Enqueue(userId);

        return Task.CompletedTask;
    }

    public Task TerminateAllUserSessionsOrThrow(string userId)
    {
        if (FailTermination)
        {
            throw new InvalidOperationException("The token server is not available.");
        }

        return TerminateAllUserSessions(userId);
    }

    public Task TerminateUserSessions(TerminateUserSessionsRequest request) => Task.CompletedTask;
}
