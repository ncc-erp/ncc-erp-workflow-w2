using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Volo.Abp.Authorization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.DependencyInjection;
using W2.Authorization.Attributes;
using PermissionRequirement = W2.Authorization.Handlers.PermissionRequirement;

namespace W2.Authorization;

/// <summary>
/// Builds policies for [RequirePermission(a, b, ...)] on demand, e.g. "Roles.View|Users.View".
/// Single-permission policies are registered up front in AddPermissionAuthorization.
/// </summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(
    typeof(IAuthorizationPolicyProvider),
    typeof(IAbpAuthorizationPolicyProvider),
    typeof(AbpAuthorizationPolicyProvider))]
public class PermissionPolicyProvider : AbpAuthorizationPolicyProvider
{
    public PermissionPolicyProvider(
        IOptions<AuthorizationOptions> options,
        IPermissionDefinitionManager permissionDefinitionManager)
        : base(options, permissionDefinitionManager)
    {
    }

    public override async Task<AuthorizationPolicy> GetPolicyAsync(string policyName)
    {
        var policy = await base.GetPolicyAsync(policyName);
        if (policy != null || !policyName.Contains(RequirePermissionAttribute.PolicySeparator))
        {
            return policy;
        }

        var permissions = policyName
            .Split(RequirePermissionAttribute.PolicySeparator.ToCharArray())
            .Select(p => p.Trim())
            .Where(p => p.Length > 0)
            .ToArray();

        return new AuthorizationPolicyBuilder()
            .AddRequirements(new PermissionRequirement(permissions))
            .Build();
    }
}
