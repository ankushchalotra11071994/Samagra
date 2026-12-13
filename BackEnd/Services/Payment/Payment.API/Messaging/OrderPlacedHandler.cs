// Services/Payment/Payment.API/Messaging/OrderPlacedHandler.cs
//
// Part A mein yeh handler sirf log karta hai — maqsad plumbing check karna hai,
// business logic nahi. Asli kaam aage aayega: OrderPlaced par Payment ek
// PENDING payment row banayega, aur PaymentRequested hi payment banane ka
// ekmatra rasta hoga (dekho PaymentEndpoints.cs ka TODO(security), jahan POST
// abhi Admin-only gate ke peeche hai).
//
// Idempotency bhi abhi nahi hai. EventId contract mein maujood hai, par usko
// yaad rakhne wali table (inbox) agle phase mein banegi — tab tak ek hi event
// dobara aane par yeh dobara log karega.

using Samagra.Contracts.Orders;
using Samagra.Messaging;

namespace Payment.API.Messaging;

public sealed class OrderPlacedHandler : IMessageHandler<OrderPlaced>
{
    private readonly ILogger<OrderPlacedHandler> _logger;

    public OrderPlacedHandler(ILogger<OrderPlacedHandler> logger) => _logger = logger;

    public Task HandleAsync(OrderPlaced message, CancellationToken ct)
    {
        _logger.LogInformation(
            "[payment] Received OrderPlaced {OrderId}, total {TotalAmount}, {ItemCount} items, EventId {EventId}",
            message.OrderId, message.TotalAmount, message.Items.Count, message.EventId);

        return Task.CompletedTask;
    }
}
