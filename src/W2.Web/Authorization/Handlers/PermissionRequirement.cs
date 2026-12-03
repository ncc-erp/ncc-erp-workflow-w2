using System.Collections.Generic;
using Microsoft.AspNetCore.Authorization;

namespace W2.Authorization.Handlers;

/// <summary>
/// Satisfied when the user has at least one of <see cref="Permissions"/>.
/// </summary>
public class PermissionRequirement : IAuthorizationRequirement
{
    public IReadOnlyCollection<string> Permissions { get; }

    public PermissionRequirement(params string[] permissions)
    {
        Permissions = permissions;
    }
}
