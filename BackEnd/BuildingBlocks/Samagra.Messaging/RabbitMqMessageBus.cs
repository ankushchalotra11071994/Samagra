// BuildingBlocks/Samagra.Messaging/RabbitMqMessageBus.cs
//
// IMessageBus ka RabbitMQ implementation. Ek hi channel reuse hota hai
// (channel thread-safe nahi hai, isliye publish ek gate ke peeche hai).
//
// Publisher confirms ON hain: BasicPublishAsync broker ke ack ka intezaar
// karta hai, to "publish ho gaya" ka matlab sach mein broker ne le liya.
// Iske bina publish fire-and-forget hota aur OrdersController ka try/catch
// kabhi kuch nahi pakadta — dual-write risk chup-chaap chhup jaata.
//
// Body ka shape ServiceBusBulkImportQueue wala hi hai: SerializeToUtf8Bytes,
// ContentType application/json, aur dedup id (wahan JobId, yahan EventId).

using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Samagra.Messaging;

public sealed class RabbitMqMessageBus : IMessageBus, IAsyncDisposable
{
    private readonly RabbitMqConnection _connection;
    private readonly ILogger<RabbitMqMessageBus> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;

    public RabbitMqMessageBus(RabbitMqConnection connection, ILogger<RabbitMqMessageBus> logger)
    {
        _connection = connection;
        _logger     = logger;
    }

    public Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class
    {
        // Yahan sirf "T ko bytes aur routing key mein badlo" hota hai; asli
        // publish PublishRawAsync karta hai, taaki outbox wala raw path aur yeh
        // path ek hi ho aur properties kabhi alag na ho jaayein.
        return PublishRawAsync(
            MessagingTopology.RoutingKeyFor<T>(),
            JsonSerializer.SerializeToUtf8Bytes(message),
            EventIdAccessor.Of(message) ?? string.Empty,
            ct);
    }

    public async Task PublishRawAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        string messageId,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);

        var properties = new BasicProperties
        {
            Persistent  = true,
            ContentType = "application/json",
            Type        = routingKey,

            // Khali string MessageId broker UI mein bekaar dikhti hai; jis event
            // mein EventId nahi tha uske liye pehle bhi null hi jaata tha.
            MessageId   = string.IsNullOrEmpty(messageId) ? null : messageId
        };

        var channel = await GetChannelAsync(ct);

        await _gate.WaitAsync(ct);
        try
        {
            await channel.BasicPublishAsync(
                exchange: MessagingTopology.EventsExchange,
                routingKey: routingKey,
                mandatory: false,
                basicProperties: properties,
                body: body,
                cancellationToken: ct);
        }
        finally
        {
            _gate.Release();
        }

        _logger.LogInformation(
            "Published {RoutingKey} to {Exchange} (MessageId {MessageId}, {Bytes} bytes)",
            routingKey, MessagingTopology.EventsExchange, messageId, body.Length);
    }

    private async ValueTask<IChannel> GetChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true } open) return open;

        await _gate.WaitAsync(ct);
        try
        {
            if (_channel is { IsOpen: true } stillOpen) return stillOpen;

            if (_channel is not null)
            {
                await _channel.DisposeAsync();
                _channel = null;
            }

            var connection = await _connection.GetAsync(ct);

            _channel = await connection.CreateChannelAsync(
                new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true),
                ct);

            // Exchange yahin declare hota hai, taaki publisher consumer ke
            // pehle chale to bhi exchange maujood ho. Declare idempotent hai.
            await _channel.ExchangeDeclareAsync(
                exchange: MessagingTopology.EventsExchange,
                type: ExchangeType.Topic,
                durable: true,
                autoDelete: false,
                cancellationToken: ct);

            return _channel;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        _gate.Dispose();
    }
}
