// BuildingBlocks/Samagra.Messaging/IMessageHandler.cs
//
// The consume side. One handler per event type per service; RabbitMqConsumer<T>
// resolves it from a fresh DI scope for every message, so a handler is free to
// take a scoped DbContext later.

namespace Samagra.Messaging;

public interface IMessageHandler<in T> where T : class
{
    Task HandleAsync(T message, CancellationToken ct);
}
