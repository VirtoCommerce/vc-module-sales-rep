using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using VirtoCommerce.OrdersModule.Data.Model;
using VirtoCommerce.SalesRep.Core.Services.Assistant;
using VirtoCommerce.SalesRep.Data.Assistant;
using VirtoCommerce.SalesRep.Data.Assistant.Anthropic;
using VirtoCommerce.SalesRep.Tests.ComponentTests.Infrastructure;
using VirtoCommerce.SalesRep.Tests.Infrastructure;
using VirtoCommerce.SalesRep.Tests.UnitTests.Assistant;
using Xunit;
using AssistantSettings = VirtoCommerce.SalesRep.Core.ModuleConstants.Settings.Assistant;
using Permissions = VirtoCommerce.SalesRep.Core.ModuleConstants.Security.Permissions;

namespace VirtoCommerce.SalesRep.Tests.ComponentTests;

// The real scoped schema, snapshot and statistics over SQLite, with a fake model in place of Claude.
[Trait("Category", "Component")]
public class SalesRepAssistantAdviceGraphQlTests
{
    private static readonly string[] AssistantPermission = [Permissions.Assistant];

    private readonly FakeAdviceProvider _provider = new();

    public SalesRepAssistantAdviceGraphQlTests()
    {
        _provider.Answer = _ => FakeAdviceProvider.Ok(
            """{ "summary": "One customer is due.", "recommendations": [ { "title": "Call", "action": "Call them this week", "reason": "Their usual gap has passed", "confidence": "medium", "customerRef": "C1", "evidence": [ { "metric": "last_order", "value": "40 days", "period": null } ], "rules": [ "R1" ] } ], "missingData": [] }""");
    }

    [Fact]
    public async Task CustomerAdvice_MapsTheRefBackToTheOrganizationAndItsName()
    {
        using var ctx = CreateContext();
        var rep = await SeedBookAsync(ctx);

        var json = await ctx.ExecuteGraphQlAsync(
            """
            query {
              salesRepAssistantAdvice(storeId: "B2B-store", goal: "repeat-orders", organizationId: "org-2", cultureName: "de-DE") {
                status goal generatedAt isCached activitySource summary missingData
                recommendations { title action reason confidence organizationId organizationName evidence { metric value period } }
              }
            }
            """,
            userId: rep.UserId, permissions: AssistantPermission, memberId: rep.Id);

        var node = SalesRepTestContext.Node(json, "salesRepAssistantAdvice");
        node.GetProperty("status").GetString().Should().Be("ok");
        node.GetProperty("goal").GetString().Should().Be("repeat-orders");
        node.GetProperty("isCached").GetBoolean().Should().BeFalse();
        node.GetProperty("activitySource").GetString().Should().Be("none");
        node.GetProperty("summary").GetString().Should().Be("One customer is due.");

        var step = node.GetProperty("recommendations")[0];
        step.GetProperty("organizationId").GetString().Should().Be("org-2");
        step.GetProperty("organizationName").GetString().Should().Be("org-2");
        step.GetProperty("evidence")[0].GetProperty("metric").GetString().Should().Be("last_order");

        _provider.LastRequest.UserPrompt.Should().Contain("Answer language: de-DE").And.NotContain("org-2");
    }

