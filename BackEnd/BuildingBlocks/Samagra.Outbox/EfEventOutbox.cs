// BuildingBlocks/Samagra.Outbox/EfEventOutbox.cs
//
// IEventOutbox ka EF implementation. Scoped hai, matlab wahi DbContext instance
// jo controller use kar raha hai — isliye Add kiya hua row usi SaveChanges mein
// jaata hai jisme order/payment/jo bhi.
//
// Serialization bilkul wahi jo RabbitMqMessageBus karta hai
// (JsonSerializer default options, static type T), taaki outbox se nikla hua
// payload aur seedha publish kiya hua payload byte-to-byte ek jaise ho aur
// consumer ko koi farq na pade.

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Samagra.Messaging;

namespace Samagra.Outbox;

public sealed class EfEventOutbox<TDbContext> : IEventOutbox where TDbContext : DbContext
{
    private readonly TDbContext _db;
    private readonly TimeProvider _clock;

    public EfEventOutbox(TDbContext db, TimeProvider clock)
    {
        _db    = db;
        _clock = clock;
    }

    public void Add<T>(T @event) where T : class
    {
        ArgumentNullException.ThrowIfNull(@event);

        // EventId hi row ki PK hai. Jis type mein woh nahi hai, uske liye
        // idempotency key hi nahi — aise event ko chupchaap random Guid dene se
        // consumer duplicate nahi pehchan paayega, isliye yahin rok dete hain.
        var eventId = EventIdAccessor.Of(@event);

        if (!Guid.TryParse(eventId, out var id) || id == Guid.Empty)
            throw new InvalidOperationException(
                $"{typeof(T).Name} has no usable EventId (Guid) property; " +
                "every event in Samagra.Contracts must carry one — it is the idempotency key.");

        _db.Add(new OutboxMessage
        {
            Id            = id,
            Type          = MessagingTopology.RoutingKeyFor<T>(),
            Payload       = JsonSerializer.Serialize(@event),
            OccurredAtUtc = _clock.GetUtcNow().UtcDateTime
        });
    }
}
