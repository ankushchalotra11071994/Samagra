// BuildingBlocks/Samagra.Messaging/RabbitMqConsumer.cs
//
// Ek generic consumer jo kisi bhi service mein kisi bhi event ke liye chal
// jaata hai — AddSubscriber<OrderPlaced, OrderPlacedHandler>("payment") bas
// itna. Repo mein yeh pehla BackgroundService hai, isliye thoda detail se:
//
//  * Queue "<service>.<event>" durable hai aur samagra.events se bandhi hai,
//    to har service ko apni copy milti hai (topic exchange ka fan-out), aur
//    service band ho to message queue mein ruka rehta hai.
//  * Manual ack: handler poora hone ke BAAD ack jaata hai. Crash ho to
//    message wapas queue mein aa jaata hai.
//  * Handler exception -> Nack(requeue: false) -> message DLQ mein. Requeue
//    karte to wahi poison message hamesha ke liye loop karta rehta.
//  * Prefetch 10: ek baar mein 10 se zyada un-acked message nahi.
//  * Har message ke liye naya DI scope, kyunki handler aage scoped DbContext
//    use karega.
//
// Broker band ho to service marti nahi: connect/declare retry loop mein hai
// (backoff ke saath). Default BackgroundService behaviour ulta hai — ek
// unhandled exception poora host gira deta hai.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text.Json;

namespace Samagra.Messaging;

public sealed class RabbitMqConsumer<T> : BackgroundService where T : class
{
    private const ushort PrefetchCount = 10;

    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxRetryDelay   = TimeSpan.FromSeconds(30);

    private readonly string _serviceName;
    private readonly RabbitMqConnection _connection;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<RabbitMqConsumer<T>> _logger;

    public RabbitMqConsumer(
        string serviceName,
        RabbitMqConnection connection,
        IServiceScopeFactory scopes,
        ILogger<RabbitMqConsumer<T>> logger)
    {
        _serviceName = serviceName;
        _connection  = connection;
        _scopes      = scopes;
        _logger      = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var queue = MessagingTopology.QueueFor<T>(_serviceName);
        var delay = FirstRetryDelay;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeUntilStoppedAsync(queue, stoppingToken);
                return;                      // saaf shutdown
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;                      // host band ho raha hai
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Consumer for {Queue} dropped out; retrying in {Delay}",
                    queue, delay);

                try
                {
                    await Task.Delay(delay, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                // Backoff, taaki broker lamba band rahe to log bhar na jaaye.
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxRetryDelay.Ticks));
            }
        }
    }

    private async Task ConsumeUntilStoppedAsync(string queue, CancellationToken stoppingToken)
    {
        var connection = await _connection.GetAsync(stoppingToken);

        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await DeclareTopologyAsync(channel, queue, stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: PrefetchCount,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => OnMessageAsync(channel, queue, delivery, stoppingToken);

        await channel.BasicConsumeAsync(
            queue: queue,
            autoAck: false,
            consumerTag: string.Empty,
            noLocal: false,
            exclusive: false,
            arguments: null,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "Listening on {Queue} for {EventType} (prefetch {Prefetch})",
            queue, typeof(T).Name, PrefetchCount);

        // Consumer callbacks client ke apne thread par chalte hain; yeh task
        // sirf shutdown ka intezaar karta hai.
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private static async Task DeclareTopologyAsync(IChannel channel, string queue, CancellationToken ct)
    {
        var deadLetterQueue = MessagingTopology.DeadLetterQueueFor(queue);

        await channel.ExchangeDeclareAsync(
            exchange: MessagingTopology.EventsExchange,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        await channel.ExchangeDeclareAsync(
            exchange: MessagingTopology.DeadLetterExchange,
            type: ExchangeType.Direct,
            durable: true,
            autoDelete: false,
            cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: deadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: ct);

        await channel.QueueBindAsync(
            queue: deadLetterQueue,
            exchange: MessagingTopology.DeadLetterExchange,
            routingKey: deadLetterQueue,
            cancellationToken: ct);

        await channel.QueueDeclareAsync(
            queue: queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = MessagingTopology.DeadLetterExchange,

                // Yeh zaroori hai. Iske bina reject hua message apni purani
                // routing key ("OrderPlaced") ke saath DLX par jaata hai, aur
                // direct exchange usko HAR service ki DLQ mein bhej deta.
                ["x-dead-letter-routing-key"] = deadLetterQueue
            },
            cancellationToken: ct);

        await channel.QueueBindAsync(
            queue: queue,
            exchange: MessagingTopology.EventsExchange,
            routingKey: MessagingTopology.RoutingKeyFor<T>(),
            cancellationToken: ct);
    }

    private async Task OnMessageAsync(
        IChannel channel,
        string queue,
        BasicDeliverEventArgs delivery,
        CancellationToken stoppingToken)
    {
        var messageId = delivery.BasicProperties.MessageId;

        try
        {
            var message = JsonSerializer.Deserialize<T>(delivery.Body.Span)
                ?? throw new InvalidOperationException($"{typeof(T).Name} deserialized to null.");

            using var scope = _scopes.CreateScope();
            var handler = scope.ServiceProvider.GetRequiredService<IMessageHandler<T>>();

            await handler.HandleAsync(message, stoppingToken);

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Handler failed for {EventType} on {Queue} (MessageId {MessageId}); dead-lettering to {DeadLetterQueue}",
                typeof(T).Name, queue, messageId, MessagingTopology.DeadLetterQueueFor(queue));

            // requeue: false -> x-dead-letter-exchange uthata hai. True karte
            // to yahi message hamesha ke liye ghoomta rehta.
            await channel.BasicNackAsync(
                delivery.DeliveryTag,
                multiple: false,
                requeue: false,
                stoppingToken);
        }
    }
}