    [Fact]
    public async Task WithoutThePermission_IsAnAuthorizationError_WithNoData()
    {
        using var ctx = CreateContext();
        var rep = await SeedBookAsync(ctx);

        var json = await ctx.ExecuteGraphQlAsync(Query("goal: \"repeat-orders\""), userId: rep.UserId, permissions: [Permissions.Access]);

        json.Should().Contain("\"errors\"").And.NotContain("\"status\"");
        _provider.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Anonymous_IsDenied()
    {
        using var ctx = CreateContext();
        await SeedBookAsync(ctx);

        var json = await ctx.ExecuteGraphQlAnonymousAsync(Query("goal: \"repeat-orders\""));

        json.Should().Contain("\"errors\"");
        _provider.Calls.Should().Be(0);
    }

    [Fact]
    public async Task UnknownGoal_IsAValidationError()
    {
        using var ctx = CreateContext();
        var rep = await SeedBookAsync(ctx);

        var json = await ctx.ExecuteGraphQlAsync(Query("goal: \"sell-more\""), userId: rep.UserId, permissions: AssistantPermission);

        json.Should().Contain("INVALID_GOAL");
    }

    [Fact]
    public async Task OrganizationNotServed_OrAStoreTheRepMayNotName_IsNull()
    {
        using var ctx = CreateContext();
        var rep = await SeedBookAsync(ctx);
        await ctx.SeedOrganizationsAsync("org-other");

        var notServed = await ctx.ExecuteGraphQlAsync(Query("goal: \"win-back\", organizationId: \"org-other\""), userId: rep.UserId, permissions: AssistantPermission);
        var otherStore = await ctx.ExecuteGraphQlAsync(Query("goal: \"win-back\"", storeId: SalesRepTestContext.OtherStoreId), userId: rep.UserId, permissions: AssistantPermission);

        notServed.Should().Contain("\"salesRepAssistantAdvice\":null").And.NotContain("\"errors\"");
        otherStore.Should().Contain("\"salesRepAssistantAdvice\":null").And.NotContain("\"errors\"");
        _provider.Calls.Should().Be(0);
    }

    [Fact]
    public async Task SettingOff_IsUnavailable_NotAnError()
    {
        using var ctx = CreateContext();
        var rep = await SeedBookAsync(ctx, enable: false);

        var json = await ctx.ExecuteGraphQlAsync(Query("goal: \"repeat-orders\""), userId: rep.UserId, permissions: AssistantPermission);

        var node = SalesRepTestContext.Node(json, "salesRepAssistantAdvice");
        node.GetProperty("status").GetString().Should().Be("unavailable");
        node.GetProperty("recommendations").GetArrayLength().Should().Be(0);
        _provider.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(20, 10)]
    public async Task BookSnapshot_ReadsTheStoresItNeedsOnce(int customers, int detailed)
    {
        using var ctx = CreateContext();
        var organizations = Enumerable.Range(1, customers).Select(x => $"org-{x}").ToArray();
        await ctx.SeedOrganizationsAsync(organizations);
        var rep = await ctx.CreateRepAsync("Jane", "Rep", "jane@test.com", organizations);
        var today = DateTime.UtcNow.Date;
        foreach (var organization in organizations)
        {
            SeedOrder(ctx, $"{organization}-a", organization, 100m, today.AddDays(-60));
            SeedOrder(ctx, $"{organization}-b", organization, 200m, today.AddDays(-30));
        }

        await EnableAsync(ctx);

        ctx.Sql.Clear();
        var json = await ctx.ExecuteGraphQlAsync(Query("goal: \"repeat-orders\""), userId: rep.UserId, permissions: AssistantPermission, memberId: rep.Id);

        SalesRepTestContext.Node(json, "salesRepAssistantAdvice").GetProperty("status").GetString().Should().Be("ok");

        // Only the stores the snapshot itself reads: the sign-in, store and settings reads depend on unrelated warm caches.
        var reads = ctx.Sql.All()
            .Where(x => x.Text.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) && !x.Text.Contains("sqlite_master"))
            .GroupBy(x => x.Context?.Name ?? "unknown")
            .ToDictionary(g => g.Key, g => g.Count());
        var breakdown = string.Join(", ", reads.Select(x => $"{x.Key}={x.Value}"));

        // Four book periods, three per-customer periods (grouped), the order rhythm and the ordering customers.
        reads.GetValueOrDefault("OrderDbContext").Should().Be(9, breakdown);
        reads.GetValueOrDefault("CartDbContext").Should().Be(1 + detailed, breakdown);
        reads.GetValueOrDefault("TaskManagementDbContext").Should().Be(1, breakdown);
        // Memberships and currencies sit behind the platform's static cache regions, which parallel tests expire: a bound, not a count.
        reads.GetValueOrDefault("CustomerDbContext").Should().BeLessThanOrEqualTo(2, breakdown);
        reads.GetValueOrDefault("CoreDbContext").Should().BeLessThanOrEqualTo(3, breakdown);
    }

