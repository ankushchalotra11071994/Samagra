// BuildingBlocks/Samagra.Contracts/Payment/PaymentEvents.cs
//
// The contract between the monolith and the Payment service. Records only —
// same rule as Shipping/ShippingEvents.cs: whatever Payment needs about an
// order travels inside the event as a snapshot, because Payment never reads
// the monolith's database.
//
// Ids are Guid (Order.Id and Payment.Id are Guid in this codebase); the buyer
// id is the ASP.NET Identity key, so a string.
//
// EventId is the idempotency key. A consumer that has already handled an
// EventId must treat a redelivery as a no-op.
//
// Direction matters here. Today PaymentsController writes Order.Status =
// CONFIRMED itself (PaymentsController.cs, step 8) — a direct write of another
// module's state machine. PaymentSucceeded is that write turned into an event:
// Payment reports what happened, Orders decides to confirm itself.

namespace Samagra.Contracts.Payment;

/// <summary>
/// Monolith → Payment. An order is ready to be charged; carries the
/// authoritative amount, because Payment cannot read the Orders table.
/// </summary>
public record PaymentRequested(
    Guid EventId,
    Guid OrderId,
    string BuyerId,
    string BuyerEmail,
    decimal Amount,
    string Currency,
    DateTime RequestedAt);

/// <summary>Payment → Monolith. The charge went through; drives PENDING → CONFIRMED.</summary>
public record PaymentSucceeded(
    Guid EventId,
    Guid OrderId,
    Guid PaymentId,
    decimal Amount,
    string Currency,
    string Method,
    string? CardLast4,
    string? ProviderReference,
    DateTime SucceededAt);

/// <summary>Payment → Monolith. The charge was declined; drives PENDING → CANCELLED.</summary>
public record PaymentFailed(
    Guid EventId,
    Guid OrderId,
    Guid PaymentId,
    decimal Amount,
    string Currency,
    string Reason,
    DateTime FailedAt);

/// <summary>Payment → Monolith. A successful charge was reversed.</summary>
public record PaymentRefunded(
    Guid EventId,
    Guid OrderId,
    Guid PaymentId,
    decimal Amount,
    string Currency,
    string Reason,
    DateTime RefundedAt);

/// <summary>
/// Queue names, shared so a publisher and its consumer cannot drift apart.
/// One queue per event, like ShippingQueues.
/// </summary>
public static class PaymentQueues
{
    public const string PaymentRequested = "payment-requested";
    public const string PaymentSucceeded = "payment-succeeded";
    public const string PaymentFailed    = "payment-failed";
    public const string PaymentRefunded  = "payment-refunded";
}
