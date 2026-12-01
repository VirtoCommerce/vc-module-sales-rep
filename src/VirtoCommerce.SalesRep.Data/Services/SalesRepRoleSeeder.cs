using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.SalesRep.Core.Services;
using ModuleConstants = VirtoCommerce.SalesRep.Core.ModuleConstants;

namespace VirtoCommerce.SalesRep.Data.Services;

public class SalesRepRoleSeeder : ISalesRepRoleSeeder
{
    private readonly Func<RoleManager<Role>> _roleManagerFactory;

    public SalesRepRoleSeeder(Func<RoleManager<Role>> roleManagerFactory)
    {
        _roleManagerFactory = roleManagerFactory;
    }

    // IMPORTANT (keep): a permission added to a seeded role reaches FRESH installs only. EnsureRoleAsync skips a
    // role that already exists by name, so an install upgraded from a version that seeded a smaller set keeps that
    // set — there, sales-rep:diagnostics and sales-rep:assistant have to be granted by hand. Pinned by
    // Seed_ManagerRoleFromAnEarlierVersionExists_DoesNotGainTheNewPermission and
    // Seed_AdvancedRoleFromAnEarlierVersionExists_DoesNotGainTheAssistant.
    public virtual async Task EnsureDocumentRolesAsync()
    {
        using var roleManager = _roleManagerFactory();

        var roles = await LoadRolesAsync(roleManager);

        await EnsureRoleAsync(
            roleManager,
            roles,
            ModuleConstants.Security.Roles.AdvancedSalesRepRoleName,
            "Grants Sales Rep access, documents library read and the Sales Rep Hub assistant " +
            "(sales-rep:access, sales-rep-documents:read, sales-rep:assistant).",
            [
                ModuleConstants.Security.Permissions.Access,
                ModuleConstants.Security.Permissions.DocumentsRead,
                ModuleConstants.Security.Permissions.Assistant,
            ]);

        // IMPORTANT (keep): the back-office role must never carry sales-rep:access. SalesRepRoleResolver treats
        // ANY role carrying it as granting rep access through an OrganizationMembership, so putting it here would
        // make whoever administers the feature a rep for every organization they belong to, and would widen the
        // role set the data-isolation query matches. Back-office capabilities only — one role, not one per feature.
        await EnsureRoleAsync(
            roleManager,
            roles,
            ModuleConstants.Security.Roles.DocumentsManagerRoleName,
            "Grants Sales Rep back-office management: documents library read/write plus analytics diagnostics " +
            "(sales-rep-documents:read, sales-rep-documents:write, sales-rep:diagnostics).",
            [
                ModuleConstants.Security.Permissions.DocumentsRead,
                ModuleConstants.Security.Permissions.DocumentsWrite,
                ModuleConstants.Security.Permissions.Diagnostics,
            ]);
    }

    protected virtual async Task<IList<Role>> LoadRolesAsync(RoleManager<Role> roleManager)
    {
        var roleIds = await roleManager.Roles.Select(x => x.Id).ToListAsync();

        List<Role> roles = [];
        foreach (var roleId in roleIds)
        {
            var role = await roleManager.FindByIdAsync(roleId);
            if (role != null)
            {
                roles.Add(role);
            }
        }

        return roles;
    }

    // Matches by permission set, not name: any role carrying every listed permission counts, and a role with the
    // seeded NAME suppresses seeding whatever it holds (it is never mutated). A rename survives re-seeding only
    // while the renamed role carries the WHOLE list — declare that whenever this list changes.
    protected virtual async Task EnsureRoleAsync(RoleManager<Role> roleManager, IList<Role> existingRoles, string name, string description, string[] permissions)
    {
        if (existingRoles.Any(role =>
                role.Name.EqualsIgnoreCase(name) ||
                permissions.All(permission => role.Permissions?.Any(x => x.Name == permission) == true)))
        {
            return;
        }

        var role = AbstractTypeFactory<Role>.TryCreateInstance();
        role.Id = Guid.NewGuid().ToString("N");
        role.Name = name;
        role.Description = description;
        role.Permissions = [.. permissions.Select(CreatePermission)];

        var result = await roleManager.CreateAsync(role);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }

    private static Permission CreatePermission(string name)
    {
        var permission = AbstractTypeFactory<Permission>.TryCreateInstance();
        permission.Name = name;

        return permission;
    }
}
