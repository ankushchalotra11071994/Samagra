// BuildingBlocks/Samagra.Contracts/Shipping/ShippingEvents.cs
//
// The contract between the monolith and the Shipping service. Records only —
// whatever Shipping needs about an order travels inside the event as a
// snapshot, because Shipping never reads the monolith's database.
//
// Ids are Guid: Order.Id, Product.Id and OrderItem.ProductId are all Guid in
// this codebase, and the buyer id is the ASP.NET Identity key (a string).
//
// EventId is the idempotency key. A consumer that has already handled an
// EventId must treat a redelivery as a no-op.

namespace Samagra.Contracts.Shipping;

/// <summary>Monolith → Shipping. Published when payment succeeds and the order becomes CONFIRMED.</summary>
public record OrderConfirmed(
    Guid EventId,
    Guid OrderId,
    string BuyerId,
    string BuyerName,
    string BuyerEmail,
    ShippingAddress Address,
    IReadOnlyList<OrderLine> Lines,
    DateTime ConfirmedAt);

public record OrderLine(Guid ProductId, string ProductName, int Quantity);

/// <summary>
/// Snapshot of where the order goes. Mirrors the ShipTo* columns on Order —
/// note PostalCode, matching the entity rather than the word "PinCode".
/// </summary>
public record ShippingAddress(
    string Name,
    string Line1,
    string? Line2,
    string City,
    string State,
    string PostalCode,
    string Country,
    string Phone);

/// <summary>Monolith → Shipping. A still-unshipped order was cancelled.</summary>
public record OrderCancelled(
    Guid EventId,
    Guid OrderId,
    string Reason,
    DateTime CancelledAt);

/// <summary>Shipping → Monolith. Admin handed the parcel to a carrier; drives CONFIRMED → SHIPPED.</summary>
public record ShipmentDispatched(
    Guid EventId,
    Guid OrderId,
    Guid ShipmentId,
    string Carrier,
    string TrackingNumber,
    DateTime DispatchedAt);

/// <summary>Shipping → Monolith. Parcel arrived; drives SHIPPED → DELIVERED.</summary>
public record ShipmentDelivered(
    Guid EventId,
    Guid OrderId,
    Guid ShipmentId,
    DateTime DeliveredAt);

/// <summary>
/// Queue names, shared so a publisher and its consumer cannot drift apart.
/// One queue per event: every event has exactly one subscriber today, and
/// queues work on every Service Bus tier.
/// </summary>
public static class ShippingQueues
{
    public const string OrderConfirmed      = "order-confirmed";
    public const string OrderCancelled      = "order-cancelled";
    public const string ShipmentDispatched  = "shipment-dispatched";
    public const string ShipmentDelivered   = "shipment-delivered";
}
