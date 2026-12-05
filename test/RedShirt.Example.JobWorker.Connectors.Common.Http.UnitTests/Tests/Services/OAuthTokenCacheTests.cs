using RedShirt.Example.JobWorker.Connectors.Common.Http.Enums;
using RedShirt.Example.JobWorker.Connectors.Common.Http.Models;
using RedShirt.Example.JobWorker.Connectors.Common.Http.Services;

namespace RedShirt.Example.JobWorker.Connectors.Common.Http.UnitTests.Tests.Services;

public class OAuthTokenCacheTests
{
    private static OAuthClientCredentialsRequest CreateRequest(string scopeValue = "https://bar.local/api")
    {
        return new OAuthClientCredentialsRequest
        {
            TokenUrl = "https://auth.local/oauth/token",
            ClientIdPath = "/client/id",
            ClientSecretPath = "/client/secret",
            ScopeLabel = "audience",
            ScopeValue = scopeValue
        };
    }

    [Fact]
    public async Task GetAsync_WhenCachedTokenExpired_RequestsFreshToken()
    {
        var request = CreateRequest();
        var tokenSource = new Mock<IOAuthTokenSource>(MockBehavior.Strict);
        var cache = new OAuthTokenCache(tokenSource.Object);
        var expiredToken = new OAuthTokenResponse
        {
            AccessToken = "expired-token",
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(-1)
        };
        var freshToken = new OAuthTokenResponse
        {
            AccessToken = "fresh-token",
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30)
        };

        tokenSource
            .SetupSequence(s => s.GetTokenAsync(request, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredToken)
            .ReturnsAsync(freshToken);

        await cache.GetAsync(request, false, false,
            TestContext.Current.CancellationToken);
        var response = await cache.GetAsync(request, false, false,
            TestContext.Current.CancellationToken);

        Assert.Equal("fresh-token", response.AccessToken);
        Assert.Equal(TokenCacheState.FreshToken, response.TokenCacheState);
    }

    [Fact]
    public async Task GetAsync_WhenCachedTokenIsValid_ReturnsCachedTokenWithoutCallingSource()
    {
        var request = CreateRequest();
        var tokenSource = new Mock<IOAuthTokenSource>(MockBehavior.Strict);
        var cache = new OAuthTokenCache(tokenSource.Object);
        var freshToken = new OAuthTokenResponse
        {
            AccessToken = "cached-token",
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30)
        };

        tokenSource
            .Setup(s => s.GetTokenAsync(request, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(freshToken);

        await cache.GetAsync(request, false, false,
            TestContext.Current.CancellationToken);
        var response = await cache.GetAsync(request, false, false,
            TestContext.Current.CancellationToken);

        Assert.Equal("cached-token", response.AccessToken);
        Assert.Equal(TokenCacheState.CachedToken, response.TokenCacheState);
        tokenSource.Verify(
            s => s.GetTokenAsync(request, false, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetAsync_WhenForceFreshCredentials_PassesForceToSourceAndReportsState()
    {
        var request = CreateRequest();
        var tokenSource = new Mock<IOAuthTokenSource>(MockBehavior.Strict);
        var cache = new OAuthTokenCache(tokenSource.Object);
        var token = new OAuthTokenResponse
        {
            AccessToken = "forced-credentials-token",
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30)
        };

        tokenSource
            .Setup(s => s.GetTokenAsync(request, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);

        var response = await cache.GetAsync(request, false, true,
            TestContext.Current.CancellationToken);

        Assert.Equal(TokenCacheState.ForcedCredentialRetrieval, response.TokenCacheState);
        tokenSource.Verify(
            s => s.GetTokenAsync(request, true, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetAsync_WhenForceFreshToken_RequestsNewToken()
    {
        var request = CreateRequest();
        var tokenSource = new Mock<IOAuthTokenSource>(MockBehavior.Strict);
        var cache = new OAuthTokenCache(tokenSource.Object);
        var firstToken = new OAuthTokenResponse
        {
            AccessToken = "first-token",
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30)
        };
        var secondToken = new OAuthTokenResponse
        {
            AccessToken = "second-token",
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30)
        };

        tokenSource
            .SetupSequence(s => s.GetTokenAsync(request, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(firstToken)
            .ReturnsAsync(secondToken);

        await cache.GetAsync(request, false, false,
            TestContext.Current.CancellationToken);
        var response = await cache.GetAsync(request, true, false,
            TestContext.Current.CancellationToken);

        Assert.Equal("second-token", response.AccessToken);
        Assert.Equal(TokenCacheState.FreshToken, response.TokenCacheState);
    }

    [Fact]
    public async Task GetAsync_WhenRequestIsNull_ThrowsArgumentNullException()
    {
        var tokenSource = new Mock<IOAuthTokenSource>(MockBehavior.Strict);
        var cache = new OAuthTokenCache(tokenSource.Object);

        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            cache.GetAsync(null!, false, false, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetAsync_WhenRequestsDiffer_UsesSeparateCacheEntries()
    {
        var firstRequest = CreateRequest("https://bar.local/api-a");
        var secondRequest = CreateRequest("https://bar.local/api-b");
        var tokenSource = new Mock<IOAuthTokenSource>(MockBehavior.Strict);
        var cache = new OAuthTokenCache(tokenSource.Object);

        tokenSource
            .Setup(s => s.GetTokenAsync(firstRequest, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OAuthTokenResponse
            {
                AccessToken = "token-a",
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30)
            });
        tokenSource
            .Setup(s => s.GetTokenAsync(secondRequest, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OAuthTokenResponse
            {
                AccessToken = "token-b",
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30)
            });

        var first = await cache.GetAsync(firstRequest, false, false,
            TestContext.Current.CancellationToken);
        var second = await cache.GetAsync(secondRequest, false, false,
            TestContext.Current.CancellationToken);

        Assert.Equal("token-a", first.AccessToken);
        Assert.Equal(TokenCacheState.FreshToken, first.TokenCacheState);
        Assert.Equal("token-b", second.AccessToken);
        Assert.Equal(TokenCacheState.FreshToken, second.TokenCacheState);
        tokenSource.VerifyAll();
    }
}