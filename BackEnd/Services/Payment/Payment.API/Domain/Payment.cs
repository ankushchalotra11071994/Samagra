// Services/Payment/Payment.API/Domain/Payment.cs
//
// Payment service ka apna model, monolith ke Samagra.Domain.Entities.Payment se
// copy kiya hua — par ek badlav ke saath: yahan koi Order navigation property
// nahi hai. Orders dusre database (SamagraDb) mein hai, isliye OrderId sirf ek
// plain Guid hai, foreign key nahi. Shipment.OrderId mein bhi yahi pattern hai.
//
// Jo cheezein pehle Orders table se padhi jaati thi (buyer, amount, currency)
// wo ab payment row ke saath hi snapshot ki tarah rehti hain — PaymentRequested
// event isi shape mein aata hai (Samagra.Contracts/Payment/PaymentEvents.cs).

namespace Payment.API.Domain;

public class Payment
{
    public Guid     Id            { get; set; } = Guid.NewGuid();

    // Monolith ke order ka id. FK nahi — dusre database mein hai.
    public Guid     OrderId       { get; set; }

    // Pehle ownership check Order.UserId se hota tha. Payment Orders ko padh
    // nahi sakta, isliye buyer ka id payment ke saath hi store hota hai.
    public string   BuyerId       { get; set; } = string.Empty;

    public decimal  Amount        { get; set; }
    public string   Currency      { get; set; } = "INR";

    // private set — status sirf MarkSucceeded/MarkFailed se badalta hai, taaki
    // PaymentStatuses.CanMove() ki transition table asal mein lagu ho.
    public string   Status        { get; private set; } = PaymentStatuses.Pending;
    public string   PaymentMethod { get; set; } = "UPI";

    // Card se pay kiya ho to sirf aakhri 4 digits — poora number kahin store nahi hota
    public string?  CardLast4     { get; set; }

    // Gateway ka reference (Razorpay/Paytm payment id). Simulated gateway ke
    // saath abhi null rehta hai.
    public string?  ProviderReference { get; set; }

    // Sirf FAILED rows par bhara jaata hai.
    public string?  FailureReason     { get; set; }

    public DateTime  CreatedAt    { get; set; } = DateTime.UtcNow;

    // SUCCESS/FAILED/REFUNDED ho jane ka waqt. PENDING tak null.
    public DateTime? CompletedAt  { get; set; }

    public void MarkSucceeded(DateTime at) => MoveTo(PaymentStatuses.Success, at);

    public void MarkFailed(string reason, DateTime at)
    {
        // Reason MoveTo ke BAAD set hota hai: galat transition par entity
        // chhedi hui nahi rehti (warna SUCCESS row par reason chipak jaata).
        MoveTo(PaymentStatuses.Failed, at);
        FailureReason = reason;
    }

    private void MoveTo(string to, DateTime at)
    {
        if (!PaymentStatuses.CanMove(Status, to))
            throw new InvalidOperationException($"Payment {Id}: {Status} -> {to} not allowed.");

        Status      = to;
        CompletedAt = at;
    }
}

/// <summary>
/// Monolith ke OrderStatuses aur Shipping ke ShipmentStatuses jaisa hi pattern —
/// plain string status plus ek transition table, taaki galat move endpoint par
/// hi ruk jaye. Pehle ye strings PaymentsController mein literal the ("PENDING",
/// "SUCCESS", "FAILED"); yahan ek jagah aa gaye.
/// </summary>
public static class PaymentStatuses
{
    public const string Pending  = "PENDING";
    public const string Success  = "SUCCESS";
    public const string Failed   = "FAILED";
    public const string Refunded = "REFUNDED";

    public static readonly string[] All =
        [Pending, Success, Failed, Refunded];

    public static bool IsValid(string? status) =>
        status is not null && All.Contains(status, StringComparer.Ordinal);

    // Failed aur Refunded terminal hain. Failed ke baad buyer dobara try kare to
    // nayi payment row banti hai, purani update nahi hoti.
    private static readonly Dictionary<string, string[]> Next = new(StringComparer.Ordinal)
    {
        [Pending]  = [Success, Failed],
        [Success]  = [Refunded],
        [Failed]   = [],
        [Refunded] = []
    };

    public static bool CanMove(string from, string to) =>
        Next.TryGetValue(from, out var allowed) && allowed.Contains(to, StringComparer.Ordinal);
}
