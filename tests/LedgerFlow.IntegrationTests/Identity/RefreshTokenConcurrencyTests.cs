using System.Net;
using System.Net.Http.Json;
using FluentAssertions;

namespace LedgerFlow.IntegrationTests.Identity;

public class RefreshTokenConcurrencyTests(ApiWebApplicationFactory factory) : IClassFixture<ApiWebApplicationFactory>
{
    [Fact]
    public async Task Two_concurrent_refresh_requests_with_the_same_token_both_succeed_without_revoking_the_family()
    {
        var client = factory.CreateClient();
        var originalCookie = await LoginAndGetRefreshCookieAsync(client);

        var results = await Task.WhenAll(
            RefreshAsync(client, originalCookie),
            RefreshAsync(client, originalCookie));

        results.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);

        // The winner's (shared or sibling) successor must still work afterwards — proof the
        // family was NOT revoked as a side effect of the losing request.
        var followUp = await RefreshAsync(client, results[0].RefreshCookie!);
        followUp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Replaying_a_long_since_rotated_token_is_detected_as_reuse_and_revokes_the_family()
    {
        var client = factory.CreateClient();
        var originalCookie = await LoginAndGetRefreshCookieAsync(client);

        var rotated = await RefreshAsync(client, originalCookie);
        rotated.StatusCode.Should().Be(HttpStatusCode.OK);
        rotated.RefreshCookie.Should().NotBeNull();

        // Genuinely outside the grace window rather than simulated — the exact boundary logic
        // is already covered fast, without sleeping, by RefreshTokenRotationPolicyTests. This
        // test exists to prove the real wiring: the handler actually calls that policy and
        // actually revokes on a real database, end to end.
        await Task.Delay(TimeSpan.FromSeconds(11));

        var replay = await RefreshAsync(client, originalCookie);
        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var rotatedAfterReplay = await RefreshAsync(client, rotated.RefreshCookie!);
        rotatedAfterReplay.StatusCode.Should().Be(
            HttpStatusCode.Unauthorized,
            "reuse detection must revoke the whole active family, not just the replayed token");
    }

    [Fact]
    public async Task Concurrent_refresh_across_separate_app_instances_without_a_shared_cache_still_avoids_false_positive_reuse()
    {
        // Two independent WebApplicationFactory instances each boot their own DI container and
        // therefore their own IRotationGraceCache — this deterministically reproduces "a second
        // app instance without a shared cache" (the exact gap Redis will close in Phase 10)
        // rather than simulating a cache miss artificially.
        using var factoryA = new ApiWebApplicationFactory();
        var clientA = factoryA.CreateClient();
        var originalCookie = await LoginAndGetRefreshCookieAsync(clientA);

        using var factoryB = new ApiWebApplicationFactory();
        var clientB = factoryB.CreateClient();

        var results = await Task.WhenAll(
            RefreshAsync(clientA, originalCookie),
            RefreshAsync(clientB, originalCookie));

        results.Should().OnlyContain(
            r => r.StatusCode == HttpStatusCode.OK,
            "a cache miss must fall back to minting a sibling token, never to treating the loser as an attacker");
    }

    private static async Task<string> LoginAndGetRefreshCookieAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            tenantSlug = ApiWebApplicationFactory.DevTenantSlug,
            email = ApiWebApplicationFactory.DevAdminEmail,
            password = ApiWebApplicationFactory.DevAdminPassword
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        return ExtractRefreshCookie(response)
               ?? throw new InvalidOperationException("Login did not set a refresh token cookie.");
    }

    private static async Task<(HttpStatusCode StatusCode, string? RefreshCookie)> RefreshAsync(
        HttpClient client, string refreshCookieValue)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", $"refreshToken={refreshCookieValue}");

        var response = await client.SendAsync(request);
        return (response.StatusCode, ExtractRefreshCookie(response));
    }

    private static string? ExtractRefreshCookie(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies))
            return null;

        foreach (var cookie in cookies)
        {
            if (!cookie.StartsWith("refreshToken=", StringComparison.Ordinal))
                continue;

            var value = cookie["refreshToken=".Length..];
            var semicolonIndex = value.IndexOf(';');
            return semicolonIndex >= 0 ? value[..semicolonIndex] : value;
        }

        return null;
    }
}
