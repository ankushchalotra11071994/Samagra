// BuildingBlocks/Samagra.Contracts/Orders/OrderEvents.cs
//
// The contract between the monolith's Orders module and everyone who cares
// that an order happened. Records only — same rule as ShippingEvents.cs and
// PaymentEvents.cs: whatever a subscriber needs travels inside the event as a
// snapshot, because no service reads the monolith's database.
//
// Ids are Guid (Order.Id and OrderItem.ProductId are Guid in this codebase);
// the buyer id is the ASP.NET Identity key, so a string.
//
// EventId is the idempotency key. A consumer that has already handled an
// EventId must treat a redelivery as a no-op. Nothing enforces that yet —
// Part A only logs — but the key is in the contract from day one.
//
// Note there is no OrderQueues constants class here, unlike ShippingQueues and
// PaymentQueues. Those exist because Service Bus gives one queue per event. On
// RabbitMQ this event goes to a topic exchange and each service declares its
// own queue named "<service>.<event>", so the queue name belongs to the
// subscriber, not to the contract. See Samagra.Messaging/MessagingTopology.cs.

namespace Samagra.Contracts.Orders;

/// <summary>One line of a placed order. UnitPrice is the price at order time, not today's.</summary>
public record OrderLineItem(Guid ProductId, int Quantity, decimal UnitPrice);

/// <summary>
/// Monolith → everyone. Published right after a new order is committed, while
/// it is still PENDING. Payment, Inventory and Shipping each get their own copy.
/// </summary>
public record OrderPlaced(
    Guid EventId,
    Guid OrderId,
    string BuyerId,
    decimal TotalAmount,
    IReadOnlyList<OrderLineItem> Items,
    DateTime OccurredAt);
