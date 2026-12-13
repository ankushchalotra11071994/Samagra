// BuildingBlocks/Samagra.Messaging/EventIdAccessor.cs
//
// Samagra.Contracts ka har event pehle field mein Guid EventId rakhta hai, jo
// idempotency key hai. Usko RabbitMQ ke MessageId mein daalte hain, taaki
// broker UI aur logs mein ek hi id se message ka peecha kiya ja sake.
//
// Contracts mein koi common interface nahi hai (woh records-only project hai,
// jaanbujh ke), isliye reflection — par PropertyInfo har type ke liye ek baar
// dhoondha jaata hai aur cache ho jaata hai, har publish par nahi.
//
// Public isliye hai (pehle internal tha) ki Samagra.Outbox bhi isi tarah EventId
// nikalta hai — wahan woh outbox row ki primary key banta hai. Ek hi jagah se
// padhne se publish ki MessageId aur outbox ki Id kabhi alag nahi ho sakti.

using System.Collections.Concurrent;
using System.Reflection;

namespace Samagra.Messaging;

public static class EventIdAccessor
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo?> Cache = new();

    /// <summary>Event ka EventId string mein, ya null agar type mein woh nahi hai.</summary>
    public static string? Of(object message)
    {
        var property = Cache.GetOrAdd(
            message.GetType(),
            static t => t.GetProperty("EventId", BindingFlags.Public | BindingFlags.Instance));

        return property?.GetValue(message)?.ToString();
    }
}
