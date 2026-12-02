using incidenskezelo_backend.Models;
using Microsoft.AspNetCore.Authorization;

namespace incidenskezelo_backend.Auth;

public static class AuthPolicies
{
    public const string CanHandleIncidents = "CanHandleIncidents";

    public const string AdminOnly = "AdminOnly";

    public static AuthorizationBuilder AddAppPolicies(this AuthorizationBuilder builder)
    {
        return builder
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(CanHandleIncidents, policy => policy.RequireRole(nameof(UserRole.Operator), nameof(UserRole.Admin)))
            .AddPolicy(AdminOnly, policy => policy.RequireRole(nameof(UserRole.Admin)));
    }
}
