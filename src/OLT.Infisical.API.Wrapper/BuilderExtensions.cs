using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OLT.Infisical.API.Wrapper.Auth;
using Polly;
using Refit;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OLT.Infisical.API.Wrapper;

public static class BuilderExtensions
{
    public static IServiceCollection AddInfisicalHttpClient(this IServiceCollection services, Action<InfisicalApiOptions> action)
    {

        services.Configure<InfisicalApiOptions>(options => action(options));
        services.AddScoped<IInfisicalTokenService, InfisicalTokenService>();
        services.AddMemoryCache();

        var settings = new RefitSettings
        {
            UrlParameterFormatter = new InfisicalCustomUrlParameterFormatter(),
            ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            })
        };

        IHttpClientBuilder AddClient<T>() where T : class =>
            services.AddRefitClient<T>(settings)
                .ConfigureHttpClient((provider, client) =>
                {
                    var opts = provider.GetRequiredService<IOptions<InfisicalApiOptions>>().Value;
                    client.DefaultRequestHeaders.Add("Accept", "application/json");
                    client.BaseAddress = new Uri(opts.SiteUrl);
                })
                // Each retry must run cache invalidation and bearer token lookup again.
                .AddPolicyHandler(Policy.HandleResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode).RetryAsync(3))
                .AddHttpMessageHandler<TokenInvalidationHandler>();

        services.AddTransient<TokenInvalidationHandler>();
        services.AddTransient<InfisicalBearerTokenHandler>();
        AddClient<IInfisicalApiUniversalAuth>();
        AddClient<IInfisicalApiSecrets>().AddHttpMessageHandler<InfisicalBearerTokenHandler>();
        AddClient<IInfisicalApiFolders>().AddHttpMessageHandler<InfisicalBearerTokenHandler>();

        return services;
    }
}
