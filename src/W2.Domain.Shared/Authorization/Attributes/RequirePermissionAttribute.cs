using Microsoft.AspNetCore.Authorization;
using System;

namespace W2.Authorization.Attributes;

/// <summary>
/// Requires the current user to have at least ONE of the given permissions (OR).
/// Stacking multiple [RequirePermission] attributes still means AND.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class RequirePermissionAttribute : AuthorizeAttribute
{
    public const string PolicySeparator = "|";

    public RequirePermissionAttribute(params string[] permissions)
    {
        if (permissions == null || permissions.Length == 0)
        {
            throw new ArgumentException("At least one permission is required.", nameof(permissions));
        }

        // A single permission keeps its own name, so existing policies are reused as-is.
        Policy = string.Join(PolicySeparator, permissions);
    }
}