    // The module's own registrations: Claude by default, a singleton, and silent without a configured key.
    [Fact]
    public async Task DefaultProvider_WithoutAnApiKey_AnswersUnavailableAndCallsNothing()
    {
        using var ctx = SalesRepTestContext.Create();
        var rep = await SeedBookAsync(ctx);

        var provider = ctx.GetRequiredService<ISalesRepAdviceProvider>();
        provider.Should().BeOfType<AnthropicAdviceProvider>();
        provider.IsConfigured.Should().BeFalse();
        ctx.GetRequiredService<ISalesRepAdviceProvider>().Should().BeSameAs(provider);

        var json = await ctx.ExecuteGraphQlAsync(Query("goal: \"repeat-orders\""), userId: rep.UserId, permissions: AssistantPermission);

        SalesRepTestContext.Node(json, "salesRepAssistantAdvice").GetProperty("status").GetString().Should().Be("unavailable");
    }

    [Fact]
    public async Task Prompts_AreEmbedded_AndNotEmpty()
    {
        var source = new SalesRepAssistantPromptSource();

        foreach (var name in new[] { "system", "goal.repeat-orders", "goal.average-order-value", "goal.win-back", "goal.search-gaps" })
        {
            (await source.GetPromptAsync(name)).Should().NotBeNullOrWhiteSpace($"{name}.md must be embedded");
        }
    }

    private SalesRepTestContext CreateContext()
    {
        return SalesRepTestContext.Create(services =>
        {
            services.AddSingleton<ISalesRepAdviceProvider>(_provider);
            services.AddSingleton<ISalesRepAssistantPromptSource>(new FakePromptSource
            {
                Prompts =
                {
                    ["goal.average-order-value"] = "GOAL",
                    ["goal.search-gaps"] = "GOAL",
                },
            });
        });
    }

    private static async Task<Core.Models.SalesRepDetails> SeedBookAsync(SalesRepTestContext ctx, bool enable = true)
    {
        await ctx.SeedOrganizationsAsync("org-1", "org-2");
        var rep = await ctx.CreateRepAsync("Jane", "Rep", "jane@test.com", "org-1", "org-2");

        var today = DateTime.UtcNow.Date;
        SeedOrder(ctx, "o1", "org-1", 100m, today.AddDays(-100));
        SeedOrder(ctx, "o2", "org-1", 300m, today.AddDays(-60));
        SeedOrder(ctx, "o3", "org-2", 200m, today.AddDays(-90));
        SeedOrder(ctx, "o4", "org-2", 200m, today.AddDays(-70));
        SeedOrder(ctx, "o5", "org-2", 250m, today.AddDays(-40));

        if (enable)
        {
            await EnableAsync(ctx);
        }

        return rep;
    }

    private static Task EnableAsync(SalesRepTestContext ctx)
    {
        return ctx.SaveStoreAsync(SalesRepTestContext.DefaultStoreId, store => store.Settings.Single(x => x.Name == AssistantSettings.Enabled.Name).Value = true);
    }

    private static string Query(string arguments, string storeId = SalesRepTestContext.DefaultStoreId)
    {
        return $$"""query { salesRepAssistantAdvice(storeId: "{{storeId}}", {{arguments}}) { status recommendations { organizationId } } }""";
    }

    private static void SeedOrder(SalesRepTestContext ctx, string id, string organizationId, decimal total, DateTime createdDate)
    {
        using var db = ctx.NewOrderDbContext();
        db.Add(new CustomerOrderEntity
        {
            Id = id,
            Number = id,
            OrganizationId = organizationId,
            CustomerId = ctx.LastCreatedRepUserId,
            CustomerName = "Customer",
            StoreId = SalesRepTestContext.DefaultStoreId,
            Status = "New",
            Currency = "USD",
            Total = total,
            CreatedDate = createdDate,
            ModifiedDate = createdDate,
        });
        db.SaveChangesKeepingDates();
    }
}
