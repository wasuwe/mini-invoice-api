using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MiniInvoice.Application.Auth;
using MiniInvoice.Domain.Users;

namespace MiniInvoice.IntegrationTests.Infrastructure;

/// <summary>Signs test clients in, using the app's own token issuer and signing key.</summary>
public static class TestAuth
{
    /// <summary>Signing key for test hosts that do not run in Development.</summary>
    public const string SigningKey = "integration-tests-signing-key-0123456789-abcdefghijklmnopqrstuvwxyz";

    public static void UseTestSigningKey(this IWebHostBuilder builder) =>
        builder.UseSetting("Auth:SigningKey", SigningKey);

    /// <summary>Sends requests as a user with <paramref name="role"/> (Admin unless stated).</summary>
    public static HttpClient SignInAs(this HttpClient client, IServiceProvider services, UserRole role = UserRole.Admin)
    {
        var user = new AppUser($"test-{role.ToString().ToLowerInvariant()}@tests.local", $"Test {role}", role, DateTimeOffset.UtcNow);
        var token = services.GetRequiredService<ITokenIssuer>().Issue(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return client;
    }

    public static HttpClient Anonymous(this HttpClient client)
    {
        client.DefaultRequestHeaders.Authorization = null;
        return client;
    }
}
