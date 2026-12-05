// Samagra.Domain/Entities/ProductReview.cs

namespace Samagra.Domain.Entities;

/// <summary>
/// Ek product ka review. Yeh SQL mein NAHI hai — Cosmos DB (NoSQL API) mein
/// rehta hai, container "reviews", partition key /productId. Isliye yahan koi
/// EF configuration ya navigation property nahi hai.
///
/// ProductId jaanbujh ke sirf ek Guid hai, Product entity ka reference nahi —
/// do alag databases ke beech FK nahi ho sakta. Product SQL mein delete/
/// deactivate ho jaye to uske reviews apne aap nahi hatate; wahi trade-off
/// hai do store rakhne ka.
/// </summary>
public class ProductReview
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Partition key. Ek product ke saare reviews ek hi partition mein.</summary>
    public Guid ProductId { get; set; }

    // Order.UserId jaisa hi — token se aata hai, request body se kabhi nahi
    public string UserId { get; set; } = string.Empty;

    /// <summary>Review ke waqt ka naam ka snapshot, taaki user rename pe purana review na badle.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>1 se 5. Controller validate karta hai.</summary>
    public int Rating { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;

    /// <summary>
    /// Order.Status jaisa hi plain string. Allowed values <see cref="ReviewStatuses"/> mein.
    /// </summary>
    public string Status { get; set; } = ReviewStatuses.Pending;

    /// <summary>Admin ka public jawab. Null = koi jawab nahi.</summary>
    public string? AdminReply { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>
/// Review ke allowed status. OrdersController ke OrderStatuses jaisa hi
/// pattern, par entity ka default bhi inhi mein se ek hai isliye yeh Domain
/// mein hai, controller ke neeche nahi.
/// </summary>
public static class ReviewStatuses
{
    public const string Pending   = "PENDING";     // moderation ka intezaar
    public const string Published = "PUBLISHED";   // shop pe dikh raha hai
    public const string Hidden    = "HIDDEN";      // admin ne chhupa diya

    public static readonly string[] All = [Pending, Published, Hidden];

    public static bool IsValid(string? status) =>
        status is not null && All.Contains(status, StringComparer.Ordinal);
}
