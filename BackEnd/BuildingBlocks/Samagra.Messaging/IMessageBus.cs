// BuildingBlocks/Samagra.Messaging/IMessageBus.cs
//
// The publish side, kept deliberately tiny so a caller never sees RabbitMQ.
// OrdersController depends on this, not on IChannel — which is also what lets
// the Service Bus path (bulk import) and this one coexist without a shared base.

namespace Samagra.Messaging;

public interface IMessageBus
{
    Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class;

    /// <summary>
    /// Pehle se serialize kiya hua message bhejta hai.
    /// Outbox ke liye: wahan row mein sirf JSON aur type ka naam pada hai, CLR type
    /// nahi, isliye generic PublishAsync&lt;T&gt; call ho hi nahi sakta. Properties
    /// bilkul wahi lagti hain jo PublishAsync&lt;T&gt; lagata hai — dono ek hi code
    /// path se jaate hain, to outbox wala message broker pe alag nahi dikhta.
    /// </summary>
    Task PublishRawAsync(string routingKey, ReadOnlyMemory<byte> body, string messageId, CancellationToken ct = default);
}
