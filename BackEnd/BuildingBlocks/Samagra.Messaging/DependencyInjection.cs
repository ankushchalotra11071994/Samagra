// BuildingBlocks/Samagra.Messaging/DependencyInjection.cs
//
// AddBulkImport / AddCosmosReviews wala hi pattern: feature folder mein ek
// DependencyInjection class, ek AddXxx(IConfiguration) method, aur return
// services.
//
// Farq ek hai — yahan options ValidateOnStart ke saath bind hote hain, lazy
// nahi. Blob/Service Bus lazy the taaki bina Azure ke API chal jaye; broker
// local compose mein hi khada hai, aur ek service jiska poora kaam event
// sunna hai, usko chup-chaap bina config chalne ka koi fayda nahi.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Samagra.Messaging;

public static class DependencyInjection
{
    /// <summary>
    /// Broker connection + publisher register karta hai. Publish karne wali
    /// aur consume karne wali, dono services isko call karti hain.
    /// </summary>
    public static IServiceCollection AddRabbitMqMessaging(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.AddOptions<RabbitMqOptions>()
            .Bind(config.GetSection(RabbitMqOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Connection poori app mein ek; channel sasta hai, connection nahi.
        services.TryAddSingleton<RabbitMqConnection>();
        services.TryAddSingleton<IMessageBus, RabbitMqMessageBus>();

        return services;
    }

    /// <summary>
    /// Ek event ko sunna shuru karta hai: handler + uska background consumer.
    /// <paramref name="serviceName"/> queue ke naam mein jaata hai
    /// ("payment" + OrderPlaced -> "payment.order-placed"), isliye har service
    /// ko apni alag queue milti hai aur apni copy.
    /// </summary>
    public static IServiceCollection AddSubscriber<TEvent, THandler>(
        this IServiceCollection services,
        string serviceName)
        where TEvent : class
        where THandler : class, IMessageHandler<TEvent>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        // Scoped: handler aage DbContext le sakta hai.
        services.AddScoped<IMessageHandler<TEvent>, THandler>();

        // AddHostedService<T>() nahi chalta kyunki consumer ko serviceName
        // chahiye, isliye factory se banate hain.
        services.AddSingleton<IHostedService>(sp => new RabbitMqConsumer<TEvent>(
            serviceName,
            sp.GetRequiredService<RabbitMqConnection>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<ILogger<RabbitMqConsumer<TEvent>>>()));

        return services;
    }
}
