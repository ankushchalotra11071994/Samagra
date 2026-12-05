// Services/Shipping/Shipping.API/Domain/Shipment.cs
//
// Shipping ka apna model. Monolith ke Order entity se koi relation nahi hai —
// jo chahiye wo OrderConfirmed event ke snapshot se aata hai, isliye yahan
// sirf OrderId rakha hai, foreign key nahi.

namespace Shipping.API.Domain;

public class Shipment
{
    public Guid     Id         { get; set; } = Guid.NewGuid();

    // Monolith ke order ka id. FK nahi — dusre database mein hai.
    public Guid     OrderId    { get; set; }

    public string   BuyerId    { get; set; } = string.Empty;
    public string   BuyerName  { get; set; } = string.Empty;
    public string   BuyerEmail { get; set; } = string.Empty;

    public string   Status     { get; set; } = ShipmentStatuses.Pending;

    // Dispatch hone tak dono null rehte hain.
    public string?  Carrier        { get; set; }
    public string?  TrackingNumber { get; set; }

    public DateTime  CreatedAt    { get; set; } = DateTime.UtcNow;
    public DateTime? DispatchedAt { get; set; }
    public DateTime? DeliveredAt  { get; set; }

    // Owned type — alag table nahi banta, Shipments ke andar hi columns aate hain.
    public ShipmentAddress Address { get; set; } = new();

    public ICollection<ShipmentItem> Items { get; set; } = new List<ShipmentItem>();
}

/// <summary>
/// Order place hone ke waqt ka pata. Column names Order ke ShipTo* se match
/// karte hain aur ShippingAddress contract se — PostalCode, "PinCode" nahi.
/// </summary>
public class ShipmentAddress
{
    public string  Name       { get; set; } = string.Empty;
    public string  Line1      { get; set; } = string.Empty;
    public string? Line2      { get; set; }
    public string  City       { get; set; } = string.Empty;
    public string  State      { get; set; } = string.Empty;
    public string  PostalCode { get; set; } = string.Empty;
    public string  Country    { get; set; } = string.Empty;
    public string  Phone      { get; set; } = string.Empty;
}

public class ShipmentItem
{
    public Guid   Id          { get; set; } = Guid.NewGuid();
    public Guid   ShipmentId  { get; set; }
    public Guid   ProductId   { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int    Quantity    { get; set; }

    public Shipment? Shipment { get; set; }
}

/// <summary>
/// Monolith ke OrderStatuses jaisa hi pattern — plain string status plus ek
/// transition table, taaki galat move endpoint par hi ruk jaye.
/// </summary>
public static class ShipmentStatuses
{
    public const string Pending    = "PENDING";
    public const string Dispatched = "DISPATCHED";
    public const string Delivered  = "DELIVERED";
    public const string Cancelled  = "CANCELLED";

    public static readonly string[] All =
        [Pending, Dispatched, Delivered, Cancelled];

    public static bool IsValid(string? status) =>
        status is not null && All.Contains(status, StringComparer.Ordinal);

    // Delivered aur Cancelled terminal hain.
    private static readonly Dictionary<string, string[]> Next = new(StringComparer.Ordinal)
    {
        [Pending]    = [Dispatched, Cancelled],
        [Dispatched] = [Delivered],
        [Delivered]  = [],
        [Cancelled]  = []
    };

    public static bool CanMove(string from, string to) =>
        Next.TryGetValue(from, out var allowed) && allowed.Contains(to, StringComparer.Ordinal);
}
