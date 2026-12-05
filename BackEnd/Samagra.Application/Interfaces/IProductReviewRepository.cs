using Samagra.Domain.Entities;

namespace Samagra.Application.Interfaces;

/// <summary>
/// Product reviews ka store. Implementation Cosmos DB (NoSQL API) use karti
/// hai, par woh detail Infrastructure mein hi rehti hai — is interface mein
/// koi Cosmos type nahi, taaki API project ko Azure SDK reference na chahiye.
/// </summary>
public interface IProductReviewRepository
{
    /// <summary>
    /// Filtered list. <paramref name="productId"/> diya to query ek hi
    /// partition tak simit rehti hai (sasta); na diya to cross-partition
    /// fan-out hota hai — admin list ke liye theek hai, hot path ke liye nahi.
    /// </summary>
    Task<IReadOnlyList<ProductReview>> ListAsync(
        Guid? productId = null,
        string? status = null,
        int limit = 50,
        CancellationToken ct = default);

    /// <summary>
    /// Point read — sabse sasta operation jo Cosmos deta hai, par iske liye
    /// partition key chahiye. Isliye id ke saath productId bhi maangte hain.
    /// </summary>
    Task<ProductReview?> GetAsync(Guid id, Guid productId, CancellationToken ct = default);

    Task<ProductReview> CreateAsync(ProductReview review, CancellationToken ct = default);

    /// <summary>Poora document replace karta hai. Null = mila hi nahi.</summary>
    Task<ProductReview?> ReplaceAsync(ProductReview review, CancellationToken ct = default);

    /// <summary>true = delete hua, false = pehle se nahi tha.</summary>
    Task<bool> DeleteAsync(Guid id, Guid productId, CancellationToken ct = default);

    /// <summary>Ek product ka rating summary — shop ke product page ke liye.</summary>
    Task<(int Count, double AverageRating)> GetRatingSummaryAsync(
        Guid productId,
        CancellationToken ct = default);
}
