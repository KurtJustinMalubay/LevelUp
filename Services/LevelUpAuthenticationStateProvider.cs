using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace LevelUp.Services;

public sealed class LevelUpAuthenticationStateProvider : AuthenticationStateProvider
{
    private static readonly ClaimsPrincipal Anonymous = new(new ClaimsIdentity());
    private ClaimsPrincipal _current = Anonymous;

    public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
        Task.FromResult(new AuthenticationState(_current));

    public void SetUser(Guid userId, string? email, bool isDemo = false)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, string.IsNullOrWhiteSpace(email) ? "Level Up athlete" : email)
        };
        if (!string.IsNullOrWhiteSpace(email))
            claims.Add(new Claim(ClaimTypes.Email, email));
        if (isDemo)
            claims.Add(new Claim("levelup:mode", "demo"));

        _current = new ClaimsPrincipal(new ClaimsIdentity(claims, "LevelUp"));
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    public void SetAnonymous()
    {
        _current = Anonymous;
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }
}
