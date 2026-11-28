using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using MoodPlaylistApi.Startup;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text;

namespace MoodPlaylistApi.Tests.Startup;

public sealed class LocalJwtAuthenticationTests
{
    [Theory]
    [InlineData("valid", HttpStatusCode.OK)]
    [InlineData("signature", HttpStatusCode.Unauthorized)]
    [InlineData("issuer", HttpStatusCode.Unauthorized)]
    [InlineData("audience", HttpStatusCode.Unauthorized)]
    [InlineData("expired", HttpStatusCode.Unauthorized)]
    public async Task ProtectedEndpoint_ValidatesSignatureIssuerAudienceAndLifetime(string variant, HttpStatusCode expected)
    {
        const string key = "local-jwt-test-signing-key-at-least-32-bytes";
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "https://issuer.invalid",
            ["Jwt:Audience"] = "moodplaylist-tests",
            ["Jwt:Key"] = key
        });
        builder.AddJwt();
        builder.Services.AddAuthorization();
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/protected", () => "authenticated").RequireAuthorization();
        await app.StartAsync();
        using var client = app.GetTestClient();
        var token = new JwtSecurityToken(
            issuer: variant == "issuer" ? "wrong-issuer" : "https://issuer.invalid",
            audience: variant == "audience" ? "wrong-audience" : "moodplaylist-tests",
            notBefore: DateTime.UtcNow.AddHours(-2),
            expires: variant == "expired" ? DateTime.UtcNow.AddHours(-1) : DateTime.UtcNow.AddMinutes(10),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(variant == "signature" ? new string('x', 48) : key)), SecurityAlgorithms.HmacSha256));
        client.DefaultRequestHeaders.Authorization = new("Bearer", new JwtSecurityTokenHandler().WriteToken(token));

        using var response = await client.GetAsync("/protected");

        Assert.Equal(expected, response.StatusCode);
    }
}
