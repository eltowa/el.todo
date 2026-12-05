using Api.Domain.Identity;
using Api.Domain.Workspaces;
using Api.Services.Workspaces;

using Xunit;

namespace Unit.Domain;

public sealed class PermissionCatalogTests
{
    [Fact]
    public void Definitions_have_unique_claim_names()
    {
        string[] names = PermissionCatalog.Definitions
            .Select(item => item.Name)
            .ToArray();

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(names.Length, PermissionCatalog.Names.Count);
    }

    [Fact]
    public void Every_workspace_permission_maps_to_a_global_claim()
    {
        foreach (WorkspacePermission permission in Enum.GetValues<WorkspacePermission>())
        {
            string claim = WorkspacePermissionClaims.For(permission);

            Assert.True(
                PermissionCatalog.IsDefined(claim),
                $"Workspace permission '{permission}' maps to unknown claim '{claim}'.");
        }
    }

    [Fact]
    public void Permission_claim_assignments_use_the_catalogue_claim_type()
    {
        Assert.Equal("permission", PermissionDefinition.ClaimType);
        Assert.Contains(PermissionNames.PlatformPermissionsManage, PermissionCatalog.Names);
        Assert.Contains(PermissionNames.WorkspaceTodosView, PermissionCatalog.Names);
    }
}
