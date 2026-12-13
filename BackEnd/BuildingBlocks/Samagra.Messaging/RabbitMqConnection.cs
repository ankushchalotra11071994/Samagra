// BuildingBlocks/Samagra.Messaging/RabbitMqConnection.cs
//
// Ek hi IConnection poori app ke liye — RabbitMQ ki guidance yahi hai
// (connection mehnga hai, channel sasta), CosmosClient singleton wale hi
// kaaran se.
//
// Connection lazily banta hai: startup par broker band ho to bhi service boot
// ho jaati hai, aur pehli publish/consume par connect hota hai. Lazy<Task<T>>
// jaanbujh ke nahi use kiya — woh faulted ya band hui connection ko hamesha
// ke liye cache kar leta, aur phir broker wapas aane par bhi kuch kaam nahi
// karta. SemaphoreSlim wala gate marri hui connection ko badal deta hai.

using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Samagra.Messaging;

public sealed class RabbitMqConnection : IAsyncDisposable
{
    private readonly ConnectionFactory _factory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;

    public RabbitMqConnection(IOptions<RabbitMqOptions> options)
    {
        var o = options.Value;

        _factory = new ConnectionFactory
        {
            HostName = o.Host,
            Port     = o.Port,
            UserName = o.UserName,
            Password = o.Password,

            // Client khud reconnect kar leta hai aur exchange/queue dobara
            // declare kar deta hai — broker restart par consumer zinda rehta hai.
            AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled  = true
        };
    }

    public async ValueTask<IConnection> GetAsync(CancellationToken ct)
    {
        if (_connection is { IsOpen: true } open) return open;

        await _gate.WaitAsync(ct);
        try
        {
            if (_connection is { IsOpen: true } stillOpen) return stillOpen;

            // Band hui connection ko hatao, warna uska socket pada rehta hai.
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            _connection = await _factory.CreateConnectionAsync(ct);
            return _connection;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
        _gate.Dispose();
    }
}
