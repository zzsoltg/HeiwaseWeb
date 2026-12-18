using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication.Internal;

namespace Heiwase.App.BlazorAdmin.Services;

public sealed class RolesAccountClaimsPrincipalFactory(IAccessTokenProviderAccessor accessor)
    : AccountClaimsPrincipalFactory<RemoteUserAccount>(accessor)
{
    public override async ValueTask<ClaimsPrincipal> CreateUserAsync(
        RemoteUserAccount account, RemoteAuthenticationUserOptions options)
    {
        var principal = await base.CreateUserAsync(account, options);
        if (account is null
            || principal.Identity is not ClaimsIdentity identity
            || options.RoleClaim is not { Length: > 0 } roleClaim
            || !account.AdditionalProperties.TryGetValue(roleClaim, out var value)
            || value is not JsonElement { ValueKind: JsonValueKind.Array } roles)
        {
            return principal;
        }

        foreach (var claim in identity.FindAll(roleClaim).ToArray())
        {
            identity.RemoveClaim(claim);
        }

        foreach (var role in roles.EnumerateArray())
        {
            if (role.ValueKind == JsonValueKind.String && role.GetString() is { } roleName)
            {
                identity.AddClaim(new Claim(roleClaim, roleName));
            }
        }

        return principal;
    }
}
