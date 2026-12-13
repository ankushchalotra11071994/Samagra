// BuildingBlocks/Samagra.Messaging/IMessageBus.cs
//
// The publish side, kept deliberately tiny so a caller never sees RabbitMQ.
// OrdersController depends on this, not on IChannel — which is also what lets
// the Service Bus path (bulk import) and this one coexist without a shared base.

namespace Samagra.Messaging;

public interface IMessageBus
{
    Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class;
}
