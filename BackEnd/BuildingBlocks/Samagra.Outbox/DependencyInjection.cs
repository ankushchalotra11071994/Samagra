// BuildingBlocks/Samagra.Outbox/DependencyInjection.cs
//
// AddRabbitMqMessaging wala hi pattern: ek AddXxx(IConfiguration), options
// ValidateOnStart ke saath, aur return services.
//
// TDbContext generic isliye hai ki har service apna DbContext pass kare —
// outbox table uske apne database mein hai, aur wahi poori baat hai.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Samagra.Outbox;

public static class DependencyInjection
{
    /// <summary>
    /// Outbox writer (scoped, business code ke liye) + background publisher
    /// register karta hai. Table ka mapping alag se chahiye:
    /// DbContext ke OnModelCreating mein modelBuilder.ApplyOutbox().
    /// </summary>
    public static IServiceCollection AddOutbox<TDbContext>(
        this IServiceCollection services,
        IConfiguration config)
        where TDbContext : DbContext
    {
        services.AddOptions<OutboxOptions>()
            .Bind(config.GetSection(OutboxOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        // Scoped: controller ke DbContext par hi Add karna hai.
        services.TryAddScoped<IEventOutbox, EfEventOutbox<TDbContext>>();

        services.AddSingleton<IHostedService, OutboxPublisher<TDbContext>>();

        return services;
    }
}
