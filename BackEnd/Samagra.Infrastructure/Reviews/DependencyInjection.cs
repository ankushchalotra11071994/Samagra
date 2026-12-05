using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Samagra.Application.Interfaces;

namespace Samagra.Infrastructure.Reviews;

public static class DependencyInjection
{
    /// <summary>
    /// Cosmos-backed reviews store register karta hai.
    ///
    /// AddBulkImport jaisa hi pattern: CosmosClient factory ke andar banta
    /// hai, isliye Endpoint/Key pehli baar USE karne pe check hote hain,
    /// startup pe nahi. Matlab bina Cosmos config ke baaki API local chalti
    /// rehti hai aur sirf /api/admin/reviews fail hota hai.
    /// </summary>
    public static IServiceCollection AddCosmosReviews(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.AddOptions<CosmosOptions>()
            .Bind(config.GetSection(CosmosOptions.SectionName));

        // CosmosClient thread-safe hai aur apna connection pool rakhta hai —
        // Microsoft ki guidance hai ki poori app mein ek hi instance ho,
        // isliye singleton.
        services.AddSingleton(sp =>
        {
            var o = sp.GetRequiredService<IOptions<CosmosOptions>>().Value;

            if (string.IsNullOrWhiteSpace(o.Endpoint))
                throw new InvalidOperationException(
                    "Cosmos:Endpoint is not configured (Key Vault secret Cosmos--Endpoint).");

            if (string.IsNullOrWhiteSpace(o.Key))
                throw new InvalidOperationException(
                    "Cosmos:Key is not configured (Key Vault secret Cosmos--Key).");

            return new CosmosClient(o.Endpoint, o.Key, new CosmosClientOptions
            {
                ApplicationName = "Samagra.API",

                // Direct mode default hai aur tez hai, par woh extra TCP ports
                // kholta hai. Gateway mode ek HTTPS endpoint use karta hai —
                // App Service / corporate firewall ke peeche reliable rehta hai.
                ConnectionMode = ConnectionMode.Gateway
            });
        });

        services.AddScoped<IProductReviewRepository, ProductReviewRepository>();

        return services;
    }
}
