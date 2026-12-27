using Microsoft.Extensions.Caching.Memory;

namespace OLT.Infisical.API.Wrapper.Auth;

internal sealed class TokenInvalidationHandler(IMemoryCache cache) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                cache.Remove(InfisicalTokenService.CacheKey);
            }

            return response;
        }
        catch
        {
            cache.Remove(InfisicalTokenService.CacheKey);
            throw;
        }
    }
}
