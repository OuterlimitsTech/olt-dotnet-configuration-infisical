using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using OLT.Infisical.API.Wrapper;
using OLT.Infisical.API.Wrapper.Auth;
using OLT.Infisical.API.Wrapper.Secrets.Response;
using System.Net;

namespace OLT.Extensions.Configuration.Infisical.Tests;

public class TokenCacheTests
{
    [Fact]
    public void ExpiryIsRelativeToCreation()
    {
        var token = new InfiscalTokenResponse { CreationTime = DateTimeOffset.UtcNow.AddHours(-1), ExpiresIn = 60 };
        Assert.True(token.Expired);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RetryUsesNewBearerToken(bool folders)
    {
        var headers = new List<string?>();
        var logins = 0;
        using var provider = BuildProvider(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/login"))
                return Login(++logins);

            headers.Add(request.Headers.Authorization?.Parameter);
            return new HttpResponseMessage(headers.Count == 1 ? HttpStatusCode.Unauthorized : HttpStatusCode.OK)
            {
                Content = new StringContent("{}")
            };
        });

        var cache = provider.GetRequiredService<IMemoryCache>();
        cache.Set("unrelated", 42);
        if (folders)
            await provider.GetRequiredService<IInfisicalApiFolders>().GetFolder("id");
        else
            await provider.GetRequiredService<IInfisicalApiSecrets>().ListSecrets(new()
            {
                WorkspaceId = "project", Environment = "dev", SecretPath = "/"
            });

        Assert.Equal(new[] { "token1", "token2" }, headers);
        Assert.Equal("token2", await provider.GetRequiredService<IInfisicalTokenService>().GetTokenAsync());
        Assert.Equal(42, cache.Get<int>("unrelated"));
    }

    [Fact]
    public async Task AuthTransportErrorClearsCachedToken()
    {
        var calls = 0;
        using var provider = BuildProvider(_ => ++calls == 2 ? throw new HttpRequestException() : Login(calls));
        var tokens = provider.GetRequiredService<IInfisicalTokenService>();
        Assert.Equal("token1", await tokens.GetTokenAsync());
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            provider.GetRequiredService<IInfisicalApiUniversalAuth>().GetToken(new()));
        Assert.Equal("token3", await tokens.GetTokenAsync());
    }

    [Fact]
    public async Task LoginFailurePropagates()
    {
        using var provider = BuildProvider(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        await Assert.ThrowsAsync<Refit.ApiException>(() =>
            provider.GetRequiredService<IInfisicalTokenService>().GetTokenAsync());
    }

    private static HttpResponseMessage Login(int id) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($$"""{"accessToken":"token{{id}}","expiresIn":3600}""")
    };

    private static ServiceProvider BuildProvider(Func<HttpRequestMessage, HttpResponseMessage> send)
    {
        var services = new ServiceCollection();
        services.AddInfisicalHttpClient(options =>
        {
            options.SiteUrl = "https://example.invalid";
            options.ClientId = "id";
            options.ClientSecret = "secret";
        });
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => new Stub(send)));
        return services.BuildServiceProvider();
    }

    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = send(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
